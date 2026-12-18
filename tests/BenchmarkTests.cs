using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Glide
{
    internal static class BenchmarkTests
    {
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

        static void MathAndVariability()
        {
            double spread;
            double median = Benchmark.Summarize(new double[] {100, 103, 1, 99, 101, 100000, 98}, out spread);
            Check(median == 100 && spread == 5, "Sort, take median and exclude extreme rates from spread");
            Check(Benchmark.Summarize(Enumerable.Repeat(42.0, 7).ToArray(), out spread) == 42 &&
                  spread == 0, "Identical rates have zero spread");
            Expect<ArgumentException>(() => Benchmark.Summarize(null, out spread));
            Expect<ArgumentException>(() => Benchmark.Summarize(new double[6], out spread));
            foreach (var bad in new[] { -1.0, 0, double.NaN, double.PositiveInfinity })
            {
                var invalid = Enumerable.Repeat(1.0, 7).ToArray();
                invalid[2] = bad;
                Expect<ArgumentException>(() => Benchmark.Summarize(invalid, out spread));
                Check(double.IsNaN(Benchmark.Change(bad, 1, true)), "Reject invalid baseline");
            }
            Check(Benchmark.Change(8, 10, true) == 25, "Throughput increase is positive");
            Check(Benchmark.Change(8, 10, false) == -25, "Latency increase is negative");
            Check(Benchmark.Change(10, 8, false) == 20, "Latency decrease is positive");
            Check(Benchmark.Change(10, 8, true) == -20, "Throughput decrease is negative");
            Check(Benchmark.Change(10, 10, true) == 0, "No movement");
            Check(Benchmark.Change(10, 0, false) == 100, "Zero delay is valid");
            Check(double.IsNaN(Benchmark.Change(10, double.PositiveInfinity, true)) &&
                  double.IsNaN(Benchmark.Change(10, -1, false)), "Reject invalid follow-up");
            Check(double.IsNaN(Benchmark.Change(1, 2, true, -1, 0)) &&
                  double.IsNaN(Benchmark.Change(1, 2, true, 0, double.NaN)), "Reject invalid spreads");
            Check(!Benchmark.IsMeaningful(3) && !Benchmark.IsMeaningful(-3) &&
                  Benchmark.IsMeaningful(3.1), "Strict 3 percent floor");
            Check(!Benchmark.IsMeaningful(9, 4, 5) && Benchmark.IsMeaningful(-10, 4, 5),
                  "Require movement beyond both runs' variation in either direction");
            Check(!Benchmark.IsMeaningful(double.NaN) && !Benchmark.IsMeaningful(10, -1, 1),
                  "No improvement reported for invalid data");
        }

        static void Cancellation()
        {
            using (var source = new CancellationTokenSource())
            {
                source.Cancel();
                Expect<OperationCanceledException>(() => Benchmark.Run(null, source.Token));
            }
            using (var source = new CancellationTokenSource())
            {
                int updates = 0;
                Expect<OperationCanceledException>(() => Benchmark.Run(message => {
                    updates++;
                    source.Cancel();
                }, source.Token));
                Check(updates == 1, "Cancellation during the first sample stops before the workloads");
            }
        }

        static void ComparedSettings()
        {
            var before=new BenchRecord { Active={"Existing","Effects"} };
            var after=new BenchRecord { Active={"Existing","Power mode"} };
            var details=after.ChangesSince(before);
            Check(before.Difference(after)==2 && !details.Contains("Existing") &&
                details.StartsWith("Applied") && details.Contains("Power mode") &&
                details.Contains("Restored") && details.EndsWith("Effects"),"Applied and restored labels");
            Check(before.ChangesSince(before)=="","Unchanged labels");
        }

        // Keep routine test runs lightweight. Opt in to a real seven-second measurement.
        static void Live()
        {
            var monitor = new Metrics();
            monitor.Sample(false);
            Thread.Sleep(650);
            var status = monitor.Sample(false);
            if (!(status.CpuPercent < 50) || status.RamAvailable < 512L * 1024 * 1024)
                throw new InvalidOperationException("PC is busy. Wait before running --workload.");
            var updates = new List<string>();
            var start = DateTime.UtcNow;
            var timer = Stopwatch.StartNew();
            BenchResult result = Benchmark.Run(updates.Add, CancellationToken.None);
            timer.Stop();
            Check(result.TimeUtc >= start && result.TimeUtc <= DateTime.UtcNow &&
                  result.TimeUtc.Kind == DateTimeKind.Utc && result.Version == Benchmark.Version, "Result metadata");
            Check(result.LoadPercent >= 0 && result.LoadPercent <= 100 && result.AvailableBytes > 0,
                  "Resource context");
            Check(result.CpuMillionPerSec > 0 && result.MemoryGiBPerSec > 0 &&
                  !double.IsInfinity(result.CpuMillionPerSec) && !double.IsInfinity(result.MemoryGiBPerSec),
                  "Finite positive throughput");
            Check(result.CpuSpreadPercent >= 0 && result.MemorySpreadPercent >= 0 &&
                  !double.IsInfinity(result.CpuSpreadPercent) && !double.IsInfinity(result.MemorySpreadPercent),
                  "Finite variability");
            Check(updates.Count(m => m.StartsWith("Sorting integers")) == 7 &&
                  updates.Count(m => m.StartsWith("Copying memory")) == 7, "Seven rounds per workload");
            Console.WriteLine("Completed in {0:F2} s. CPU {1:F2} M items/s (spread {2:F1}%). Memory {3:F2} GiB/s (spread {4:F1}%). Background load {5:F0}%.",
                timer.Elapsed.TotalSeconds, result.CpuMillionPerSec, result.CpuSpreadPercent,
                result.MemoryGiBPerSec, result.MemorySpreadPercent, result.LoadPercent);
        }

        public static int Main(string[] args)
        {
            try
            {
                MathAndVariability();
                ComparedSettings();
                Cancellation();
                Console.WriteLine("Benchmark math, noise checks and cancellation passed.");
                if (args.Contains("--workload")) Live();
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
