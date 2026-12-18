using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using Microsoft.Win32;

namespace Glide
{
    public sealed class Change
    {
        public string Key, Label, Before, After, Error;
        public bool Applied, Restored;
        public string Describe()
        {
            if (Key.StartsWith("startup.")) return Label + " at sign-in   ·   On → Off";
            if (Key == "power.ac") return Label + "   ·   " + SystemOptions.PowerName(Before) + " → Best performance";
            if (Key == "delay.menu") return Label + "   ·   " + Before + " ms → " + After + " ms";
            if (Key.StartsWith("input.")) return InputOptions.Describe(Key, Before, After);
            if (Key.StartsWith("network.")) return NetworkOptions.Describe(Key, Before, After);
            if (Key=="internet.bandwidth") return BandwidthOptions.Describe(Before,After);
            if (Key.StartsWith("service.")) return ServiceOptions.Describe(Key, Before, After);
            if (Key.StartsWith("gaming.") || Key.StartsWith("registry."))
                return DesktopOptions.Describe(Key, Label, Before, After);
            return Label + "   ·   On → Off";
        }
    }

    public sealed class Session
    {
        public DateTime TimeUtc = DateTime.UtcNow;
        public bool Automatic, Cleanup, Platinum, Internet;
        public int Recycled;
        public long Bytes;
        public string CleanupNote;
        public List<Change> Changes = new List<Change>();

        public int Pending { get { return Changes.Count(c => c.Applied && !c.Restored); } }
        public int Errors { get { return Changes.Count(c => !String.IsNullOrEmpty(c.Error)) + (String.IsNullOrEmpty(CleanupNote) ? 0 : 1); } }
    }

    public sealed class Preferences
    {
        public bool Effects = true, Power = true, Delay = true;
        public bool Auto, AutoClean;
        public BenchRecord Baseline, Latest;
        public ConnectionResult NetworkBase, NetworkLast;
        public DateTime LastCheck;
        public List<Session> History = new List<Session>();
    }

    internal static class Store
    {
        static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GlidePC");
        static readonly byte[] Purpose = Encoding.UTF8.GetBytes("GlidePC/settings/v1");
        static readonly XmlSerializer Serializer = new XmlSerializer(typeof(Preferences));
        static string FileName { get { return Path.Combine(Folder, "preferences.dat"); } }

        public static Preferences Load()
        {
            try { return Read(FileName); }
            catch (FileNotFoundException) { return new Preferences(); }
            catch (DirectoryNotFoundException) { return new Preferences(); }
        }

        public static Preferences Read(string file)
        {
            byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(file), Purpose, DataProtectionScope.CurrentUser);
            using (var stream = new MemoryStream(data))
            using (var reader = XmlReader.Create(stream, new XmlReaderSettings { XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit }))
                return (Preferences)Serializer.Deserialize(reader);
        }

        public static void Save(Preferences prefs)
        {
            Directory.CreateDirectory(Folder);
            Write(FileName, prefs);
        }

