// Interfaz (icono en la bandeja), registro y punto de entrada.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Monitor Auto Rotate")]
[assembly: AssemblyDescription("Rota las pantallas según el sensor de orientación del monitor (DDC/CI VCP 0xAA)")]
[assembly: AssemblyProduct("MonitorAutoRotate")]
[assembly: AssemblyCopyright("Copyright (c) 2026 DonEste. MIT License.")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace MonitorAutoRotate
{
    /// <summary>Registro en archivo, seguro para varios hilos. Al superar el tope se renombra a .1.</summary>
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
                catch (Exception) { }   // NEW-2: el registro nunca debe tumbar el programa (archivo ocupado, sin permisos, etc.)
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
            statusItem = new ToolStripMenuItem("Leyendo sensores...");
            statusItem.Enabled = false;
            pauseItem = new ToolStripMenuItem("Pausar", null, delegate { TogglePause(); });
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(pauseItem);
            menu.Items.Add(new ToolStripMenuItem("Abrir registro", null, delegate { OpenLog(); }));
            menu.Items.Add(new ToolStripMenuItem("Salir", null, delegate { ExitThread(); }));
            menu.Opening += delegate
            {
                string text = LogText.FormatStatus(engine.StatusSnapshot());
                if (sessionLocked) text = "(en pausa: sesión bloqueada)   " + text;   // N-3: que la pausa sea visible
                statusItem.Text = text;
            };

            icon = new NotifyIcon();
            icon.Icon = LoadIcon();
            icon.Text = "Monitor Auto Rotate";
            icon.ContextMenuStrip = menu;
            icon.Visible = true;

            // QA-14: no hablar con los monitores mientras la sesión está bloqueada.
            SystemEvents.SessionSwitch += OnSessionSwitch;

            logger.Write("Iniciado (v" + Assembly.GetExecutingAssembly().GetName().Version + ").");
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
                    sessionLocked = false;   // N-3: no depender de un único evento de desbloqueo
                    break;
            }
        }

        void OnTick(object state)
        {
            if (userPaused || sessionLocked) return;
            if (Interlocked.Exchange(ref busy, 1) == 1) return;   // la pasada anterior aún no termina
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
            pauseItem.Text = userPaused ? "Reanudar" : "Pausar";
            icon.Text = userPaused ? "Monitor Auto Rotate (pausado)" : "Monitor Auto Rotate";
            logger.Write(userPaused ? "Pausado." : "Reanudado.");
        }

        void OpenLog()
        {
            // SEC-2: ruta absoluta a notepad (nada de búsqueda en la carpeta actual ni en PATH).
            try
            {
                var psi = new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe"),
                                               "\"" + logger.Path + "\"");
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch (Exception ex) { logger.Write("No se pudo abrir el registro: " + ex.Message); }
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            // QA-10: esperar a que termine la pasada en curso antes de salir.
            using (var done = new ManualResetEvent(false))
            {
                if (timer.Dispose(done)) done.WaitOne(5000);
            }
            icon.Visible = false;
            logger.Write("Cerrado.");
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

        /// <summary>
        /// Sin argumentos: icono en la bandeja.
        /// --read : lee los sensores y los escribe en el registro, sin cambiar nada.
        /// --once : hace una sincronización inmediata (sí rota) y sale.
        /// </summary>
        static Settings LoadSettings(FileLogger logger)
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), "MonitorAutoRotate.ini");
            string text = null;
            try { if (File.Exists(path)) text = File.ReadAllText(path); }
            catch (Exception ex) { logger.Write("No se pudo leer la configuración: " + ex.Message); }
            Settings s = Settings.Parse(text, logger.Write);
            if (text != null) logger.Write("Configuración: " + s);
            return s;
        }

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
                        // Se muestra el valor crudo: sirve para comprobar si un monitor es compatible.
                        logger.Write("Sensor " + r.Device + ": valor VCP 0xAA = " + r.Value + " -> " +
                            (OrientationMap.TryFromSensor(r.Value, settings.InvertRotation, out o)
                                ? OrientationMap.Describe(o)
                                : "sin lectura (el monitor no informa su orientación o DDC/CI está desactivado)"));
                    }
                    return 0;
                }
                if (mode == "--once")
                {
                    foreach (RotationEvent ev in engine.Tick(true)) logger.Write(LogText.Format(ev));
                    logger.Write("Sincronización única: " + LogText.FormatStatus(engine.StatusSnapshot()));
                    return 0;
                }
                if (mode != "")
                {
                    logger.Write("Argumento desconocido: " + mode);
                    return 2;
                }
            }
            catch (Exception ex)
            {
                logger.Write("Error: " + ex);   // SEC-5: --read/--once nunca terminan con una excepción sin registrar
                return 1;
            }

            bool created;
            using (var mutex = new Mutex(true, MUTEX_NAME, out created))
            {
                if (!created)
                {
                    logger.Write("Ya hay otra instancia en ejecución; esta se cierra.");   // SEC-6
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { logger.Write("Error en la interfaz: " + e.Exception); };  // QA-19
                using (var app = new TrayApp(engine, logger, settings.PollIntervalMs)) Application.Run(app);
            }
            return 0;
        }
    }
}
