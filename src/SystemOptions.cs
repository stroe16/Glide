using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Glide
{
    internal sealed class Setting
    {
        public string Key, Label, Goal;
        public Func<string> Read;
        public Action<string, string> Write;
        public string Before, Error;
        public bool Ready { get { return Error == null && Before != null && Before != Goal &&
            (Key != "delay.menu" || Before == "400"); } }
        public string Group { get { return Key.Split('.')[0]; } }

        public void Inspect()
        {
            try { Before = Read(); Error = null; }
            catch (Exception ex) { Error = SystemOptions.Explain(ex); }
        }
    }

    internal static class SystemOptions
    {
        [DllImport("powrprof.dll")]
        static extern uint PowerGetUserConfiguredACPowerMode(out Guid value);
        [DllImport("powrprof.dll")]
        static extern uint PowerSetUserConfiguredACPowerMode(ref Guid value);
        [DllImport("powrprof.dll")]
        static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr value);
        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr buffer);

        public const string Best = "ded574b5-45a0-4f42-8737-46345c09c238";
        const string Efficient = "961cc777-2547-4f9d-8174-7d86181b8a7a";
        const string BalancedPlan = "381b4222-f694-41f0-9685-ff5bb260df2e";
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovalKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        static readonly string[][] Launchers = {
            new[] { "Steam", "Steam", "steam.exe" },
            new[] { "EpicGamesLauncher", "Epic Games", "EpicGamesLauncher.exe" },
            new[] { "Battle.net", "Battle.net", "Battle.net.exe" },
            new[] { "RiotClient", "Riot Client", "RiotClientServices.exe" },
            new[] { "EADM", "EA app", "EALauncher.exe" },
            new[] { "RobloxPlayerBeta", "Roblox", "RobloxPlayerBeta.exe" },
            new[] { "Medal", "Medal", "Medal.exe" }
        };

        public static string Explain(Exception e)
        {
            if (e is EntryPointNotFoundException || e is DllNotFoundException)
                return "This Windows version does not support this setting.";
            if (e is UnauthorizedAccessException || e is System.Security.SecurityException)
                return "Windows denied access.";
            return e.Message;
        }

        static void Check(uint code)
        {
            if (code != 0) throw new Win32Exception((int)code);
        }

        public static string PowerName(string value)
        {
            if (value == Best) return "Best performance";
            if (value == Guid.Empty.ToString()) return "Balanced";
            if (value == Efficient) return "Best power efficiency";
            return "Unknown";
        }

        static string ReadPower()
        {
            IntPtr plan;
            Check(PowerGetActiveScheme(IntPtr.Zero, out plan));
            try
            {
                if (plan == IntPtr.Zero || ((Guid)Marshal.PtrToStructure(plan, typeof(Guid))).ToString() != BalancedPlan)
                    throw new InvalidOperationException("Keeping your custom power plan.");
            }
            finally { if (plan != IntPtr.Zero) LocalFree(plan); }
            Guid mode;
            Check(PowerGetUserConfiguredACPowerMode(out mode));
            if (PowerName(mode.ToString()) == "Unknown")
                throw new InvalidOperationException("Keeping your custom power mode.");
            return mode.ToString();
        }

        static void WritePower(string expected, string mode)
        {
            if (ReadPower() != expected || PowerName(mode) == "Unknown") throw Conflict();
            Guid guid = Guid.Parse(mode);
            Check(PowerSetUserConfiguredACPowerMode(ref guid));
        }

        public static InvalidOperationException Conflict()
        {
            return new InvalidOperationException("The setting changed elsewhere. Scan again to review it.");
        }

        // Restrict access to conventional, known per-user launchers. Never edit
        // Explorer's private approval bytes or register an arbitrary backup key.
        static bool Matches(string command, string file)
        {
            if (String.IsNullOrWhiteSpace(command) || command.Length > 260 ||
                command.IndexOfAny(new[] {'\r', '\n','\0'}) >= 0) return false;
            command = command.Trim();
            string path;
            if (command[0] == '"')
            {
                int end = command.IndexOf('"', 1);
                if (end < 2) return false;
                path = command.Substring(1, end - 1);
            }
            else path = command.Split(' ', '\t')[0];
            return path.Length > 3 && path[1] == ':' && path[2] == '\\' &&
                String.Equals(Path.GetFileName(path), file, StringComparison.OrdinalIgnoreCase) && File.Exists(path);
        }

        static bool Eligible(string name)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(ApprovalKey))
            {
                if (key == null) return true;
                object data = key.GetValue(name);
                byte[] flag = data as byte[];
                return data == null || (flag != null && flag.Length >= 4 &&
                    BitConverter.ToUInt32(flag, 0) == 2);
            }
        }

        static string LauncherValue(RegistryKey key, string[] app)
        {
            object current = key == null ? null : key.GetValue(app[0], null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (current == null) return "";
            if (key.GetValueKind(app[0]) != RegistryValueKind.String || !Matches(current as string, app[2]) || !Eligible(app[0]))
                throw new InvalidOperationException("Already disabled or not a supported startup entry.");
            return (string)current;
        }

        static Setting Launcher(string[] app)
        {
            return new Setting {
                Key = "startup." + app[0], Label = app[1], Goal = "",
                Read = () => { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return LauncherValue(key, app); },
                Write = (expected, value) => {
                    using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    {
                        if (key == null || LauncherValue(key, app) != expected) throw Conflict();
                        if (value == "" && expected != "") key.DeleteValue(app[0]);
                        else if (expected == "" && Matches(value, app[2]) && Eligible(app[0]))
                            key.SetValue(app[0], value, RegistryValueKind.String);
                        else throw Conflict();
                    }
                }
            };
        }

        static Setting Effect(string key, string label)
        {
            return new Setting {
                Key = "effects." + key, Label = label, Goal = "off",
                Read = () => Effects.Get(key) ? "on" : "off",
                Write = (expected, value) => {
                    if ((value != "on" && value != "off") || Effects.Get(key) != (expected == "on")) throw Conflict();
                    Effects.Set(key, value == "on");
                }
            };
        }

        public static List<Setting> All(bool platinum = true)
        {
            var result = new List<Setting> {
                new Setting { Key = "power.ac", Label = "Plugged-in power mode", Goal = Best, Read = ReadPower, Write = WritePower },
                new Setting { Key = "delay.menu", Label = "Submenu delay", Goal = "150",
                    Read = () => Effects.MenuDelay().ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Write = (expected, value) => {
                        if (Effects.MenuDelay() != Int32.Parse(expected)) throw Conflict();
                        Effects.SetMenuDelay(Int32.Parse(value));
                    }
                },
                Effect("windows", "Window minimize and restore"),
                Effect("menus", "Menu animations"),
                Effect("combos", "Drop-down animations"),
                Effect("scroll", "Smooth list scrolling"),
                Effect("tooltips", "Tooltip animations")
            };
            result.AddRange(Launchers.Select(Launcher));
            if (platinum)
            {
                result.AddRange(DesktopOptions.All());
                result.AddRange(InputOptions.All());
                result.AddRange(ServiceOptions.All());
                result.AddRange(NetworkOptions.All());
            }
            return result;
        }
    }
}
