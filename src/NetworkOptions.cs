using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;

namespace Glide
{
    internal static class NetworkOptions
    {
        const string Tcp = "network.tcp", Rss = "network.rss";
        const string TcpLabel = "TCP receive window auto-tuning", RssLabel = "Receive-side scaling";
        const string Unavailable = "Windows could not verify the network configuration.";
        static readonly string Netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");

        public static IEnumerable<Setting> All()
        {
            // Share a single read-only fallback for the initial scan on restricted accounts.
            var fallback = new Lazy<string>(Dump);
            yield return Option(Tcp, TcpLabel, "normal", fallback);
            yield return Option(Rss, RssLabel, "enabled", fallback);
        }

        static Setting Option(string key, string label, string goal, Lazy<string> fallback)
        {
            bool writing = false;
            var option = new Setting { Key = key, Label = label, Goal = goal };
            option.Read = () => {
                if (writing) return ReadCim(key);
                var report = fallback;
                fallback = null;
                try { return ReadCim(key); }
                catch (ManagementException) { }
                catch (COMException) { }
                catch (UnauthorizedAccessException) { }
                // A dump can confirm an already healthy global value. It cannot
                // prove that policy allows edits or verify an apply/undo.
                if (Global(report == null ? Dump() : report.Value, key) == goal) return goal;
                throw new InvalidOperationException(Unavailable);
            };
            option.Write = (expected, value) => {
                writing = true; // All further reads, including Engine's verification, must check policy.
                Write(key, expected, value, Dump, () => ReadCim(key), RunNetsh);
            };
            return option;
        }

        static string Display(string value)
        {
            switch (value)
            {
                case "disabled": return "Disabled";
                case "enabled": return "Enabled";
                case "highlyrestricted": return "Highly restricted";
                case "restricted": return "Restricted";
                case "normal": return "Normal";
                default: return "Unknown";
            }
        }

        public static string Describe(string key, string before, string after)
        {
            string label = key == Tcp ? TcpLabel : key == Rss ? RssLabel : "Network setting";
            return label + "   ·   " + Display(before) + " → " + Display(after);
        }

        public static string Detail(Setting s)
        {
            if (s.Error != null) return s.Error;
            if (s.Before == null) return "Waiting for a scan.";
            string value = Display(s.Before);
            if (s.Ready) value += " → " + Display(s.Goal);
            string detail = s.Key == Tcp ? "Adjusts the receive window as data arrives."
                : "Shares incoming traffic across CPU cores on supported adapters.";
            return value + "   ·   " + detail + (s.Ready ? " Requires administrator approval." : "");
        }

        // The global command affects every template. Only a uniform local value
        // can be restored exactly. Never flatten different per-template levels.
        internal sealed class TcpProfiles
        {
            readonly HashSet<string> pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                "Internet", "InternetCustom", "Datacenter", "DatacenterCustom", "Compat"
            };
            byte? level;

            public void Add(string name, byte? local, byte? policy, byte? effective)
            {
                // Automatic is a selector with no receive-window settings.
                if (name == "Automatic" && local == null && policy == null && effective == null) return;
                // NetTCPIP CIM enum values: NotConfigured = 254, Local = 0.
                if (policy != 254 || effective != 0)
                    throw new InvalidOperationException("Keeping a policy-controlled or unverified TCP setting.");
                if (local == 4) throw new InvalidOperationException("Keeping experimental TCP auto-tuning.");
                if (!pending.Remove(name) || !local.HasValue || local > 3 || (level.HasValue && level != local))
                    throw new InvalidOperationException("Keeping custom TCP settings.");
                level = local;
            }

            public string Value()
            {
                if (pending.Count != 0 || !level.HasValue) throw new InvalidOperationException(Unavailable);
                return new[] { "disabled", "highlyrestricted", "restricted", "normal" }[level.Value];
            }
        }

        internal static string RssValue(byte? value)
        {
            if (value == 1) return "enabled";
            if (value == 0) return "disabled";
            throw new InvalidOperationException(Unavailable);
        }

