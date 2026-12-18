// User interface (tray icon), logging and entry point.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Monitor Auto Rotate")]
[assembly: AssemblyDescription("Rotates the Windows display using the monitor's orientation sensor (DDC/CI VCP 0xAA)")]
[assembly: AssemblyProduct("MonitorAutoRotate")]
[assembly: AssemblyCopyright("Copyright (c) 2026 DonEste. MIT License.")]
[assembly: AssemblyVersion("1.2.1.0")]
[assembly: AssemblyFileVersion("1.2.1.0")]

namespace MonitorAutoRotate
{
    /// <summary>Thread-safe file logger. Above the size limit the file is renamed to .1.</summary>
    internal class FileLogger
    {
        readonly string path;
        readonly object gate = new object();

        public FileLogger(string path) { this.path = path; }

        public string Path { get { return path; } }

        public void Write(string message)
        {
            lock (gate)
            {
                try
                {
                    var fi = new FileInfo(path);
                    if (fi.Exists && LogRotation.ShouldRotate(fi.Length, LogRotation.MaxBytes))
                    {
                        string old = path + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(path, old);
                    }
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + LogText.Sanitize(message) + Environment.NewLine);
                }
                catch (Exception) { }   // NEW-2: logging must never crash the program (file in use, no permission, etc.)
            }
        }
    }

    internal class TrayApp : ApplicationContext
    {
        readonly RotationEngine engine;
        readonly FileLogger logger;
        readonly NotifyIcon icon;
        readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem pauseItem;
        readonly ToolStripMenuItem statusItem;
        readonly System.Threading.Timer timer;
        volatile bool userPaused;
        volatile bool sessionLocked;
        int busy;

        public TrayApp(RotationEngine engine, FileLogger logger, int pollIntervalMs)
        {
            this.engine = engine;
            this.logger = logger;

            menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("Reading sensors...");
            statusItem.Enabled = false;
            pauseItem = new ToolStripMenuItem("Pause", null, delegate { TogglePause(); });
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(pauseItem);
            menu.Items.Add(new ToolStripMenuItem("Open log", null, delegate { OpenLog(); }));
            menu.Items.Add(new ToolStripMenuItem("Exit", null, delegate { ExitThread(); }));
            menu.Opening += delegate
            {
                string text = LogText.FormatStatus(engine.StatusSnapshot());
                if (sessionLocked) text = "(paused: session locked)   " + text;   // N-3: make the pause visible
                statusItem.Text = text;
            };

            icon = new NotifyIcon();
            icon.Icon = LoadIcon();
            icon.Text = "Monitor Auto Rotate";
            icon.ContextMenuStrip = menu;
            icon.Visible = true;

            // QA-14: do not talk to the monitors while the session is locked.
            SystemEvents.SessionSwitch += OnSessionSwitch;

            logger.Write("Started (v" + Assembly.GetExecutingAssembly().GetName().Version + ").");
            timer = new System.Threading.Timer(OnTick, null, 0, pollIntervalMs);
        }

        static Icon LoadIcon()
        {
            try
            {
                Icon i = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (i != null) return i;
            }
            catch (ArgumentException) { }
            return SystemIcons.Application;
        }

        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            switch (e.Reason)
            {
                case SessionSwitchReason.SessionLock:
                    sessionLocked = true;
                    break;
                case SessionSwitchReason.SessionUnlock:
                case SessionSwitchReason.SessionLogon:
                case SessionSwitchReason.ConsoleConnect:
                case SessionSwitchReason.RemoteConnect:
                    sessionLocked = false;   // N-3: do not depend on a single unlock event
                    break;
            }
        }

        void OnTick(object state)
        {
            if (userPaused || sessionLocked) return;
            if (Interlocked.Exchange(ref busy, 1) == 1) return;   // the previous pass is still running
            try
            {
                foreach (RotationEvent ev in engine.Tick(false)) logger.Write(LogText.Format(ev));
            }
            catch (Exception ex) { logger.Write("Error: " + ex); }
            finally { Interlocked.Exchange(ref busy, 0); }
        }

        void TogglePause()
        {
            userPaused = !userPaused;
            pauseItem.Text = userPaused ? "Resume" : "Pause";
            icon.Text = userPaused ? "Monitor Auto Rotate (paused)" : "Monitor Auto Rotate";
            logger.Write(userPaused ? "Paused." : "Resumed.");
        }

        void OpenLog()
        {
            // SEC-2: absolute path to notepad (no lookup in the current folder or PATH).
            try
            {
                var psi = new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe"),
                                               "\"" + logger.Path + "\"");
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch (Exception ex) { logger.Write("Could not open the log: " + ex.Message); }
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            // QA-10: wait for the running pass to finish before exiting.
            using (var done = new ManualResetEvent(false))
            {
                if (timer.Dispose(done)) done.WaitOne(5000);
            }
            icon.Visible = false;
            logger.Write("Closed.");
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                icon.Dispose();
                menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        const int STABLE_READS = 2;
        const string MUTEX_NAME = @"Local\MonitorAutoRotate_SingleInstance";

        static Settings LoadSettings(FileLogger logger)
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), "MonitorAutoRotate.ini");
            string text = null;
            try { if (File.Exists(path)) text = File.ReadAllText(path); }
            catch (Exception ex) { logger.Write("Could not read the settings file: " + ex.Message); }
            Settings s = Settings.Parse(text, logger.Write);
            if (text != null) logger.Write("Settings: " + s);
            return s;
        }

        /// <summary>
        /// No arguments: tray icon.
        /// --read : reads the sensors and writes them to the log, without changing anything.
        /// --once : synchronizes immediately (it does rotate) and exits.
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            var logger = new FileLogger(System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(Application.ExecutablePath), "MonitorAutoRotate.log"));
            var sensors = new DdcSensorSource(logger.Write);
            var displays = new Win32DisplaySettings();
            var engine = new RotationEngine(sensors, displays, STABLE_READS,
                                            delegate { return DateTime.UtcNow; }, logger.Write);
            Settings settings = LoadSettings(logger);
            engine.InvertRotation = settings.InvertRotation;

            string mode = args.Length > 0 ? args[0] : "";
            try
            {
                if (mode == "--read")
                {
                    foreach (SensorReading r in sensors.ReadAll())
                    {
                        Orientation o;
                        // The raw value is shown: it tells whether a monitor is compatible.
                        logger.Write("Sensor " + r.Device + ": VCP 0xAA value = " + r.Value + " -> " +
                            (OrientationMap.TryFromSensor(r.Value, settings.InvertRotation, out o)
                                ? OrientationMap.Describe(o)
                                : "no reading (the monitor does not report its orientation, or DDC/CI is disabled)"));
                    }
                    return 0;
                }
                if (mode == "--once")
                {
                    foreach (RotationEvent ev in engine.Tick(true)) logger.Write(LogText.Format(ev));
                    logger.Write("One-time sync: " + LogText.FormatStatus(engine.StatusSnapshot()));
                    return 0;
                }
                if (mode != "")
                {
                    logger.Write("Unknown argument: " + mode);
                    return 2;
                }
            }
            catch (Exception ex)
            {
                logger.Write("Error: " + ex);   // SEC-5: --read/--once never end with an unlogged exception
                return 1;
            }

            bool created;
            using (var mutex = new Mutex(true, MUTEX_NAME, out created))
            {
                if (!created)
                {
                    logger.Write("Another instance is already running; this one exits.");   // SEC-6
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { logger.Write("UI error: " + e.Exception); };  // QA-19
                using (var app = new TrayApp(engine, logger, settings.PollIntervalMs)) Application.Run(app);
            }
            return 0;
        }
    }
}
