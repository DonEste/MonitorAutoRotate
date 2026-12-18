// MonitorAutoRotate: lee el sensor de orientacion del monitor por DDC/CI (VCP 0xAA)
// y rota la pantalla correspondiente en Windows. Icono en la bandeja del sistema.
//
// Compilar:  csc /target:winexe /out:MonitorAutoRotate.exe MonitorAutoRotate.cs
// Opciones:  --once   hace una sola pasada y sale (para pruebas; escribe en el log)
//
// VCP 0xAA (MCCS): 1 = 0°, 2 = 90°, 3 = 180°, 4 = 270°, 0xFF = no aplica.
// En los Samsung S24H850 el valor 2 corresponde a DMDO_90 de Windows ("Vertical").

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szPhysicalMonitorDescription;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")]
    public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);

    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint count);
    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PHYSICAL_MONITOR[] arr);
    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr hMonitor, byte code, out uint type, out uint current, out uint max);
    [DllImport("dxva2.dll", SetLastError = true)]
    public static extern bool DestroyPhysicalMonitors(uint count, PHYSICAL_MONITOR[] arr);

    public const int ENUM_CURRENT_SETTINGS = -1;
    public const int DM_DISPLAYORIENTATION = 0x00000080;
    public const int DM_PELSWIDTH = 0x00080000;
    public const int DM_PELSHEIGHT = 0x00100000;
    public const int CDS_UPDATEREGISTRY = 0x00000001;
    public const int DISP_CHANGE_SUCCESSFUL = 0;
}

class Rotator
{
    const byte VCP_ORIENTATION = 0xAA;
    const int READ_ATTEMPTS = 3;
    const int STABLE_READS = 2;   // lecturas iguales seguidas antes de rotar (evita girar a medio movimiento)

    static readonly string[] Names = { "Horizontal (0°)", "Vertical (90°)", "Horizontal volteada (180°)", "Vertical volteada (270°)" };

    readonly Dictionary<string, int> lastSensor = new Dictionary<string, int>();
    readonly Dictionary<string, int> stableCount = new Dictionary<string, int>();
    public readonly Dictionary<string, string> Status = new Dictionary<string, string>();
    readonly string logPath;
    readonly object logLock = new object();

    public Rotator(string logPath) { this.logPath = logPath; }

    public void Log(string msg)
    {
        lock (logLock)
        {
            try
            {
                if (File.Exists(logPath) && new FileInfo(logPath).Length > 512 * 1024)
                    File.Delete(logPath);
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
            }
            catch { }
        }
    }

    static List<IntPtr> EnumMonitors()
    {
        var list = new List<IntPtr>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, dc, r, d) => { list.Add(h); return true; }, IntPtr.Zero);
        return list;
    }

    // Devuelve 1..4 o -1 si no se pudo leer.
    static int ReadSensor(IntPtr physical)
    {
        for (int i = 0; i < READ_ATTEMPTS; i++)
        {
            uint type, cur, max;
            if (Native.GetVCPFeatureAndVCPFeatureReply(physical, VCP_ORIENTATION, out type, out cur, out max)
                && cur >= 1 && cur <= 4)
                return (int)cur;
            Thread.Sleep(60);
        }
        return -1;
    }

    // Una pasada: lee todos los monitores y rota los que lo necesiten.
    public void Tick(bool forceImmediate)
    {
        foreach (IntPtr hMon in EnumMonitors())
        {
            var mi = new Native.MONITORINFOEX();
            mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX));
            if (!Native.GetMonitorInfo(hMon, ref mi)) continue;
            string device = mi.szDevice;

            uint n;
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out n) || n == 0) continue;
            var arr = new Native.PHYSICAL_MONITOR[n];
            if (!Native.GetPhysicalMonitorsFromHMONITOR(hMon, n, arr)) continue;
            int sensor = -1;
            try { sensor = ReadSensor(arr[0].hPhysicalMonitor); }
            finally { Native.DestroyPhysicalMonitors(n, arr); }

            if (sensor < 0) continue;   // sin sensor o lectura fallida: no tocar nada

            int prev;
            if (lastSensor.TryGetValue(device, out prev) && prev == sensor)
                stableCount[device] = stableCount[device] + 1;
            else
            {
                lastSensor[device] = sensor;
                stableCount[device] = 1;
            }
            lock (Status) Status[device] = Names[sensor - 1];

            if (!forceImmediate && stableCount[device] < STABLE_READS) continue;
            Apply(device, sensor - 1);
        }
    }

    void Apply(string device, int wanted)
    {
        var dm = new Native.DEVMODE();
        dm.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
        if (!Native.EnumDisplaySettings(device, Native.ENUM_CURRENT_SETTINGS, ref dm)) return;
        int current = dm.dmDisplayOrientation;
        if (current == wanted) return;

        // Si cambia entre horizontal y vertical, hay que intercambiar ancho y alto.
        if ((current % 2) != (wanted % 2))
        {
            int t = dm.dmPelsWidth; dm.dmPelsWidth = dm.dmPelsHeight; dm.dmPelsHeight = t;
        }
        dm.dmDisplayOrientation = wanted;
        dm.dmFields = Native.DM_DISPLAYORIENTATION | Native.DM_PELSWIDTH | Native.DM_PELSHEIGHT;
        int r = Native.ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, Native.CDS_UPDATEREGISTRY, IntPtr.Zero);
        Log(string.Format("{0}: {1} -> {2} ({3}x{4}) resultado={5}", device, Names[current], Names[wanted],
            dm.dmPelsWidth, dm.dmPelsHeight, r == Native.DISP_CHANGE_SUCCESSFUL ? "OK" : r.ToString()));
    }
}

