using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Glide
{
    internal static class TempCleanerTests
    {
        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
        }

        static string Fixture(string folder, string name, int days)
        {
            string path = Path.Combine(folder, name);
            File.WriteAllBytes(path, new byte[111]);
            DateTime stamp = DateTime.UtcNow.AddDays(-days);
            File.SetCreationTimeUtc(path, stamp);
            File.SetLastWriteTimeUtc(path, stamp);
            File.SetLastAccessTimeUtc(path, stamp);
            return path;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern bool CreateHardLink(string link, string target, IntPtr security);

        public static void Main() { Run(); }

        public static void Run()
        {
            // Only temporary fixtures beside this executable. Never invoke the Shell's delete operation.
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixture-" + Guid.NewGuid().ToString("N"));
            string nested = Path.Combine(folder, "folder.tmp");
            Directory.CreateDirectory(nested);
            try
            {
                string stale = Fixture(folder, "old.TmP", 15);
                Fixture(folder, "recent.tmp", 13);
                File.SetLastWriteTimeUtc(Fixture(folder, "modified.tmp", 30), DateTime.UtcNow);
                File.SetLastAccessTimeUtc(Fixture(folder, "accessed.tmp", 30), DateTime.UtcNow);
                File.SetCreationTimeUtc(Fixture(folder, "new.tmp", 30), DateTime.UtcNow);
                Fixture(folder, "other.tmp.txt", 30);
                Fixture(nested, "nested.tmp", 30);
                File.SetAttributes(Fixture(folder, "hidden.tmp", 30), FileAttributes.Hidden);
                File.SetAttributes(Fixture(folder, "readonly.tmp", 30), FileAttributes.ReadOnly);
                File.SetAttributes(Fixture(folder, "system.tmp", 30), FileAttributes.System);
                string target = Fixture(folder, "data.txt", 20);
                Check(CreateHardLink(Path.Combine(folder, "linked.tmp"), target, IntPtr.Zero), "Hard-link fixture");
                using (FileStream held = File.OpenRead(Fixture(folder, "active.tmp", 30)))
                {
                    CleanupResult preview = TempCleaner.Scan(folder, null);
                    Check(preview.Error == null && !preview.Limited, preview.Error ?? "Unexpected scan limit");
                    Check(preview.Count == 1 && preview.Bytes == 111, "Preview stale top-level files only");
                    Check(File.Exists(stale), "Preview preserved the file");

                    CleanupResult refused = TempCleaner.Scan(folder, delegate { return false; });
                    Check(refused.Count == 0 && refused.Bytes == 0 && refused.Skipped > 0, "No false successes");
                    bool checkedIdentity = false;
                    CleanupResult applied = TempCleaner.Scan(folder, delegate(string path, Func<bool> safe)
                    {
                        if (path != stale || !safe()) return false;
                        File.Move(path, Path.Combine(nested, "moved.tmp"));
                        Fixture(folder, "old.TmP", 15);
                        checkedIdentity = !safe();
                        return true;
                    });
                    Check(applied.Error == null && applied.Count == 1 && applied.Bytes == 111, "Mock move");
                    Check(checkedIdentity, "Reject replaced files");
                }

                Check(TempCleaner.Scan(Path.Combine(folder, ".."), null).Error != null, "Reject traversal");
                for (int i = 0; i < 101; ++i) Fixture(folder, i + ".tmp", 15);
                CleanupResult limited = TempCleaner.Scan(folder, null);
                Check(limited.Count == 100 && limited.Limited, "Bounded work");
            }
            finally
            {
                foreach (string dir in new[] { nested, folder })
                {
                    foreach (string file in Directory.GetFiles(dir))
                    {
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                    Directory.Delete(dir);
                }
            }
            bool valid = true;
            RecycleGuard guard = new RecycleGuard(delegate { return valid; });
            IntPtr com = Marshal.GetComInterfaceForObject(guard, typeof(IRecycleProgress));
            Marshal.Release(com);
            Check(guard.PreDeleteItem(0, IntPtr.Zero) < 0, "Veto permanent deletion");
            Check(guard.PreDeleteItem(0x80, IntPtr.Zero) == 0, "Accept recycle request");
            valid = false;
            Check(guard.PreDeleteItem(0x80, IntPtr.Zero) < 0, "Veto changed file");
            guard.PostDeleteItem(0x80, IntPtr.Zero, 0, IntPtr.Zero);
            Check(!guard.Recycled, "Missing Recycle Bin item");
            guard.PostDeleteItem(0x80, IntPtr.Zero, -1, new IntPtr(1));
            Check(!guard.Recycled, "Failed operation");
            guard.PostDeleteItem(0x80, IntPtr.Zero, 0x270008, new IntPtr(1));
            Check(guard.Recycled, "Successful recycle");
            Console.WriteLine("Temp scan, simulated recycle, and safety checks passed.");
        }
    }
}
