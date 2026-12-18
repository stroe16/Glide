using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Glide
{
    public sealed class BenchResult
    {
        public int Version;
        public DateTime TimeUtc;
        public double CpuMillionPerSec, MemoryGiBPerSec;
        public double CpuSpreadPercent, MemorySpreadPercent;
        public double LoadPercent;
        public long AvailableBytes;
    }

    internal static class Benchmark
    {
        // Change the version if either workload, timing or scoring changes.
        public const int Version = 1;
        const int Rounds = 7, RoundMs = 340, WarmupMs = 260;
        const int Items = 32768, BlockBytes = 32 * 1024 * 1024;
        const int MinAvailableBytes = 192 * 1024 * 1024;

        [DllImport("ntdll.dll", ExactSpelling = true)]
        static extern void RtlMoveMemory(IntPtr target, IntPtr source, UIntPtr bytes);

        public static BenchResult Run(Action<string> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (progress == null) progress = delegate { };
            progress("Measuring current CPU load and available memory…");
            var monitor = new Metrics();
            monitor.Sample(false);
            if (token.WaitHandle.WaitOne(1500)) token.ThrowIfCancellationRequested();
            MachineSample start = monitor.Sample(false);
            if (start.RamAvailable < MinAvailableBytes)
                throw new InvalidOperationException("The benchmark needs at least 192 MB of available memory.");

            var result = new BenchResult {
                TimeUtc = DateTime.UtcNow, Version = Version,
                LoadPercent = start.CpuPercent, AvailableBytes = start.RamAvailable
            };
            progress("Warming up the CPU test…");
            token.ThrowIfCancellationRequested();
            var input = new int[Items];
            var work = new int[Items];
            var random = new Random(217);
            for (int i = 0; i < Items; i++) input[i] = random.Next();
            result.CpuMillionPerSec = Measure("Sorting integers", progress, token, () => {
                Array.Copy(input, work, Items);
                Array.Sort(work);
            }, Items / 1000000.0, out result.CpuSpreadPercent);
            for (int i = 1; i < Items; i++)
                if (work[i-1] > work[i]) throw new InvalidOperationException("The sort failed verification.");

            progress("Warming up the memory test…");
            token.ThrowIfCancellationRequested();
            // Return both buffers immediately, including on cancellation. Retained
            // large arrays could distort a subsequent available-memory reading.
            IntPtr source = Marshal.AllocHGlobal(2 * BlockBytes);
            try
            {
                IntPtr target = IntPtr.Add(source, BlockBytes);
                var seed = new byte[65536];
                random.NextBytes(seed);
                for (int i = 0; i < BlockBytes; i += seed.Length)
                {
                    token.ThrowIfCancellationRequested();
                    Marshal.Copy(seed, 0, IntPtr.Add(source, i), seed.Length);
                }
                // Count one copied payload, not the sum of reads and writes.
                result.MemoryGiBPerSec = Measure("Copying memory", progress, token,
                    () => RtlMoveMemory(target, source, (UIntPtr)BlockBytes),
                    BlockBytes / 1073741824.0, out result.MemorySpreadPercent);
                if (Marshal.ReadByte(target, BlockBytes - 1) != seed[seed.Length - 1])
                    throw new InvalidOperationException("The memory copy failed verification.");
            }
            finally { Marshal.FreeHGlobal(source); }
            token.ThrowIfCancellationRequested();
            return result;
        }

        static double Measure(string name, Action<string> progress, CancellationToken token,
                              Action batch, double units, out double spread)
        {
            var samples = new double[Rounds];
            // The first pass absorbs JIT, page faults and initial clock ramp-up.
            for (int i = -1; i < Rounds; i++)
            {
                if (i >= 0) progress(name + "   ·   " + (i + 1) + " of " + Rounds);
                int count = 0, goal = i < 0 ? WarmupMs : RoundMs;
                var timer = Stopwatch.StartNew();
                do
                {
                    token.ThrowIfCancellationRequested();
                    batch();
                    count++;
                }
                while (timer.ElapsedMilliseconds < goal);
                timer.Stop();
                if (timer.ElapsedMilliseconds > goal + 1000)
                    throw new InvalidOperationException("The benchmark was interrupted. Try again under similar load.");
                if (i >= 0) samples[i] = count * units / timer.Elapsed.TotalSeconds;
            }
            return Summarize(samples, out spread);
        }

        internal static double Summarize(double[] samples, out double spread)
        {
            if (samples == null || samples.Length != Rounds) throw new ArgumentException("Expected seven samples.");
            foreach (double value in samples)
                if (!Finite(value) || value <= 0) throw new ArgumentException("Invalid sample.");
            Array.Sort(samples);
            double median = samples[Rounds / 2];
            // Relative range of the central five rates. One low and one high
            // outlier are ignored. This is a noise heuristic, not a confidence interval.
            spread = (samples[Rounds-2] - samples[1]) / median * 100;
            return median;
        }

        static bool Finite(double value)
        {
            return !Double.IsNaN(value) && !Double.IsInfinity(value);
        }

        // Positive indicates improvement for either a rate or a duration.
        public static double Change(double before, double after, bool higherBetter,
                                    double beforeSpread = 0, double afterSpread = 0)
        {
            if (!Finite(before) || before <= 0 || !Finite(after) || after < 0 ||
                !Finite(beforeSpread) || !Finite(afterSpread) || beforeSpread < 0 || afterSpread < 0)
                return Double.NaN;
            double delta = (after - before) / before * (higherBetter ? 100 : -100);
            return Finite(delta) ? delta : Double.NaN;
        }

        public static bool IsMeaningful(double change, double beforeSpread = 0, double afterSpread = 0)
        {
            return Finite(change) && Finite(beforeSpread) && Finite(afterSpread) &&
                beforeSpread >= 0 && afterSpread >= 0 &&
                Math.Abs(change) > Math.Max(3, beforeSpread + afterSpread);
        }
    }
}
