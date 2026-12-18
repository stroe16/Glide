using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Glide
{
    internal static class MonitorTests
    {
        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
        }

        static ProcessUsage Usage(int pid, string name, long created, double seconds, int bytes)
        {
            return new ProcessUsage { Id = pid, Name = name, Created = created,
                CpuTicks = (long)(seconds * TimeSpan.TicksPerSecond), Bytes = bytes };
        }

        static void Sampler()
        {
            var sampler = new AppSampler();
            var first = new Dictionary<int,ProcessUsage> {
                {11, Usage(11, "Test", 10, 4, 1024)},
                {12, Usage(12, "test", 11, 2, 1024)},
                {13, Usage(13, "Reused", 12, 5, 4000)},
                {14, Usage(14, "Reset", 13, 1, 200)},
                {15, Usage(15, "Skipped", 0, 0, 1)}
            };
            long second = Stopwatch.Frequency;
            var grouped = sampler.Group(first, second, 4);
            Check(grouped.Count == 4 && grouped.All(x => Double.IsNaN(x.CpuPercent)), "Warm-up sample");
            Check(grouped[1].Bytes == 2048 && grouped[1].ProcessCount == 2, "Grouped working sets");
            var next = new Dictionary<int, ProcessUsage> {
                {11, Usage(11, "Test", 10, 5, 1024)},
                {12, Usage(12, "test", 11, 2.5, 500)},
                {13, Usage(13, "Reused", 15, 11, 4000)},
                {14, Usage(14, "Reset", 13, 0, 200)},
                {15, Usage(15, "Skipped", 0, 0, 1)}
            };
            for (int i = 20; i < 30; i++) next.Add(i, Usage(i, "Worker" + i, 35, .1, 42));
            grouped = sampler.Group(next, 3 * second, 4);
            Check(grouped.Count == 14 && grouped[0].Name == "Reused", "All groups sorted by memory");
            Check(grouped[1].CpuPercent == 18.75 && grouped[1].Bytes == 1524, "Normalized process deltas");
            Check(AppList.Order(grouped,"",false,true,false)[0].Name=="Test","CPU sort");
            Check(AppList.Order(grouped,"",false,false,false)[0].Name=="Reused","Memory sort");
            Check(AppList.Order(grouped," worker",false,false,true).Count==10,"Case insensitive search");
            Check(AppList.Order(grouped,"",true,true,false).Count==0,"Closable filter");
            grouped[0].CpuPercent=5.0;
            Check(AppList.Order(grouped,"",false,true,true)[0].Name=="Reused","CPU ascending and unknown last");
            grouped[0].CpuPercent=Double.NaN;
            Check(grouped.Count(x => !Double.IsNaN(x.CpuPercent)) == 1, "Skip PID reuse, reset and unknown process");
            Check(sampler.Group(next, 14 * second, 4).All(x => Double.IsNaN(x.CpuPercent)), "Pause resets stale intervals");
        }

        static AppWindows.Target Target(int hwnd = 42, int pid = 123456789, uint thread = 43, long start = 100, string name = "TestApp")
        {
            return new AppWindows.Target(new IntPtr(hwnd), pid, thread, start, name);
        }

        // Every close action is injected. No native Window messages are posted.
        static void Windows()
        {
            var app = new AppUsage { Name = "TestApp" };
            var owned = new HashSet<int> { 123456789 };
            var sent = new List<IntPtr>();
            Func<IntPtr, bool> send = hwnd => { sent.Add(hwnd); return true; };
            Check(!app.CanClose && AppWindows.Deliver(app, owned, h => Target(), send) == 0, "No target");
            app.Windows.Add(Target());
            Check(app.CanClose && app.WindowCount == 1, "Close available");
            foreach (var stale in new[] { null, Target(hwnd: 44), Target(pid: 456), Target(thread: 55),
                    Target(start: 102), Target(name: "Other") })
                Check(AppWindows.Deliver(app, owned, h => stale, send) == 0, "Changed identity");
            Check(AppWindows.Deliver(app, new HashSet<int>(), h => Target(), send) == 0, "No longer in user session");
            Check(AppWindows.Deliver(app, owned, h => { throw new Exception(); }, send) == 0, "Cannot verify");
            Check(AppWindows.Deliver(app, owned, h => Target(), h => false) == 0, "OS refused");
            foreach (string name in new[] { "Glide", "EXPLORER", "sihost", "DWM", "SecHealthUI", "lsass", "svchost" })
            {
                var excluded = new AppUsage { Name = name };
                excluded.Windows.Add(Target(name: name));
                Check(AppWindows.Deliver(excluded, owned, h => Target(name: name), send) == 0, "Protected " + name);
            }
            Check(sent.Count == 0, "Rejected all unsafe targets");
            app.Windows.Add(Target()); // duplicate
            app.Windows.Add(Target(hwnd: 0));
            app.Windows.Add(Target(hwnd: 0xffff));
            app.Windows.Add(Target(hwnd: 99));
            int result = AppWindows.Deliver(app, owned, h => Target(hwnd: h.ToInt32()), send);
            Check(result == 2 && sent.SequenceEqual(new[] { new IntPtr(42), new IntPtr(99) }), "Only distinct reviewed windows");
        }

        public static int Main()
        {
            try
            {
                Sampler();
                Windows();
                Console.WriteLine("Monitor sampling, simulated close requests and window identity checks passed.");
                return 0;
            }
            catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
