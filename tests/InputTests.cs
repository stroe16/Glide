using System;
using System.Linq;
using System.Windows;

namespace Glide
{
    internal static class InputTests
    {
        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
        }

        static void ExpectConflict(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Expected a conflict.");
        }

        // Only simulated mouse data ever reaches Write in this test program.
        static void SimulatedMouse()
        {
            int writes = 0;
            int[] state = { 7, 13, 2 };
            Func<Setting> fresh = () => InputOptions.Mouse(() => state, next => { ++writes; state = next; });
            var mouse = fresh();
            mouse.Inspect();
            Check(mouse.Ready && mouse.Before == "7,13,2" && mouse.Goal == "7,13,0", "Keep both thresholds");
            Check(InputOptions.Describe(mouse.Key, mouse.Before, mouse.Goal).Contains("On → Off"), "Mouse description");
            state[1] = 15;
            Check(mouse.Read() == "7,15,2" && mouse.Goal == "7,13,0", "Freeze the goal after inspection");
            ExpectConflict(() => mouse.Write(mouse.Before, mouse.Goal));
            state[1] = 13;
            mouse.Write(mouse.Before, mouse.Goal);
            Check(writes == 1 && state.SequenceEqual(new[] { 7, 13, 0 }), "Apply keeps thresholds intact");
            var undo = fresh();
            Check(undo.Read() == mouse.Goal && undo.Goal == mouse.Goal, "Fresh undo goal");
            ExpectConflict(() => undo.Write(mouse.Goal, "1,2,2"));
            ExpectConflict(() => undo.Write(mouse.Goal, "7,13,3"));
            state[0] = 9;
            ExpectConflict(() => undo.Write(mouse.Goal, mouse.Before));
            state[0] = 7;
            undo.Write(mouse.Goal, mouse.Before);
            Check(writes == 2 && state.SequenceEqual(new[] { 7, 13, 2 }), "Undo restores original triple");
            state[2] = 0;
            mouse.Inspect();
            Check(!mouse.Ready, "Skip if acceleration is already disabled");
            state[2] = 9;
            mouse.Inspect();
            Check(!mouse.Ready && mouse.Error != null, "Protect custom settings");
            mouse = InputOptions.Mouse(() => new[] { 1, 2, 1 }, ignored => { });
            mouse.Inspect();
            ExpectConflict(() => mouse.Write(mouse.Before, mouse.Goal));
        }

        static void ReadOnlyChecks()
        {
            var options = InputOptions.All().ToDictionary(s => s.Key);
            Check(options.Count == 4 && options.Values.All(s => s.Group == "input"), "Input keys");
            Check(options["input.delay"].Goal == "0" && options["input.speed"].Goal == "31"
                && options["input.trails"].Goal == "0", "Numeric targets");
            foreach (var s in options.Values)
            {
                s.Inspect();
                Console.WriteLine("{0}    {1}", s.Key, InputOptions.Detail(s));
                if (s.Error != null && s.Error.Contains("Filter Keys"))
                {
                    Check(!s.Ready && (s.Key == "input.delay" || s.Key == "input.speed"), "Protect keyboard");
                    continue;
                }
                Check(s.Error == null && s.Read() == s.Before && s.Goal != null, s.Error ?? "Stable read");
                Check(s.Ready == (s.Before != s.Goal), "Skip unchanged settings");
                if (s.Key == "input.delay") Check(Int32.Parse(s.Before) == SystemParameters.KeyboardDelay, "WPF delay");
                if (s.Key == "input.speed") Check(Int32.Parse(s.Before) == SystemParameters.KeyboardSpeed, "WPF rate");
                if (s.Key == "input.trails") Check(s.Before != "1", "Normalize disabled trails");
                Check(InputOptions.Describe(s.Key, s.Before, s.Goal).Contains(" → "), "History display");
            }
        }

        [STAThread]
        public static int Main()
        {
            try
            {
                SimulatedMouse();
                ReadOnlyChecks();
                Console.WriteLine("Input tests passed.");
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
