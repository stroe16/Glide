using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;

namespace Glide
{
    internal sealed class LinkSample
    {
        public string Name = "No active IPv4 route";
        public bool Connected, Ethernet;
        public double LinkMbps = double.NaN, DownMbps = double.NaN, UpMbps = double.NaN;
    }

    // Sample on one worker at a time. Route lookup reads the local Windows
    // routing table only. Opening Monitor or Internet sends no probes.
    internal sealed class LinkMeter
    {
        string previousId;
        long previousTime, previousDown, previousUp;

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        static extern uint GetBestInterface(uint destination, out uint index);

        public LinkSample Read()
        {
            try
            {
                uint index;
                if (GetBestInterface(0x01010101, out index) == 0) // Route to 1.1.1.1
                {
                    foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (adapter.OperationalStatus != OperationalStatus.Up ||
                            adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                            !adapter.Supports(NetworkInterfaceComponent.IPv4)) continue;
                        var ipv4 = adapter.GetIPProperties().GetIPv4Properties();
                        if (ipv4 == null || ipv4.Index != index) continue;

                        long down = -1, up = -1;
                        try
                        {
                            var counters = adapter.GetIPStatistics();
                            down = counters.BytesReceived;
                            up = counters.BytesSent;
                        }
                        catch (NetworkInformationException) { } // Link details can still be useful.
                        return Sample(adapter.Id, adapter.Name, adapter.NetworkInterfaceType, adapter.Speed,
                                      down, up, Stopwatch.GetTimestamp());
                    }
                }
            }
            catch (NetworkInformationException) { }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (NotSupportedException) { }
            previousId = null;
            return new LinkSample();
        }

        static double Rate(long previous, long now, double seconds)
        {
            if (previous < 0 || now < previous || seconds <= 0 || seconds > 10) return double.NaN;
            return (now - previous) * 8.0 / (1000000.0 * seconds);
        }

        internal LinkSample Sample(string id, string name, NetworkInterfaceType type, long speed,
                                   long down, long up, long time)
        {
            var sample = new LinkSample {
                Name = name, Connected = true,
                Ethernet = type == NetworkInterfaceType.Ethernet || type == NetworkInterfaceType.GigabitEthernet ||
                           type == NetworkInterfaceType.FastEthernetFx || type == NetworkInterfaceType.FastEthernetT,
                LinkMbps = speed > 0 && speed != long.MaxValue ? speed / 1000000.0 : double.NaN
            };
            if (previousId != null && id == previousId)
            {
                double seconds = (time - previousTime) / (double)Stopwatch.Frequency;
                sample.DownMbps = Rate(previousDown, down, seconds);
                sample.UpMbps = Rate(previousUp, up, seconds);
            }
            previousId = id;
            previousDown = down;
            previousUp = up;
            previousTime = time;
            return sample;
        }
    }

    public sealed class ConnectionResult
    {
        public DateTime TimeUtc;
        public int Attempts, Replies;
        public double LatencyMs = double.NaN, JitterMs = double.NaN, LossPercent = double.NaN;
    }

    internal static class ConnectionTest
    {
        const int Count = 10, TimeoutMs = 700, GapMs = 150;

        // Called only for an explicit connection test. The fixed numeric IP
        // avoids any DNS request. Neither data nor targets come from the user.
        public static ConnectionResult Run(Action<string> progress, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var address = IPAddress.Parse("1.1.1.1");
            using (var ping = new Ping())
                return Measure(progress, token, () => {
                    var reply = ping.Send(address, TimeoutMs);
                    return reply.Status == IPStatus.Success && address.Equals(reply.Address)
                        ? (long?)reply.RoundtripTime : null;
                }, GapMs);
        }

        internal static ConnectionResult Measure(Action<string> progress, CancellationToken token,
                                                 Func<long?> probe, int gapMs)
        {
            var result = new ConnectionResult { TimeUtc = DateTime.UtcNow };
            var replies = new List<long>(Count);
            double variation = 0;
            for (int i = 0; i < Count; ++i)
            {
                token.ThrowIfCancellationRequested();
                if (progress != null) progress("Testing 1.1.1.1   ·   " + (i + 1) + " of " + Count);
                token.ThrowIfCancellationRequested();
                long? ms = null;
                try { ms = probe(); }
                catch (PingException) { }
                catch (System.Security.SecurityException) { }
                catch (UnauthorizedAccessException) { }
                result.Attempts++;
                if (ms.HasValue && ms.Value >= 0)
                {
                    // Jitter uses successive successful replies, in arrival order.
                    if (replies.Count > 0) variation += Math.Abs(ms.Value - replies[replies.Count - 1]);
                    replies.Add(ms.Value);
                }
                if (i + 1 < Count && gapMs > 0 && token.WaitHandle.WaitOne(gapMs))
                    token.ThrowIfCancellationRequested();
            }
            token.ThrowIfCancellationRequested();
            result.Replies = replies.Count;
            result.LossPercent = 100.0 * (result.Attempts - result.Replies) / result.Attempts;
            if (replies.Count > 0)
            {
                replies.Sort();
                int n = replies.Count;
                result.LatencyMs = (replies[(n - 1) / 2] + (double)replies[n / 2]) / 2;
                if (n > 1) result.JitterMs = variation / (n - 1);
            }
            return result;
        }
    }
}
