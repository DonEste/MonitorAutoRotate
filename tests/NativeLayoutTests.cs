// Pruebas de regresión de las estructuras P/Invoke: si un campo se mueve, Windows leería basura.
using System;
using System.Runtime.InteropServices;

namespace MonitorAutoRotate.Tests
{
    public static class NativeLayoutTests
    {
        [Test]
        public static void DEVMODE_is_220_bytes()
        {
            Assert.Equal(220, Marshal.SizeOf(typeof(NativeMethods.DEVMODE)), "sizeof(DEVMODEW)");
        }

        [Test]
        public static void DEVMODE_key_field_offsets_match_windows_headers()
        {
            Assert.Equal(68, (int)Marshal.OffsetOf(typeof(NativeMethods.DEVMODE), "dmSize"), "dmSize");
            Assert.Equal(70, (int)Marshal.OffsetOf(typeof(NativeMethods.DEVMODE), "dmDriverExtra"), "dmDriverExtra");
            Assert.Equal(72, (int)Marshal.OffsetOf(typeof(NativeMethods.DEVMODE), "dmFields"), "dmFields");
            Assert.Equal(84, (int)Marshal.OffsetOf(typeof(NativeMethods.DEVMODE), "dmDisplayOrientation"), "dmDisplayOrientation");
            Assert.Equal(172, (int)Marshal.OffsetOf(typeof(NativeMethods.DEVMODE), "dmPelsWidth"), "dmPelsWidth");
            Assert.Equal(176, (int)Marshal.OffsetOf(typeof(NativeMethods.DEVMODE), "dmPelsHeight"), "dmPelsHeight");
        }

        [Test]
        public static void NewDevMode_sets_dmSize()
        {
            Assert.Equal((short)220, Win32DisplaySettings.NewDevMode().dmSize, "dmSize");
        }

        [Test]
        public static void MONITORINFOEX_is_104_bytes()
        {
            Assert.Equal(104, Marshal.SizeOf(typeof(NativeMethods.MONITORINFOEX)), "sizeof(MONITORINFOEXW)");
        }

        [Test]
        public static void PHYSICAL_MONITOR_is_handle_plus_256_bytes()
        {
            Assert.Equal(IntPtr.Size + 256, Marshal.SizeOf(typeof(NativeMethods.PHYSICAL_MONITOR)), "sizeof(PHYSICAL_MONITOR)");
        }
    }
}
