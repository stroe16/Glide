using System;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Threading;

namespace Glide
{
    internal static class ConnectionTests
    {
        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
        }

        static void Traffic()
        {
            var meter = new LinkMeter();
            const NetworkInterfaceType lan = NetworkInterfaceType.Ethernet;
            long tick = Stopwatch.Frequency;
            var first = meter.Sample("a", "Ethernet", lan, 100000000, 20, 10, tick);
            Check(first.Connected && first.Ethernet && first.LinkMbps == 100, "Ethernet and link speed");
            Check(double.IsNaN(first.DownMbps) && double.IsNaN(first.UpMbps), "Wait for two samples");
            var next = meter.Sample("a", "Ethernet", lan, 100000000, 1000020, 500010, tick * 3);
            Check(next.DownMbps == 4 && next.UpMbps == 2, "Decimal Mbit/s over two seconds");
            var reset = meter.Sample("a", "Ethernet", lan, 100000000, 15, 500010, tick * 4);
            Check(double.IsNaN(reset.DownMbps) && reset.UpMbps == 0, "Counter reset and idle upload");
            var wifi = meter.Sample("b", "Wi-Fi", NetworkInterfaceType.Wireless80211, -1, 150, 500100, tick * 5);
            Check(!wifi.Ethernet && double.IsNaN(wifi.DownMbps) && double.IsNaN(wifi.UpMbps) &&
                  double.IsNaN(wifi.LinkMbps), "No mixed interface or missing speeds");
            var stale = meter.Sample("b", "Wi-Fi", NetworkInterfaceType.Wireless80211, 0, 175, 500110, tick * 16);
            Check(double.IsNaN(stale.UpMbps) && double.IsNaN(stale.DownMbps), "Long gap starts a fresh interval");
        }

        // Simulated probes only. Never invoke ConnectionTest.Run in tests.
        static void Replies()
        {
            int i = 0, updates = 0;
            long?[] replies = { 9, null, 3, 5, null, 13, 1, null, 15, null };
            var result = ConnectionTest.Measure(s => updates++, CancellationToken.None, () => replies[i++], 0);
            Check(updates == 10 && result.Attempts == 10 && result.Replies == 6 &&
                  result.LossPercent == 40, "Probe counts");
            Check(result.LatencyMs == 7 && result.JitterMs == 8.4, "Median and successive variation");
            var blocked = ConnectionTest.Measure(null, CancellationToken.None,
                delegate { throw new PingException("Simulated block"); }, 0);
            Check(blocked.Replies == 0 && blocked.LossPercent == 100 && double.IsNaN(blocked.LatencyMs) &&
                  double.IsNaN(blocked.JitterMs), "Blocked ICMP must not show zero latency");
            i = 0;
            var one = ConnectionTest.Measure(null, CancellationToken.None, () => ++i == 9 ? (long?)0 : null, 0);
            Check(one.Replies == 1 && one.LatencyMs == 0 && double.IsNaN(one.JitterMs), "Single good reply");
            using (var cts = new CancellationTokenSource())
            {
                int requests = 0;
                bool canceled = false;
                try
                {
                    ConnectionTest.Measure(null, cts.Token, () => { ++requests; cts.Cancel(); return 1; }, 150);
                }
                catch (OperationCanceledException) { canceled = true; }
                Check(canceled && requests == 1, "No extra probes after cancellation");
            }
        }

        public static int Main()
        {
            try
            {
                Traffic();
                Replies();
                var meter = new LinkMeter();
                meter.Read();
                Thread.Sleep(150);
                var link = meter.Read();
                Check(!(link.DownMbps < 0 || link.UpMbps < 0), "No negative traffic");
                Console.WriteLine("Connection tests passed with simulated probes. Local link {0}.",
                    link.Connected ? link.LinkMbps + " Mbps" : "unavailable");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
