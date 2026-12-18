using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Glide
{
    // No executable paths or startup commands are copied to a benchmark.
    public sealed class BenchRecord
    {
        public BenchResult Result;
        public List<string> Active = new List<string>();

        internal static BenchRecord Capture(Preferences prefs, BenchResult result)
        {
            return new BenchRecord { Result=result, Active=prefs.History
                .SelectMany(s=>s.Changes).Where(c=>c.Applied && !c.Restored)
                .Select(c=>c.Label).Distinct().OrderBy(name=>name).ToList() };
        }

        internal int Difference(BenchRecord newer)
        {
            return Active.Except(newer.Active).Count()+newer.Active.Except(Active).Count();
        }

        internal string ChangesSince(BenchRecord older)
        {
            var applied=Active.Except(older.Active).ToArray();
            var restored=older.Active.Except(Active).ToArray();
            var lines=new List<string>();
            if (applied.Length>0) lines.Add("Applied since baseline   ·   "+String.Join(", ",applied));
            if (restored.Length>0) lines.Add("Restored since baseline   ·   "+String.Join(", ",restored));
            return String.Join(Environment.NewLine,lines);
        }
    }

    internal sealed partial class Dashboard
    {
        CancellationTokenSource testStop;
        TextBlock testText;
        bool TestRunning { get {return testStop!=null;} }

        FrameworkElement WorkPanel()
        {
            testText=Text(work,18,White,true);
            var spinner=new ProgressBar { Height=4, IsIndeterminate=true, Foreground=B(Mint),
                Background=B(Line),BorderThickness=new Thickness(0) };
            var box=Stack(testText,Gap(spinner,0,18));
            if (TestRunning)
            {
                var cancel=ActionButton("Cancel test","close",()=>{ if (testStop!=null) testStop.Cancel(); });
                cancel.HorizontalAlignment=HorizontalAlignment.Left;
                box.Children.Add(Gap(cancel,0,23));
            }
            return Gap(box,0,110);
        }

        async void RunTest(bool network)
        {
            if (busy) return;
            testStop=new CancellationTokenSource();
            var token=testStop.Token;
            Start(network?"Testing the connection…":"Preparing the benchmark…");
            Action<string> progress=text=>Dispatcher.BeginInvoke(new Action(()=>{
                if (TestRunning && !token.IsCancellationRequested) testText.Text=text;
            }));
            try
            {
                if (network)
                {
                    var value=await Task.Run(()=>ConnectionTest.Run(progress,token));
                    token.ThrowIfCancellationRequested();
                    if (value.Replies==0)
                    {
                        warning=true;
                        notice="No replies to the 10 pings. The network may block ICMP. Saved results are unchanged.";
                        return;
                    }
                    if (prefs.NetworkBase==null) prefs.NetworkBase=value;
                    else prefs.NetworkLast=value;
                }
                else
                {
                    var result=await Task.Run(()=>Benchmark.Run(progress,token));
                    token.ThrowIfCancellationRequested();
                    var record=BenchRecord.Capture(prefs,result);
                    if (prefs.Baseline==null || prefs.Baseline.Result.Version!=Benchmark.Version)
                    {
                        prefs.Baseline=record;
                        prefs.Latest=null;
                    }
                    else prefs.Latest=record;
                }
                if (!blocked) Store.Save(prefs);
                else { warning=true; notice="Result is available only in this window. Reopen Glide to save new results."; }
            }
            catch(OperationCanceledException) { notice="Test canceled. Saved results are unchanged."; }
            catch(Exception ex) { Fail(ex,false); }
            finally
            {
                testStop.Dispose();
                testStop=null;
                busy=false;
                RenderPage();
                Sample();
            }
        }

        static string Stamp(DateTime date) { return date.ToLocalTime().ToString("MMM d · HH:mm:ss"); }
        static string Num(double n,string suffix)
        {
            return Double.IsNaN(n)||Double.IsInfinity(n) ? "—" : n.ToString("0.##")+suffix;
        }
        static string Signed(double change,string units)
        {
            if (Double.IsNaN(change)||Double.IsInfinity(change)) return "—";
            return change.ToString("+0.#;-0.#;0")+units;
        }
        static FrameworkElement CompareHeader(string first,string latest)
        {
            return Gap(TableRow(Text("Measurement",12,Soft,true),SmallValue(first),SmallValue(latest),SmallValue("Change"),144),0,11,0,11);
        }

        static FrameworkElement CompareLine(string metric,string first,string latest,string diff,string color=Sub)
        {
            return Gap(TableRow(Text(metric,13.5,White,true),SmallValue(first),SmallValue(latest),SmallValue(diff,color),144),0,10,0,10);
        }

        static FrameworkElement PerformanceLine(string title,string unit,double before,double after,double initialSpread,double finalSpread)
        {
            double change=Benchmark.Change(before,after,true,initialSpread,finalSpread);
            bool measured=Benchmark.IsMeaningful(change,initialSpread,finalSpread);
            var row=CompareLine(title,Num(before,unit),Num(after,unit),Signed(change,"%"),measured?(change>0?Mint:Amber):Sub);
            if (Double.IsNaN(before)) return row;
            var tip="Baseline spread "+Num(initialSpread,"%");
            if (!Double.IsNaN(after)) tip+="   ·   Latest spread "+Num(finalSpread,"%")+"   ·   "+
                (measured?(change>0?"Faster":"Slower"):"Within expected variation");
            return Stack(row,Gap(Body(tip,Soft,12),0,-5,0,10));
        }

        void Promote(bool network)
        {
            if (blocked || busy) return;
            if (MessageBox.Show(this,"Use your latest result as the new baseline? This replaces the previous comparison.",
                "Set new baseline",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            Update(()=>{
                if (network) { prefs.NetworkBase=prefs.NetworkLast; prefs.NetworkLast=null; }
                else { prefs.Baseline=prefs.Latest; prefs.Latest=null; }
            });
        }

        void BenchmarkPage(StackPanel host)
        {
            BenchResult first=prefs.Baseline==null ? null : prefs.Baseline.Result;
            BenchResult latest=prefs.Latest==null ? null : prefs.Latest.Result;
            if (first==null || first.Version!=Benchmark.Version) { first=null; latest=null; }
            string title=first==null?"Measure a baseline":latest==null?"Baseline saved":"Compare results";
            string caption=first==null ? "Run this test before tuning. Apply your settings, then return here and run the same test again." :
                latest==null?"Apply your settings, then retest with the same apps open. The original baseline stays saved." :
                "Each retest replaces the latest result. Your baseline stays the same until you change it.";
            var start=ActionButton(first==null?"Run baseline":"Retest PC","speed",()=>RunTest(false),true);
            host.Children.Add(Box(Split(Stack(Text(title,21,White,true),Gap(Body(caption),0,6)),start,false,24),
                "#142A2D",15,"#29514C",22,19));

            var footer = latest==null ? (UIElement)Text("About 7 seconds",12.5,Sub) : Link("Use latest as baseline",()=>Promote(false),Sub);
            host.Children.Add(Heading("Performance",footer,20));
            double none=Double.NaN;
            var results=Stack(CompareHeader("Baseline","Latest"),Rule());
            if (first!=null)
                results.Children.Add(CompareLine("Test time",Stamp(first.TimeUtc),latest==null?"—":Stamp(latest.TimeUtc),""));
            results.Children.Add(PerformanceLine("CPU · integer sort"," M/s",first==null?none:first.CpuMillionPerSec,
                latest==null?none:latest.CpuMillionPerSec, first==null?0:first.CpuSpreadPercent,latest==null?0:latest.CpuSpreadPercent));
            results.Children.Add(Rule());
            results.Children.Add(PerformanceLine("Memory copy"," GiB/s",first==null?none:first.MemoryGiBPerSec,
                latest==null?none:latest.MemoryGiBPerSec,first==null?0:first.MemorySpreadPercent,latest==null?0:latest.MemorySpreadPercent));
            results.Children.Add(Rule());
            results.Children.Add(CompareLine("CPU load at start",first==null?"—":Num(first.LoadPercent,"%"),latest==null?"—":Num(latest.LoadPercent,"%"),
                latest==null?"—":Signed(latest.LoadPercent-first.LoadPercent," pts")));
            results.Children.Add(CompareLine("RAM available at start",first==null?"—":Size(first.AvailableBytes),
                latest==null?"—":Size(latest.AvailableBytes),latest==null?"—":Signed((latest.AvailableBytes-first.AvailableBytes)/1073741824.0," GiB")));
            host.Children.Add(Box(results,Card,14,Line,19,4));
            if (latest!=null)
            {
                int n=prefs.Baseline.Difference(prefs.Latest);
                var reason=n==0 ? "Glide history shows no settings changed between these runs." :
                    "Glide history shows "+Count(n,"setting")+" changed between these runs.";
                host.Children.Add(Gap(Body(reason,Blue),0,13));
                if (n>0) host.Children.Add(Gap(Body(prefs.Latest.ChangesSince(prefs.Baseline),Sub,12.5),0,5));
                if (Math.Abs(first.LoadPercent-latest.LoadPercent)>10)
                    host.Children.Add(Gap(Body("Background CPU load differed substantially. Retest under similar conditions.",Amber),0,6));
            }
            host.Children.Add(Heading("How to read the results",Link("Test Internet",()=>Go(6)),15));
            host.Children.Add(Body("Higher rates mean more work per second. Glide shows the median of seven rounds and flags changes within normal variation. Background tasks and temperature can affect the result."));
            host.Children.Add(Gap(Body("This local test measures single-thread sorting and memory copying. It cannot measure game FPS, input lag or the effect of an individual setting.",Soft,12.5),0,7));
            host.Children.Add(Gap(Row(ActionButton("Tune-up","tune",()=>Go(1)), Gap(Link("Review Platinum",()=>Go(5)),9)),0,15));
        }
    }
}