        static string ReadCim(string key)
        {
            string query = key == Tcp
                ? "SELECT SettingName,AutoTuningLevelLocal,AutoTuningLevelGroupPolicy,AutoTuningLevelEffective FROM MSFT_NetTCPSetting"
                : "SELECT ReceiveSideScaling FROM MSFT_NetOffloadGlobalSetting";
            var profiles = new TcpProfiles();
            string rss = null;
            using (var search = new ManagementObjectSearcher(@"root\StandardCimv2", query))
            {
                search.Options.Timeout = TimeSpan.FromSeconds(3);
                search.Options.Rewindable = false;
                using (var rows = search.Get())
                foreach (ManagementBaseObject row in rows)
                using (row)
                {
                    if (key == Tcp)
                        profiles.Add(row["SettingName"] as string, row["AutoTuningLevelLocal"] as byte?,
                            row["AutoTuningLevelGroupPolicy"] as byte?, row["AutoTuningLevelEffective"] as byte?);
                    else if (rss == null) rss = RssValue(row["ReceiveSideScaling"] as byte?);
                    else throw new InvalidOperationException(Unavailable);
                }
            }
            if (key == Tcp) return profiles.Value();
            if (rss == null) throw new InvalidOperationException(Unavailable);
            return rss;
        }

        // Parse only invariant configuration tokens, never localized status text.
        // The exported script is never executed, persisted or passed to netsh.
        internal static string Global(string dump, string key)
        {
            if (key != Tcp && key != Rss) throw SystemOptions.Conflict();
            string prefix = key == Tcp ? "autotuninglevel=" : "rss=";
            string value = null;
            foreach (string line in dump.Split('\n'))
            {
                string[] words = line.ToLowerInvariant().Trim().Split(new[] {' ', '\t'}, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length < 3 || words[0] != "set" || words[1] != "global") continue;
                foreach (string word in words)
                    if (word.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        if (value != null) throw new InvalidOperationException(Unavailable);
                        value = word.Substring(prefix.Length);
                    }
            }
            if (String.IsNullOrEmpty(value)) throw new InvalidOperationException(Unavailable);
            return value;
        }

        static string Dump()
        {
            var info = new ProcessStartInfo(Netsh, "interface tcp dump") {
                WorkingDirectory = Environment.SystemDirectory,
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            };
            using (var process = Process.Start(info))
            {
                if (process == null) throw new InvalidOperationException(Unavailable);
                var output = process.StandardOutput.ReadToEndAsync();
                if (!process.WaitForExit(3000) || process.ExitCode != 0 || !output.Wait(500))
                    throw new InvalidOperationException(Unavailable);
                return output.Result;
            }
        }

        // The elevated executable accepts only these six literal argument lists.
        // Neither the saved backup nor any command output becomes command text.
        internal static string Command(string key, string expected, string next)
        {
            const string set = "interface tcp set global ";
            if (key == Rss)
            {
                if (expected == "disabled" && next == "enabled") return set + "rss=enabled";
                if (expected == "enabled" && next == "disabled") return set + "rss=disabled";
            }
            if (key == Tcp)
            {
                if (next == "normal" && (expected == "disabled" || expected == "highlyrestricted" || expected == "restricted"))
                    return set + "autotuninglevel=normal";
                if (expected == "normal")
                {
                    if (next == "disabled") return set + "autotuninglevel=disabled";
                    if (next == "highlyrestricted") return set + "autotuninglevel=highlyrestricted";
                    if (next == "restricted") return set + "autotuninglevel=restricted";
                }
            }
            throw SystemOptions.Conflict();
        }

        static int RunNetsh(ProcessStartInfo command)
        {
            using (var process = Process.Start(command))
            {
                if (process == null) throw new InvalidOperationException("Windows could not start netsh.");
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        internal static void Write(string key, string expected, string next, Func<string> dump,
            Func<string> read, Func<ProcessStartInfo, int> run)
        {
            string args = Command(key, expected, next);
            if (Global(dump(), key) != expected || read() != expected) throw SystemOptions.Conflict();
            var info = new ProcessStartInfo(Netsh, args) {
                WorkingDirectory = Environment.SystemDirectory, UseShellExecute = true,
                Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
            };
            try
            {
                if (run(info) != 0) throw new InvalidOperationException("Windows rejected the network setting.");
            }
            catch (Win32Exception error)
            {
                if (error.NativeErrorCode == 1223) throw new InvalidOperationException("Administrator approval was canceled.");
                throw;
            }
            if (Global(dump(), key) != next || read() != next)
                throw new InvalidOperationException("Windows could not verify the new network setting.");
        }
    }
}
