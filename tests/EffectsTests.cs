using System;
using System.Windows;

namespace Glide
{
    internal static class EffectsTests
    {
        [STAThread]
        public static int Main()
        {
            try
            {
                Run();
                Console.WriteLine("Visual effect read tests passed.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        // Compare to WPF's own read-only wrappers. Never set an effect here.
        private static void Run()
        {
            if (string.Join(",", Effects.Keys) != "windows,menus,combos,scroll,tooltips")
                throw new Exception("Unexpected effect keys.");

            Verify("windows", SystemParameters.MinimizeAnimation);
            Verify("menus", SystemParameters.MenuAnimation);
            Verify("combos", SystemParameters.ComboBoxAnimation);
            Verify("scroll", SystemParameters.ListBoxSmoothScrolling);
            Verify("tooltips", SystemParameters.ToolTipAnimation);
            if (SystemParameters.MenuShowDelay != Effects.MenuDelay()) throw new Exception("Incorrect menu delay.");
            Console.WriteLine("Submenu delay = " + Effects.MenuDelay() + " ms");

            foreach (string key in new[] { null, "", "unknown" })
            {
                try { Effects.Get(key); }
                catch (ArgumentException) { continue; }
                throw new Exception("Expected unknown key to be rejected.");
            }
        }

        private static void Verify(string key, bool expected)
        {
            bool actual = Effects.Get(key);
            if (actual != expected)
                throw new Exception(key + " differs from WPF SystemParameters.");
            Console.WriteLine("{0} enabled = {1}", key, actual);
        }
    }
}
