// System layer: P/Invoke into user32 and dxva2, plus the real implementations of ISensorSource and IDisplaySettings.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

// SEC-1: native DLLs are only loaded from System32, never from the exe folder (prevents DLL planting).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace MonitorAutoRotate
{
    internal static class NativeMethods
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

        /// <summary>DEVMODEW, display variant. Must be 220 bytes (checked by a unit test).</summary>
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
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "ChangeDisplaySettingsExW")]
        public static extern int ChangeDisplaySettingsExCommit(string device, IntPtr dm, IntPtr hwnd, int flags, IntPtr param);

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
        public const int CDS_NORESET = 0x10000000;
        public const int DISP_CHANGE_SUCCESSFUL = 0;
    }

    /// <summary>Reads VCP 0xAA (orientation) from each monitor over DDC/CI.</summary>
    internal class DdcSensorSource : ISensorSource
    {
        const byte VCP_ORIENTATION = 0xAA;
        const int READ_ATTEMPTS = 3;
        const int RETRY_DELAY_MS = 60;
        const uint MAX_PHYSICAL_PER_HMONITOR = 8;   // SEC-11: do not trust an absurd count from the driver

        readonly Action<string> log;
        readonly Dictionary<string, int> lastError = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public DdcSensorSource(Action<string> log) { this.log = log; }

        public IList<SensorReading> ReadAll()
        {
            var monitors = new List<IntPtr>();
            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
                delegate(IntPtr h, IntPtr dc, IntPtr r, IntPtr d) { monitors.Add(h); return true; }, IntPtr.Zero);

            var result = new List<SensorReading>();
            foreach (IntPtr hMon in monitors)
            {
                var mi = new NativeMethods.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFOEX));
                if (!NativeMethods.GetMonitorInfo(hMon, ref mi)) continue;

                // With several cloned monitors on one HMONITOR the first one is used:
                // Windows only allows one orientation per logical display.
                uint n;
                if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out n) || n == 0 || n > MAX_PHYSICAL_PER_HMONITOR)
                {
                    result.Add(new SensorReading(mi.szDevice, -1));
                    continue;
                }
                var arr = new NativeMethods.PHYSICAL_MONITOR[n];
                if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(hMon, n, arr))
                {
                    result.Add(new SensorReading(mi.szDevice, -1));
                    continue;
                }
                int value;
                try { value = Read(mi.szDevice, arr[0].hPhysicalMonitor); }
                finally { NativeMethods.DestroyPhysicalMonitors(n, arr); }
                result.Add(new SensorReading(mi.szDevice, value));
            }
            // N-4: forget errors of displays that no longer exist.
            var stale = new List<string>();
            foreach (string k in lastError.Keys)
                if (!result.Exists(delegate(SensorReading r) { return string.Equals(r.Device, k, StringComparison.OrdinalIgnoreCase); }))
                    stale.Add(k);
            foreach (string k in stale) lastError.Remove(k);
            return result;
        }

        int Read(string device, IntPtr physical)
        {
            int err = 0;
            int value = Retry.Read(
                delegate
                {
                    uint type, cur, max;
                    if (NativeMethods.GetVCPFeatureAndVCPFeatureReply(physical, VCP_ORIENTATION, out type, out cur, out max))
                        return cur > int.MaxValue ? -2 : (int)cur;   // -2: valid but nonsensical reply
                    err = Marshal.GetLastWin32Error();
                    return -1;
                },
                delegate(int v) { return v != -1; },   // any reply from the monitor stops the retries
                READ_ATTEMPTS,
                delegate { Thread.Sleep(RETRY_DELAY_MS); });
            if (value != -1)
            {
                lastError.Remove(device);
                return value;
            }
            // SEC-8: log the error, but only when it changes (no log flooding).
            int prev;
            if (!lastError.TryGetValue(device, out prev) || prev != err)
            {
                lastError[device] = err;
                log(string.Format("{0}: could not read the sensor (error 0x{1:X8})", device, err));
            }
            return -1;
        }
    }

    /// <summary>Reads and changes the orientation through user32.</summary>
    internal class Win32DisplaySettings : IDisplaySettings
    {
        public bool TryGet(string device, out DisplayMode mode)
        {
            mode = new DisplayMode();
            var dm = NewDevMode();
            if (!NativeMethods.EnumDisplaySettings(device, NativeMethods.ENUM_CURRENT_SETTINGS, ref dm)) return false;
            // SEC-5: a driver could return a value outside 0..3.
            if (dm.dmDisplayOrientation < 0 || dm.dmDisplayOrientation > 3) return false;
            mode = new DisplayMode((Orientation)dm.dmDisplayOrientation, dm.dmPelsWidth, dm.dmPelsHeight);
            return true;
        }

        public bool Set(string device, DisplayMode mode, out int resultCode)
        {
            var dm = NewDevMode();
            resultCode = -1;
            if (!NativeMethods.EnumDisplaySettings(device, NativeMethods.ENUM_CURRENT_SETTINGS, ref dm)) return false;
            dm.dmDisplayOrientation = (int)mode.Orientation;
            dm.dmPelsWidth = mode.Width;
            dm.dmPelsHeight = mode.Height;
            dm.dmFields = NativeMethods.DM_DISPLAYORIENTATION | NativeMethods.DM_PELSWIDTH | NativeMethods.DM_PELSHEIGHT;
            dm.dmDriverExtra = 0;   // QA-6: the buffer has no private driver data after it
            resultCode = NativeMethods.ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero,
                NativeMethods.CDS_UPDATEREGISTRY | NativeMethods.CDS_NORESET, IntPtr.Zero);
            return resultCode == NativeMethods.DISP_CHANGE_SUCCESSFUL;
        }

        public bool Commit(out int resultCode)
        {
            resultCode = NativeMethods.ChangeDisplaySettingsExCommit(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
            return resultCode == NativeMethods.DISP_CHANGE_SUCCESSFUL;
        }

        internal static NativeMethods.DEVMODE NewDevMode()
        {
            var dm = new NativeMethods.DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(NativeMethods.DEVMODE));
            return dm;
        }
    }
}
