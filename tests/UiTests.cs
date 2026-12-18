using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glide
{
    internal static class UiTests
    {
        static IEnumerable<T> Find<T>(DependencyObject node) where T:DependencyObject
        {
            if (node is T) yield return (T)node;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                foreach(var child in Find<T>(VisualTreeHelper.GetChild(node,i))) yield return child;
        }

        // Exercise the offscreen WPF controls only against an in-memory sample.
        static void MonitorControls(Plan plan, MachineSample sample)
        {
            var original=sample.Apps;
            try
            {
                var editor=new AppUsage { Name="MockEditor",CpuPercent=5,Bytes=3000000,ProcessCount=1 };
                editor.Windows.Add(new AppWindows.Target(IntPtr.Zero,0,0,0,editor.Name));
                sample.Apps=new List<AppUsage> {
                    editor, new AppUsage { Name="MockPlayer",CpuPercent=20,Bytes=1000000,ProcessCount=1 }
                };
                var root=new Dashboard(new Preferences(),true).Preview(2,plan,sample);
                Capture(root,1090,760,"",false);
                Action<string> click=name=>{
                    var target=Find<Button>(root).Single(b=>AutomationProperties.GetName(b)==name);
                    target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    root.UpdateLayout();
                };
                Action<string> expect=names=>{
                    string rows=String.Join(",",Find<TextBlock>(root).Select(t=>t.Text).Where(t=>t.StartsWith("Mock")));
                    if (rows!=names) throw new Exception("Expected "+names+", found "+rows);
                };
                expect("MockEditor,MockPlayer");
                click("Sort by CPU"); expect("MockPlayer,MockEditor");
                click("Sort by CPU"); expect("MockEditor,MockPlayer");
                click("Sort by Memory"); click("Sort by Memory"); expect("MockPlayer,MockEditor");
                var search=Find<TextBox>(root).Single(t=>AutomationProperties.GetName(t)=="Search apps");
                search.Text="play"; root.UpdateLayout(); expect("MockPlayer");
                search.Text=""; root.UpdateLayout();
                click("Show closable apps only"); expect("MockEditor");
                if (!Find<Button>(root).Any(b=>AutomationProperties.GetName(b)=="Close MockEditor"))
                    throw new Exception("Missing close option for eligible app");
                Console.WriteLine("Monitor controls passed with simulated apps.");
            }
            finally { sample.Apps=original; }
        }

        static void Capture(FrameworkElement element, int w, int h, string name, bool export)
        {
            element.Measure(new Size(w,h));
            element.Arrange(new Rect(0,0,w,h));
            element.UpdateLayout();
            var render = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            render.Render(element);
            if (!export) return;
            using (var stream = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".png")))
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(render));
                png.Save(stream);
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                var metrics = new Metrics();
                metrics.Sample(true);
                var state = new Preferences();
                var plan = Plan.Scan(true);
                Console.WriteLine("Power: " + (plan.Power.Error ?? SystemOptions.PowerName(plan.Power.Before)));
                Console.WriteLine("Submenu delay: " + plan.Delay.Before + " ms");
                Console.WriteLine("Effects ready: " + plan.Effects.Count(e=>e.Ready) + ", unavailable: " + plan.Effects.Count(e=>e.Error!=null));
                Console.WriteLine("Launchers offered: " + String.Join(", ",plan.Launchers.Select(s=>s.Label)));
                Console.WriteLine("Temp files: " + plan.Files.Count + ". " + plan.Files.Error);
                foreach (var s in plan.Settings.Where(Plan.IsExtra))
                    Console.WriteLine(s.Key+" = "+(s.Error??s.Before??"Windows default")+(s.Ready ? " -> "+s.Goal : ""));
                var window = new Dashboard(state,true);
                Thread.Sleep(260);
                var sample = metrics.Sample(true);
                MonitorControls(plan,sample);
                bool export = args.Contains("--export");
                for (int i=0; i<8; i++)
                {
                    var screen = window.Preview(i,plan,sample);
                    Capture(screen,1090,760,"page"+i,export);
                    Capture(screen,920,600,"small"+i,export);
                }
                state.Baseline=new BenchRecord { Result=new BenchResult { TimeUtc=DateTime.UtcNow.AddMinutes(-3),
                    CpuMillionPerSec=15.3,MemoryGiBPerSec=8.43, CpuSpreadPercent=1.5,MemorySpreadPercent=6.2,
                    Version=Benchmark.Version,LoadPercent=13.7,AvailableBytes=4500000000 } };
                state.Latest=new BenchRecord { Result=new BenchResult {TimeUtc=DateTime.UtcNow, CpuMillionPerSec=17.1,
                    MemoryGiBPerSec=8.1,CpuSpreadPercent=1.9,MemorySpreadPercent=4.5,Version=Benchmark.Version,
                    LoadPercent=9.7,AvailableBytes=4900000000 } };
                state.Baseline.Active.Add("Windows animations");
                state.Latest.Active.Add("Power mode");
                state.NetworkBase=new ConnectionResult { TimeUtc=DateTime.UtcNow.AddMinutes(-2),
                    Attempts=10,Replies=9,LossPercent=10,LatencyMs=32,JitterMs=4 };
                state.NetworkLast=new ConnectionResult {TimeUtc=DateTime.UtcNow,
                    Attempts=10,Replies=10,LossPercent=0,LatencyMs=22,JitterMs=2.3 };
                Capture(window.Preview(7,plan,sample),1090,760,"sample-benchmark",export);
                Capture(window.Preview(6,plan,sample),1090,760,"sample-connection",export);
                var history = new Session { Platinum=true };
                var selected = new System.Collections.Generic.HashSet<string>();
                foreach (var item in plan.Extended(state,selected,selected))
                    history.Changes.Add(new Change { Key=item.Key, Label=item.Label, Before=item.Before, After=item.Goal, Applied=true });
                state.History.Add(history);
                Capture(window.Preview(3,plan,sample),1090,760,"undo",export);
                Console.WriteLine("Rendered all screens and simulated history successfully.");
                return 0;
            }
            catch(Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
