using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Glide
{
    internal static class ServiceTests
    {
        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
        }

        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Expected the operation to be refused.");
        }

        static void Simulate(string original)
        {
            string current = original;
            int calls = 0;
            Setting option = ServiceOptions.Maps(() => current, command => {
                string target = calls++ == 0 ? "demand" : original;
                Check(command.FileName == Path.Combine(Environment.SystemDirectory, "sc.exe"), "Fixed executable");
                Check(command.WorkingDirectory == Environment.SystemDirectory, "Fixed working directory");
                Check(command.Arguments == "config MapsBroker start= " + target, "Restricted arguments");
                Check(command.UseShellExecute && command.Verb == "runas", "UAC required");
                Check(command.WindowStyle == ProcessWindowStyle.Hidden, "Hidden console");
                current = target; // Simulate the change without starting a process.
                return 0;
            });
            option.Inspect();
            Check(option.Ready && option.Before == original, "Capture original state");
            var engine = new Engine(new Preferences(), delegate { });
            var settings = new List<Setting> { option };
            Reject(() => engine.Apply(settings, false, true));
            Check(calls == 0, "Never show a service prompt from Auto care");
            Session session = engine.Apply(settings, false, false, true);
            Change change = session.Changes.Single();
            Check(session.Pending == 1 && change.Before == original, "Save an accurate undo record");
            string history = change.Describe();
            Check(history.Contains("→ Manual") && history.Contains("delayed") == (original == "delayed-auto"),
                "Accurate history text");
            option.Inspect();
            Check(!option.Ready && option.Before == "demand" && option.Error == null, "Manual is already set");
            current = original == "auto" ? "delayed-auto" : "auto";
            engine.Undo(session, settings);
            Check(calls == 1 && session.Pending == 1 && change.Error != null, "Refuse a conflicting undo");
            current = "demand";
            engine.Undo(session, settings);
            Check(calls == 2 && current == original && change.Restored && change.Error == null,
                "Restore exact startup type");
        }

        public static void Main()
        {
            Check(ServiceOptions.Mode(16, 2, 1, true, 1, false) == "delayed-auto", "Delayed automatic");
            Check(ServiceOptions.Mode(32, 2, 1, false, 1, false) == "auto", "Automatic");
            Check(ServiceOptions.Mode(16, 3, 1, true, 1, false) == "demand", "Manual ignores delayed flag");
            foreach (uint state in new uint[] { 0, 2, 3, 4, 5, 6, 7 })
                Reject(() => ServiceOptions.Mode(16, 2, 1, true, state, false));
            foreach (uint start in new uint[] { 0, 1, 4, 99 })
                Reject(() => ServiceOptions.Mode(16, start, 1, true, 1, false));
            Reject(() => ServiceOptions.Mode(16, 2, 1, false, 1, true));
            Reject(() => ServiceOptions.Mode(16, 2, 3, false, 1, false));
            Reject(() => ServiceOptions.Mode(1, 2, 1, false, 1, false));
            Simulate("auto");
            Simulate("delayed-auto");

            var changed = ServiceOptions.Maps(() => "demand", command => { throw new Exception("Unexpected command"); });
            Reject(() => changed.Write("auto", "demand"));
            Reject(() => changed.Write("demand", "disabled"));
            Reject(() => changed.Write("demand", "auto extra"));
            Reject(() => changed.Write("demand", "demand"));
            var missing = ServiceOptions.Maps(() => { throw new Win32Exception(1060); }, command => 0);
            missing.Inspect();
            Check(!missing.Ready && missing.Error != null, "Unavailable service is skipped");
            var canceled = ServiceOptions.Maps(() => "auto", command => { throw new Win32Exception(1223); });
            Reject(() => canceled.Write("auto", "demand"));
            var unverified = ServiceOptions.Maps(() => "demand", command => 0);
            Reject(() => unverified.Write("demand", "delayed-auto"));
            var denied = ServiceOptions.Maps(() => "auto", command => 5);
            try { denied.Write("auto", "demand"); throw new Exception("Expected access denial"); }
            catch (Win32Exception ex) { Check(ex.NativeErrorCode == 5, "Command failure"); }

            // Read only. Cross-check SCM results with Windows' persisted service configuration.
            var actual = ServiceOptions.All().Single();
            Check(actual.Key == "service.maps" && actual.Goal == "demand", "Only the maps service");
            actual.Inspect();
            if (actual.Error == null)
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\MapsBroker"))
                {
                    int start = (int)key.GetValue("Start");
                    bool delayed = (int)key.GetValue("DelayedAutoStart", 0) != 0;
                    string expected = start == 2 ? (delayed ? "delayed-auto" : "auto") : "demand";
                    Check((start == 2 || start == 3) && actual.Before == expected, "SCM and registry disagree");
                }
            }
            else Check(!actual.Ready, "Unsupported service cannot be selected");
            Console.WriteLine("Simulated service checks passed. MapsBroker read-only result: " + (actual.Error ?? actual.Before));
        }
    }
}
