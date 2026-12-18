using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Glide
{
    internal static class Effects
    {
        private const uint SPIF_UPDATEINIFILE = 0x01;
        private const uint SPIF_SENDCHANGE = 0x02;
        private const uint SaveAndNotify = SPIF_UPDATEINIFILE | SPIF_SENDCHANGE;
        private const uint SPI_GETANIMATION = 0x0048;
        private const uint SPI_SETANIMATION = 0x0049;

        [StructLayout(LayoutKind.Sequential)]
        private struct AnimationInfo
        {
            public uint Size;
            public int MinAnimate;
        }

        private static readonly uint InfoSize = (uint)Marshal.SizeOf(typeof(AnimationInfo));

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool SystemParametersInfoW(uint action, uint size, ref AnimationInfo value, uint flags);

        // The four individual UI switches return a BOOL through a pointer on
        // read, but take the value itself in the pointer-sized slot on write.
        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool SystemParametersInfoW(uint action, uint unused, out int value, uint flags);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool SystemParametersInfoW(uint action, uint unused, IntPtr value, uint flags);

        public static string[] Keys
        {
            get { return new[] { "windows", "menus", "combos", "scroll", "tooltips" }; }
        }

        private static uint SwitchAction(string key, bool write)
        {
            switch (key)
            {
                case "menus":    return write ? 0x1003u : 0x1002u; // MENUANIMATION
                case "combos":   return write ? 0x1005u : 0x1004u; // COMBOBOXANIMATION
                case "scroll":   return write ? 0x1007u : 0x1006u; // LISTBOXSMOOTHSCROLLING
                case "tooltips": return write ? 0x1017u : 0x1016u; // TOOLTIPANIMATION
                default: throw new ArgumentException("Unknown visual effect.", "key");
            }
        }

        private static void Check(bool success)
        {
            if (success) return;
            int error = Marshal.GetLastWin32Error();
            if (error != 0) throw new Win32Exception(error);
            throw new InvalidOperationException("Windows could not access the visual effect.");
        }

        public static bool Get(string key)
        {
            if (key == "windows")
            {
                var info = new AnimationInfo { Size = InfoSize };
                Check(SystemParametersInfoW(SPI_GETANIMATION, InfoSize, ref info, 0));
                return info.MinAnimate != 0;
            }

            int value;
            Check(SystemParametersInfoW(SwitchAction(key, false), 0, out value, 0));
            return value != 0;
        }

        public static int MenuDelay()
        {
            int milliseconds;
            Check(SystemParametersInfoW(0x006A, 0, out milliseconds, 0)); // SPI_GETMENUSHOWDELAY
            return milliseconds;
        }

        public static void SetMenuDelay(int milliseconds)
        {
            if (milliseconds != 400 && milliseconds != 150)
                throw new ArgumentOutOfRangeException("milliseconds");
            Check(SystemParametersInfoW(0x006B, (uint)milliseconds, IntPtr.Zero, SaveAndNotify));
        }

        public static void Set(string key, bool enabled)
        {
            int value = enabled ? 1 : 0;
            if (key == "windows")
            {
                var info = new AnimationInfo { Size = InfoSize, MinAnimate = value };
                Check(SystemParametersInfoW(SPI_SETANIMATION, InfoSize, ref info, SaveAndNotify));
            }
            else
            {
                Check(SystemParametersInfoW(SwitchAction(key, true), 0, new IntPtr(value), SaveAndNotify));
            }

            if (Get(key) != enabled)
                throw new InvalidOperationException("Windows did not apply the visual effect change.");
        }
    }
}
