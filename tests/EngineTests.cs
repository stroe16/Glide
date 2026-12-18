using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Glide
{
    internal static class EngineTests
    {
        // Every engine operation uses these simulated settings, a supplied save
        // callback, and clean=false. No registry, power, SPI or Shell writes.
        sealed class Fake
        {
            public readonly Setting Option;
            public string Value;
            public int Writes;

            public Fake(string key, string value = "on", string goal = "off")
            {
                Value = value;
                Option = new Setting {
                    Key = key, Label = "Test " + key, Goal = goal, Read = () => Value,
                    Write = (expected, next) => {
                        if (expected != Value) throw SystemOptions.Conflict();
                        ++Writes;
                        Value = next;
                    }
                };
                Option.Inspect();
            }
        }

        static List<Setting> Options(params Fake[] fakes)
        {
            return fakes.Select(f => f.Option).ToList();
        }

        static void Check(bool passed, string message)
        {
            if (!passed) throw new Exception(message);
        }

        static void Expect<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception("Expected " + typeof(T).Name);
        }

        static void Selection()
        {
            var ready = new Fake("effects.windows");
            var done = new Fake("effects.scroll", "off");
            var failed = new Fake("effects.menus");
            failed.Option.Read = () => { throw new UnauthorizedAccessException(); };
            failed.Option.Inspect();
            var power = new Fake("power.ac", Guid.Empty.ToString(), SystemOptions.Best);
            var launcher = new Fake("startup.Test", "test-app", "");
            var inactive = new Fake("startup.Other", "", "");
            var plan = new Plan { Settings = Options(ready, done, failed, power, launcher, inactive) };
            var prefs = new Preferences();
            var startup = new HashSet<string>();
            Check(plan.Power == power.Option && plan.Effects.Count() == 3, "Group settings");
            Check(plan.Launchers.Single() == launcher.Option, "Only active launchers");
            Check(plan.Selected(prefs, startup).SequenceEqual(Options(ready, power)), "Default selection");
            prefs.Effects = false;
            startup.Add(launcher.Option.Key);
            startup.Add(inactive.Option.Key);
            Check(plan.Selected(prefs, startup).SequenceEqual(Options(power, launcher)), "Explicit launcher opt-in");
            prefs.Power = false;
            startup.Clear();
            Check(!plan.Selected(prefs, startup).Any(), "All options disabled");
            var delay = new Fake("delay.menu", "400", "150");
            plan.Settings.Add(delay.Option);
            Check(plan.Selected(prefs, startup).Single() == plan.Delay, "Default submenu delay eligible");
            delay.Value = "600";
            delay.Option.Inspect();
            Check(!plan.Delay.Ready && !plan.Selected(prefs, startup).Any(), "Preserve custom delay");
            var result = new Engine(prefs, delegate { }).Apply(Options(done, failed), false, false);
            Check(result.Changes.Count == 0 && done.Writes + failed.Writes == 0, "Skip unavailable and unchanged settings");
        }

        static void ApplyUndo()
        {
            var prefs = new Preferences();
            var a = new Fake("effects.windows");
            var b = new Fake("effects.scroll");
            var options = Options(a, b);
            var events = new List<string>();
            foreach (var item in options)
            {
                var write = item.Write;
                item.Write = (expected, next) => {
                    events.Add("write " + item.Key + " " + next);
                    write(expected, next);
                };
            }
            var engine = new Engine(prefs, p => {
                // Snapshot the backup at save time, before callbacks can mutate it.
                var latest = p.History.First().Changes.LastOrDefault();
                if (latest != null && latest.Applied && !latest.Restored)
                    events.Add("saved " + latest.Key + " " + latest.Before + " " + latest.After);
            });
            var session = engine.Apply(options, false, true);
            Check(session.Automatic && !session.Cleanup && session.Pending == 2 && session.Errors == 0,
                "Successful automated session");
            foreach (var item in options)
            {
                int saved = events.IndexOf("saved " + item.Key + " on off");
                Check(saved >= 0 && saved < events.IndexOf("write " + item.Key + " off"), "Persist before each write");
            }
            Check(a.Value == "off" && b.Value == "off", "Both values changed");
            events.Clear();
            engine.Undo(session, options);
            Check(events.Where(e => e.StartsWith("write")).SequenceEqual(new[] {
                "write effects.scroll on", "write effects.windows on" }), "Undo in reverse order");
            Check(session.Pending == 0 && session.Errors == 0 && a.Value == "on" && b.Value == "on", "Restore originals");
        }

        static void SaveFailure()
        {
            var prefs = new Preferences();
            var a = new Fake("effects.windows");
            var engine = new Engine(prefs, p => { throw new IOException(); });
            Expect<IOException>(() => engine.Apply(Options(a), false, false));
            Check(a.Writes == 0 && !prefs.History.Any(), "No writes on initial save failure");
            engine = new Engine(prefs, p => {
                if (p.History.First().Pending > 0) throw new IOException();
            });
            Expect<IOException>(() => engine.Apply(Options(a), false, false));
            Check(a.Writes == 0 && prefs.History.First().Pending == 0, "No writes if the backup cannot be persisted");
        }

        static void Conflicts()
        {
            var prefs = new Preferences();
            var engine = new Engine(prefs, delegate { });
            var drifted = new Fake("startup.Test", "old", "");
            drifted.Value = "replacement";
            var result = engine.Apply(Options(drifted), false, false);
            Check(result.Pending == 0 && result.Errors == 1 && drifted.Writes == 0, "Recheck stale scan before applying");

            var a = new Fake("effects.windows");
            var b = new Fake("startup.Other", "original", "");
            var options = Options(a, b);
            result = engine.Apply(options, false, false);
            a.Value = "on"; // Already restored outside the app.
            b.Value = "updated";
            engine.Undo(result, options);
            Check(result.Pending == 1 && result.Errors == 1 && a.Writes == 1 && b.Writes == 1,
                "Avoid overwriting a third value or writing an already-restored setting");
            b.Value = "";
            engine.Undo(result, options);
            Check(b.Value == "original" && result.Pending == 0 && result.Errors == 0, "Retry only unresolved undo");
        }

        static void PartialFailure()
        {
            var prefs = new Preferences();
            var engine = new Engine(prefs, delegate { });
            var denied = new Fake("effects.menus");
            var unchanged = new Fake("effects.scroll");
            var interrupted = new Fake("effects.windows");
            var other = new Fake("effects.tooltips");
            denied.Option.Write = delegate { throw new UnauthorizedAccessException(); };
            unchanged.Option.Write = delegate { };
            var write = interrupted.Option.Write;
            interrupted.Option.Write = (before, after) => { write(before, after); throw new IOException(); };
            var options = Options(denied, unchanged, interrupted, other);
            var result = engine.Apply(options, false, false);
            Check(result.Errors == 3 && result.Pending == 2 && other.Value == "off", "Continue after failures, verify writes");
            Check(result.Changes[2].Applied && interrupted.Value == "off", "Retain backup after partial write");
            interrupted.Option.Write = write;
            engine.Undo(result, options);
            Check(result.Pending == 0 && result.Errors == 2 && interrupted.Value == "on" && other.Value == "on",
                "Restore partial successes, preserve unrelated error history");
        }

        static void History()
        {
            var prefs = new Preferences();
            var engine = new Engine(prefs, delegate { });
            var a = new Fake("effects.windows");
            var options = Options(a);
            var old = engine.Apply(options, false, false);
            a.Value = "on";
            var recent = engine.Apply(options, false, false);
            Expect<InvalidOperationException>(() => engine.Undo(old, options));
            Check(a.Value == "off", "Newest backup takes precedence for the same key");
            engine.Undo(recent, options);
            for (int i = 0; i < 35; i++) engine.Apply(Options(), false, false);
            Check(prefs.History.Contains(old) && !prefs.History.Contains(recent), "Trim completed records, keep outstanding backups");
            engine.Undo(old, options);
            Check(old.Pending == 0, "Original backup remains usable");
        }

        static void Cadence()
        {
            var now = new DateTime(2026, 12, 17, 15, 0, 0, DateTimeKind.Utc);
            var prefs = new Preferences();
            Check(!Weekly.Due(prefs, now), "Never run without opt-in");
            prefs.Auto = true;
            Check(Weekly.Due(prefs, now), "First automatic check");
            prefs.LastCheck = now.AddDays(-7);
            Check(Weekly.Due(prefs, now), "Run at the seven-day boundary");
            Check(!Weekly.Due(prefs, now.AddTicks(-1)), "Wait seven full days");
            Check(!Weekly.Due(prefs, now.AddDays(-8)), "Ignore a future timestamp");
        }

        // Optional because Windows DPAPI needs a loaded profile. The only test
        // file is a new, random fixture next to this executable in build.
        static void StoreFixture()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            Check(new DirectoryInfo(dir).Name.Equals("build", StringComparison.OrdinalIgnoreCase), "Run --store under build");
            string path = Path.Combine(dir, "test-" + Guid.NewGuid().ToString("N") + ".dat");
            var prefs = new Preferences { Auto = true, LastCheck = DateTime.UtcNow };
            try
            {
                var engine = new Engine(prefs, p => Store.Write(path, p));
                var option = new Fake("startup.Test", "sample-Ω", "");
                engine.Apply(Options(option), false, false);
                var loaded = Store.Read(path);
                Check(loaded.Auto && loaded.LastCheck == prefs.LastCheck && loaded.History.Single().Pending == 1,
                    "Round-trip settings and backups");
                new Engine(loaded, p => Store.Write(path, p)).Undo(loaded.History.Single(), Options(option));
                Check(option.Value == "sample-Ω" && Store.Read(path).History.Single().Pending == 0, "Undo after reload");
                var data = File.ReadAllBytes(path);
                data[data.Length / 2] ^= 1;
                File.WriteAllBytes(path, data);
                Expect<CryptographicException>(() => Store.Read(path));
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        public static int Main(string[] args)
        {
            try
            {
                Selection();
                ApplyUndo();
                SaveFailure();
                Conflicts();
                PartialFailure();
                History();
                Cadence();
                Console.WriteLine("Engine, plan and weekly tests passed.");
                if (args.Contains("--store"))
                {
                    StoreFixture();
                    Console.WriteLine("Protected storage tests passed.");
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }
    }
}
