using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Glide
{
    internal static class NetworkTests
    {
        const string Tcp = "network.tcp", Rss = "network.rss";
        const string Prefix = "interface tcp set global ";

        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
        }

        static void Reject(Action operation)
        {
            try { operation(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Unsafe or unexpected network state accepted.");
        }

        static NetworkOptions.TcpProfiles Profiles(byte value)
        {
            var profiles = new NetworkOptions.TcpProfiles();
            profiles.Add("Automatic", null, null, null);
            foreach (string name in new[] { "Datacenter", "DatacenterCustom", "Internet", "Compat" })
                profiles.Add(name, value, 254, 0);
            return profiles;
        }

        static void ProfileChecks()
        {
            string[] levels = { "disabled", "highlyrestricted", "restricted", "normal" };
            for (byte i = 0; i < levels.Length; ++i)
            {
                var profiles = Profiles(i);
                profiles.Add("InternetCustom", i, 254, 0);
                Check(profiles.Value() == levels[i], "Invalid TCP enum mapping.");
                if (i == 3) continue;
                Check(NetworkOptions.Command(Tcp, levels[i], "normal") == Prefix + "autotuninglevel=normal", "TCP preset.");
                Check(NetworkOptions.Command(Tcp, "normal", levels[i]) == Prefix + "autotuninglevel=" + levels[i], "Exact TCP undo.");
            }
            Reject(() => Profiles(4));
            Reject(() => Profiles(255));
            Reject(() => Profiles(2).Value());
            Reject(() => Profiles(2).Add("InternetCustom", 1, 254, 0));
            Reject(() => Profiles(2).Add("InternetCustom", 2, 254, 1));
            Reject(() => Profiles(2).Add("InternetCustom", 2, 3, 0));
            Reject(() => Profiles(2).Add("InternetCustom", 2, null, null));
            Reject(() => Profiles(2).Add("InternetCustom", null, 254, 0));
            Reject(() => Profiles(2).Add("Unknown", 2, 254, 0));
            Reject(() => Profiles(2).Add("Datacenter", 2, 254, 0));
            Check(NetworkOptions.RssValue(0) == "disabled" && NetworkOptions.RssValue(1) == "enabled", "RSS mapping.");
            Reject(() => NetworkOptions.RssValue(null));
            Reject(() => NetworkOptions.RssValue(2));
            Check(NetworkOptions.Command(Rss, "disabled", "enabled") == Prefix + "rss=enabled", "RSS preset.");
            Check(NetworkOptions.Command(Rss, "enabled", "disabled") == Prefix + "rss=disabled", "Exact RSS undo.");
            Reject(() => NetworkOptions.Command(Tcp, "experimental", "normal"));
            Reject(() => NetworkOptions.Command(Tcp, "normal", "experimental"));
            Reject(() => NetworkOptions.Command(Tcp, "disabled", "restricted"));
            Reject(() => NetworkOptions.Command(Rss, "enabled", "disabled ecncapability=enabled"));
            Reject(() => NetworkOptions.Command(Rss, "normal", "enabled"));
            Reject(() => NetworkOptions.Command("network.unknown", "enabled", "disabled"));
        }

        static void SimulatedWrites()
        {
            string value = "highlyrestricted";
            int calls = 0;
            Func<string> dump = () => "set global autotuninglevel=" + value;
            Func<string> read = () => value;
            Func<ProcessStartInfo, int> simulate = command => {
                Check(command.FileName == Path.Combine(Environment.SystemDirectory, "netsh.exe") &&
                    command.WorkingDirectory == Environment.SystemDirectory &&
                    command.UseShellExecute && command.Verb == "runas", "Only elevate Windows netsh.");
                string target = calls++ == 0 ? "normal" : "highlyrestricted";
                Check(command.Arguments == Prefix + "autotuninglevel=" + target, "Unexpected command.");
                value = target;
                return 0;
            };
            NetworkOptions.Write(Tcp, "highlyrestricted", "normal", dump, read, simulate);
            NetworkOptions.Write(Tcp, "normal", "highlyrestricted", dump, read, simulate);
            Reject(() => NetworkOptions.Write(Tcp, value, "normal", dump, () => "restricted", simulate));
            Reject(() => NetworkOptions.Write(Tcp, "disabled", "normal", dump, read, simulate));
            Check(value == "highlyrestricted" && calls == 2, "Exact undo and conflict checks.");
            Reject(() => NetworkOptions.Write(Tcp, value, "normal", dump, read, command => 0));
            Reject(() => NetworkOptions.Write(Tcp, value, "normal", dump, read, command => 1));
            Reject(() => NetworkOptions.Write(Tcp, value, "normal", dump, read, command => {
                throw new System.ComponentModel.Win32Exception(1223);
            }));
        }

        static void ReadChecks()
        {
            const string dump = "# Paramètres TCP\r\nreset\r\n SET  GLOBAL  rss=enabled\tautotuninglevel=normal ecncapability=default\r\n";
            Check(NetworkOptions.Global(dump, Tcp) == "normal", "Read TCP global token.");
            Check(NetworkOptions.Global(dump, Rss) == "enabled", "Read RSS global token.");
            Reject(() => NetworkOptions.Global(dump + "set global rss=disabled", Rss));
            Reject(() => NetworkOptions.Global("# set global rss=enabled", Rss));
            Reject(() => NetworkOptions.Global("set global autotuninglevel=", Tcp));
            Check(NetworkOptions.Describe(Tcp, "highlyrestricted", "normal").Contains("Highly restricted → Normal"),
                "TCP history text.");
            Check(NetworkOptions.Describe(Rss, "disabled", "enabled").Contains("Disabled → Enabled"), "RSS history text.");

            // Read only. No test invokes a real setting's Write delegate or starts a privileged process.
            var settings = NetworkOptions.All().ToArray();
            Check(settings.Length == 2 && settings[0].Key == Tcp && settings[1].Key == Rss, "Expected network settings.");
            foreach (var s in settings)
            {
                s.Inspect();
                if (s.Ready) NetworkOptions.Command(s.Key, s.Before, s.Goal);
                else Check(s.Before == s.Goal || s.Error != null, "Unknown network state.");
                Console.WriteLine("{0}  {1}", s.Label, NetworkOptions.Detail(s));
            }
        }

        public static int Main()
        {
            try
            {
                ProfileChecks();
                SimulatedWrites();
                ReadChecks();
                Console.WriteLine("Network policy, command and read-only tests passed.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