class TrayApp : ApplicationContext
{
    readonly Rotator rotator;
    readonly NotifyIcon icon;
    readonly ToolStripMenuItem pauseItem;
    readonly ToolStripMenuItem statusItem;
    readonly System.Threading.Timer timer;
    volatile bool paused;
    int busy;

    public TrayApp(Rotator rotator)
    {
        this.rotator = rotator;
        var menu = new ContextMenuStrip();
        statusItem = new ToolStripMenuItem("Leyendo sensores...") { Enabled = false };
        pauseItem = new ToolStripMenuItem("Pausar", null, (s, e) => TogglePause());
        menu.Items.Add(statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(pauseItem);
        menu.Items.Add(new ToolStripMenuItem("Abrir registro", null, (s, e) => OpenLog()));
        menu.Items.Add(new ToolStripMenuItem("Salir", null, (s, e) => Exit()));
        menu.Opening += (s, e) => RefreshStatus();

        icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "Monitor Auto Rotate",
            ContextMenuStrip = menu,
            Visible = true
        };
        try
        {
            Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (exeIcon != null) icon.Icon = exeIcon;
        }
        catch { }

        rotator.Log("Iniciado.");
        timer = new System.Threading.Timer(OnTick, null, 0, 1500);
    }

    void OnTick(object state)
    {
        if (paused || Interlocked.Exchange(ref busy, 1) == 1) return;
        try { rotator.Tick(false); }
        catch (Exception ex) { rotator.Log("Error: " + ex.Message); }
        finally { Interlocked.Exchange(ref busy, 0); }
    }

    void RefreshStatus()
    {
        var lines = new List<string>();
        lock (rotator.Status)
            foreach (var kv in rotator.Status) lines.Add(kv.Key.Replace(@"\\.\", "") + ": " + kv.Value);
        statusItem.Text = lines.Count == 0 ? "Ningún sensor detectado" : string.Join("   |   ", lines.ToArray());
    }

    void TogglePause()
    {
        paused = !paused;
        pauseItem.Text = paused ? "Reanudar" : "Pausar";
        icon.Text = paused ? "Monitor Auto Rotate (pausado)" : "Monitor Auto Rotate";
        rotator.Log(paused ? "Pausado." : "Reanudado.");
    }

    void OpenLog()
    {
        try { System.Diagnostics.Process.Start("notepad.exe", "\"" + Program.LogPath + "\""); } catch { }
    }

    void Exit()
    {
        timer.Dispose();
        icon.Visible = false;
        icon.Dispose();
        rotator.Log("Cerrado.");
        ExitThread();
    }
}

static class Program
{
    public static string LogPath;

    [STAThread]
    static void Main(string[] args)
    {
        LogPath = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "MonitorAutoRotate.log");
        var rotator = new Rotator(LogPath);

        if (args.Length > 0 && args[0] == "--once")
        {
            rotator.Tick(true);
            foreach (var kv in rotator.Status) rotator.Log("Sensor " + kv.Key + ": " + kv.Value);
            return;
        }

        bool created;
        using (var mutex = new Mutex(true, @"Local\MonitorAutoRotate_SingleInstance", out created))
        {
            if (!created) return;   // ya esta corriendo
            Application.EnableVisualStyles();
            Application.Run(new TrayApp(rotator));
        }
    }
}
