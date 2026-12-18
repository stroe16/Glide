using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Glide
{
    internal static class InputOptions
    {
        const uint GetMouse = 0x0003, SetMouse = 0x0004;
        const uint GetSpeed = 0x000A, SetSpeed = 0x000B;
        const uint GetDelay = 0x0016, SetDelay = 0x0017;
        const uint GetFilterKeys = 0x0032, FilterKeysOn = 0x0001;
        const uint GetTrails = 0x005E, SetTrails = 0x005D;
        const uint SaveAndNotify = 0x01 | 0x02; // SPIF_UPDATEINIFILE | SPIF_SENDCHANGE

        [StructLayout(LayoutKind.Sequential)]
        struct FilterKeys
        {
            public uint Size, Flags, Wait, Delay, Repeat, Bounce;
        }

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool SystemParametersInfoW(uint action, uint size, ref FilterKeys keys, uint flags);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool SystemParametersInfoW(uint action, uint unused, [In, Out] int[] mouse, uint flags);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool SystemParametersInfoW(uint action, uint unused, out int value, uint flags);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        static extern bool SystemParametersInfoW(uint action, uint value, IntPtr unused, uint flags);

        static void Check(bool success)
        {
            if (success) return;
            int error = Marshal.GetLastWin32Error();
            if (error != 0) throw new Win32Exception(error);
            throw new InvalidOperationException("Windows could not access this input setting.");
        }

        static void CheckKeyboard()
        {
            var keys = new FilterKeys { Size = (uint)Marshal.SizeOf(typeof(FilterKeys)) };
            Check(SystemParametersInfoW(GetFilterKeys, keys.Size, ref keys, 0));
            if ((keys.Flags & FilterKeysOn) != 0)
                throw new InvalidOperationException("Keyboard settings are protected while Filter Keys is on.");
        }

        public static IEnumerable<Setting> All()
        {
            yield return Mouse(() => {
                var values = new int[3];
                Check(SystemParametersInfoW(GetMouse, 0, values, 0));
                return values;
            }, values => Check(SystemParametersInfoW(SetMouse, 0, values, SaveAndNotify)));
            yield return Number("input.delay", GetDelay, SetDelay, 3, 0);
            yield return Number("input.speed", GetSpeed, SetSpeed, 31, 31);
            yield return Number("input.trails", GetTrails, SetTrails, Int32.MaxValue, 0);
        }

        static string Text(int number) { return number.ToString(CultureInfo.InvariantCulture); }

        static int Parse(string value, int max)
        {
            int n;
            if (!Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) ||
                n < 0 || n > max || Text(n) != value) throw SystemOptions.Conflict();
            return n;
        }

        static void Verify(Setting option, string target)
        {
            if (option.Read() != target)
                throw new InvalidOperationException("Windows did not apply the input setting.");
        }

        // SPI_SETMOUSE sets both thresholds and the acceleration level at once.
        // Keep all three in history so a later threshold edit blocks undo.
        internal static Setting Mouse(Func<int[]> read, Action<int[]> write)
        {
            var option = new Setting { Key = "input.mouse", Label = Label("input.mouse") };
            option.Read = () => {
                int[] state = read();
                if (state[0] < 0 || state[1] < 0 || state[2] < 0 || state[2] > 2)
                    throw new InvalidOperationException("Keeping your custom mouse settings.");
                string thresholds = Text(state[0]) + "," + Text(state[1]) + ",";
                // Undo can start with a fresh Setting. Freeze its goal after the
                // first read so later checks never silently retarget a backup.
                if (option.Goal == null) option.Goal = thresholds + "0";
                return thresholds + Text(state[2]);
            };
            option.Write = (expected, value) => {
                if (option.Read() != expected) throw SystemOptions.Conflict();
                var parts = value.Split(',');
                if (parts.Length != 3 || parts[0] + "," + parts[1] + ",0" != option.Goal ||
                    !expected.StartsWith(parts[0] + "," + parts[1] + ",", StringComparison.Ordinal) ||
                    (value != option.Goal && expected != option.Goal)) throw SystemOptions.Conflict();
                var target = new[] { Parse(parts[0], Int32.MaxValue), Parse(parts[1], Int32.MaxValue), Parse(parts[2], 2) };
                if (expected != value) write(target);
                Verify(option, value);
            };
            return option;
        }

        static Setting Number(string key, uint get, uint set, int max, int goal)
        {
            bool keyboard = get != GetTrails;
            var option = new Setting { Key = key, Label = Label(key), Goal = Text(goal) };
            option.Read = () => {
                if (keyboard) CheckKeyboard();
                int n;
                Check(SystemParametersInfoW(get, 0, out n, 0));
                if (n < 0 || n > max) throw new InvalidOperationException("Keeping your custom input setting.");
                // Windows defines both 0 and 1 as disabled. Leave either untouched.
                return Text(get == GetTrails && n == 1 ? 0 : n);
            };
            option.Write = (expected, value) => {
                int n = Parse(value, max);
                if (option.Read() != expected || (value != option.Goal && expected != option.Goal))
                    throw SystemOptions.Conflict();
                if (expected == value) return;
                if (keyboard) CheckKeyboard();
                Check(SystemParametersInfoW(set, (uint)n, IntPtr.Zero, SaveAndNotify));
                Verify(option, value);
            };
            return option;
        }

        static string Label(string key)
        {
            switch (key)
            {
                case "input.mouse": return "Pointer acceleration";
                case "input.delay": return "Key repeat delay";
                case "input.speed": return "Key repeat rate";
                case "input.trails": return "Pointer trails";
                default: return "Input";
            }
        }

        static string Display(string key, string value)
        {
            if (String.IsNullOrEmpty(value)) return "Unknown";
            switch (key)
            {
                case "input.mouse": return value.EndsWith(",0", StringComparison.Ordinal) ? "Off" : "On";
                case "input.delay": return "~" + Text(250 * (1 + Parse(value, 3))) + " ms";
                case "input.speed": return value + "/31";
                case "input.trails": return value == "0" || value == "1" ? "Off" : value + " pointers";
                default: return value;
            }
        }

        public static string Describe(string key, string before, string after)
        {
            return Label(key) + "   ·   " + Display(key, before) + " → " + Display(key, after);
        }

        public static string Detail(Setting s)
        {
            if (s.Error != null) return s.Error;
            if (s.Before == null) return "Waiting for a scan.";
            switch (s.Key)
            {
                case "input.mouse": return s.Ready ? "Turn off acceleration for more consistent pointer movement." : "Acceleration is already off.";
                case "input.delay": return s.Ready ? "Start repeating held keys sooner (" + Display(s.Key, s.Before) + " → ~250 ms)." : "Held keys already repeat after the shortest delay.";
                case "input.speed": return s.Ready ? "Use the fastest repeat rate for held keys (about 30 per second)." : "Held keys already repeat at the fastest rate.";
                case "input.trails": return s.Ready ? "Hide the trail behind the pointer as it moves." : "Pointer trails are already off.";
                default: return "";
            }
        }
    }
}