        // Keep the last complete file if a write fails or the process is interrupted.
        public static void Write(string file, Preferences prefs)
        {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".new";
            using (var stream = new MemoryStream())
            {
                Serializer.Serialize(stream, prefs);
                byte[] data = ProtectedData.Protect(stream.ToArray(), Purpose, DataProtectionScope.CurrentUser);
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(data, 0, data.Length);
                    output.Flush(true);
                }
            }
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }
    }

    internal static class Weekly
    {
        const string EntryName = "GlidePC.Weekly";
        static string Command { get { return "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --weekly"; } }

        public static bool Registered()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(SystemOptions.RunKey))
                return key != null && (key.GetValue(EntryName) as string) == Command;
        }

        public static void Configure(Preferences prefs, bool enable)
        {
            if (enable && Command.Length > 260) throw new InvalidOperationException("Move Glide to a shorter path first.");
            bool previous = prefs.Auto;
            using (var key = Registry.CurrentUser.CreateSubKey(SystemOptions.RunKey))
            {
                object original = key.GetValue(EntryName);
                if (original != null && !String.Equals(original as string, Command, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Another copy of Glide owns Auto care. Turn it off there first.");
                if (enable) key.SetValue(EntryName, Command, RegistryValueKind.String);
                else key.DeleteValue(EntryName, false);
                try { prefs.Auto = enable; Store.Save(prefs); }
                catch
                {
                    prefs.Auto = previous;
                    if (original == null) key.DeleteValue(EntryName, false);
                    else key.SetValue(EntryName, original);
                    throw;
                }
            }
        }

        public static bool Due(Preferences p, DateTime now)
        {
            return p.Auto && (now - p.LastCheck).TotalDays >= 7;
        }

        public static void Check(Preferences p)
        {
            if (!Due(p, DateTime.UtcNow) || !Registered()) return;
            var scan = Plan.Scan(p.AutoClean, false);
            var choices = scan.Selected(p, new HashSet<string>());
            bool clean = p.AutoClean && scan.Files.Count > 0;
            if (choices.Count > 0 || clean)
                new Engine(p, Store.Save).Apply(choices, clean, true);
            p.LastCheck = DateTime.UtcNow;
            Store.Save(p);
        }
    }

    internal sealed class Plan
    {
        public List<Setting> Settings;
        public CleanupResult Files;
        public DateTime Time;
        public Setting Power { get { return Settings.Single(s => s.Group == "power"); } }
        public Setting Delay { get { return Settings.Single(s => s.Group == "delay"); } }
        public IEnumerable<Setting> Effects { get { return Settings.Where(s => s.Group == "effects"); } }
        public IEnumerable<Setting> Launchers { get { return Settings.Where(s => s.Group == "startup" && s.Ready); } }

        public static Plan Scan(bool files, bool platinum = true)
        {
            var plan = new Plan { Settings = SystemOptions.All(platinum) };
            foreach (var s in plan.Settings) s.Inspect();
            plan.Files = files ? TempCleaner.Run(false) : new CleanupResult();
            plan.Time = DateTime.Now;
            return plan;
        }

        public List<Setting> Selected(Preferences prefs, HashSet<string> startup)
        {
            return Settings.Where(s => s.Ready &&
                ((s.Group == "effects" && prefs.Effects) || (s.Group == "power" && prefs.Power)
                || (s.Group == "delay" && prefs.Delay)
                || (s.Group == "startup" && startup.Contains(s.Key)))).ToList();
        }

        public static bool IsExtra(Setting s)
        {
            return s.Group == "registry" || s.Group == "gaming" || s.Group == "service"
                || s.Group == "network" || s.Group == "input";
        }

        public List<Setting> Extended(Preferences prefs, HashSet<string> startup, HashSet<string> omitted)
        {
            var items = Selected(prefs, startup);
            items.AddRange(Settings.Where(s => IsExtra(s) && s.Ready && !omitted.Contains(s.Key)));
            return items;
        }
    }

    internal sealed class Engine
    {
        readonly Preferences prefs;
        readonly Action<Preferences> save;
        public Engine(Preferences state, Action<Preferences> persist)
        {
            prefs = state;
            save = persist;
        }

        public Session Apply(List<Setting> chosen, bool clean, bool auto, bool platinum = false, bool internet = false)
        {
            if (auto && (platinum || internet || chosen.Any(s => Plan.IsExtra(s) || s.Group == "startup" || s.Group=="internet")))
                throw new InvalidOperationException("These settings require an interactive session.");
            if (internet && (platinum || clean || chosen.Any(s=>s.Group!="network" && s.Key!="internet.bandwidth")))
                throw new InvalidOperationException("Only connection settings can be changed here.");
            var session = new Session { Automatic = auto, Cleanup = clean, Platinum = platinum, Internet=internet };
            prefs.History.Insert(0, session);
            // Bound history without losing any outstanding backups.
            foreach (var item in prefs.History.Skip(30).Where(s => s.Pending == 0).ToArray())
                prefs.History.Remove(item);
            try { save(prefs); }
            catch { prefs.History.Remove(session); throw; }
            foreach (var s in chosen.Where(option => option.Ready))
            {
                var record = new Change { Key = s.Key, Label = s.Label, Before = s.Before, After = s.Goal };
                session.Changes.Add(record);
                try { if (s.Read() != s.Before) throw SystemOptions.Conflict(); }
                catch (Exception ex) { record.Error = SystemOptions.Explain(ex); save(prefs); continue; }

                // Save a recoverable record BEFORE the API call, including on abrupt exit.
                record.Applied = true;
                try { save(prefs); }
                catch { record.Applied = false; record.Error = "Unable to save the backup."; throw; }
                try
                {
                    s.Write(s.Before, s.Goal);
                    if (s.Read() != s.Goal) throw new InvalidOperationException("The new value could not be verified.");
                }
                catch (Exception ex)
                {
                    record.Error = SystemOptions.Explain(ex);
                    try { record.Applied = s.Read() == s.Goal; }
                    catch { /* Leave undo available if the current value cannot be checked. */ }
                }
                save(prefs);
            }

            if (clean)
            {
                var result = TempCleaner.Run(true);
                session.Recycled = result.Count;
                session.Bytes = result.Bytes;
                session.CleanupNote = result.Error ?? (result.Limited ? "Reached the safety limit. Scan again for remaining files." : null);
                if (result.Count == 0 && session.CleanupNote == null) session.CleanupNote = "No eligible files could be moved.";
                save(prefs);
            }
            return session;
        }

        public static bool CanUndo(Preferences state, Session session)
        {
            if (session.Pending == 0 || !state.History.Contains(session)) return false;
            var keys = new HashSet<string>(session.Changes.Where(c => c.Applied && !c.Restored).Select(c => c.Key));
            return !state.History.TakeWhile(s => s != session).SelectMany(s => s.Changes)
                .Any(c => c.Applied && !c.Restored && keys.Contains(c.Key));
        }

        public void Undo(Session session, List<Setting> available)
        {
            if (!CanUndo(prefs, session))
                throw new InvalidOperationException("Undo more recent changes first.");
            foreach (var c in session.Changes.Where(x => x.Applied && !x.Restored).Reverse())
            {
                try
                {
                    var setting = available.Single(x => x.Key == c.Key);
                    var current = setting.Read();
                    if (current != c.Before)
                    {
                        if (current != c.After || c.After != setting.Goal) throw SystemOptions.Conflict();
                        setting.Write(c.After, c.Before);
                        if (setting.Read() != c.Before) throw new InvalidOperationException("Could not verify the restored value.");
                    }
                    c.Restored = true;
                    c.Error = null;
                }
                catch (Exception ex) { c.Error = "Undo skipped. " + SystemOptions.Explain(ex); }
                save(prefs);
            }
        }
    }
}
