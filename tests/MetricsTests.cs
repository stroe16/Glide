using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Glide
{
    internal static class MetricsTests
    {
        private static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
        }

        public static void Main()
        {
            Metrics monitor = new Metrics();
            MachineSample first = monitor.Sample(false);
            Check(first.Apps.Count == 0, "Details disabled");
            Check(double.IsNaN(first.CpuPercent), "No CPU percentage until two samples");
            Thread.Sleep(500);
            Stopwatch timer = Stopwatch.StartNew();
            MachineSample next = monitor.Sample(true);
            timer.Stop();
            Check(next.Uptime > first.Uptime, "Uptime must increase");
            Check(next.CpuPercent >= 0 && next.CpuPercent <= 100, "CPU range");
            Check(next.RamTotal > 0 && next.RamAvailable >= 0 &&
                  next.RamAvailable <= next.RamTotal, "RAM range");
            Check(!String.IsNullOrEmpty(next.CpuName) && !String.IsNullOrEmpty(next.WindowsName)
                  && !String.IsNullOrEmpty(next.ComputerName), "Machine metadata");
            Check(next.Drives.Count > 0 && next.Drives[0].IsSystem, "System drive first");
            Check(next.Drives.All(d => d.Name.EndsWith(":") && d.Free >= 0 &&
                  d.Free <= d.Total && d.Total > 0), "Drive capacity");
            Check(next.Apps.Count > 0 && next.Apps.All(a => a.ProcessCount > 0), "Current user app list");
            Check(next.Apps.All(a => Double.IsNaN(a.CpuPercent)), "CPU needs a previous detail sample");
            Check(next.Apps.All(a => a.Bytes > 0 && a.Name.IndexOfAny(new[] {'\\','/'}) < 0),
                  "Only process names and positive sizes");
            Check(next.Apps.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                  == next.Apps.Count, "One entry per process name");
            Check(next.Apps.SequenceEqual(next.Apps.OrderByDescending(a => a.Bytes)), "Largest first");
            Thread.Sleep(250);
            var later = monitor.Sample(true);
            Check(later.Apps.Any(a => !Double.IsNaN(a.CpuPercent)) &&
                later.Apps.All(a => Double.IsNaN(a.CpuPercent) || (a.CpuPercent >= 0 && a.CpuPercent <= 100)),
                "Per-app CPU counters");
            Check(monitor.Sample(false).Apps.Count == 0, "Details do not leak between samples");
            Console.WriteLine("Found {0} closeable app groups and {1} eligible windows.",
                later.Apps.Count(a => a.CanClose), later.Apps.Sum(a => a.WindowCount));
            Console.WriteLine("Metrics passed on {0}. {1} drives, {2} app groups. Detail read took {3} ms.",
                next.WindowsName, next.Drives.Count, next.Apps.Count, timer.ElapsedMilliseconds);
        }
    }
}
