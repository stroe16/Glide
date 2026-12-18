using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

namespace Glide
{
    internal sealed partial class Dashboard
    {
        readonly LinkMeter linkMeter=new LinkMeter();
        LinkSample link=new LinkSample();
        List<Setting> internetSettings;
        readonly HashSet<string> excludedNet=new HashSet<string>();

        static List<Setting> ReadInternet(Plan current)
        {
            var downloads=BandwidthOptions.Create();
            downloads.Inspect();
            return new[]{downloads}.Concat(current.Settings.Where(s=>s.Group=="network")).ToList();
        }

        List<Setting> InternetChoices()
        {
            return internetSettings.Where(s=>s.Ready && !excludedNet.Contains(s.Key)).ToList();
        }

        async void ApplyInternet()
        {
            if (busy || blocked || internetSettings==null) return;
            var choices=InternetChoices();
            if (choices.Count==0) return;
            Start("Applying internet settings… Watch for a Windows approval prompt.");
            try
            {
                var run=await Task.Run(()=>engine.Apply(choices,false,false,false,true));
                page=3; warning=run.Errors>0;
                notice=Count(run.Pending,"connection setting")+" changed."+
                    (warning?" Review skipped settings below.":" Retest from Internet to compare results.");
                internetSettings=null;
                plan=await Task.Run(()=>Plan.Scan(true));
            }
            catch(Exception ex) { Fail(ex,true); }
            finally { busy=false; RenderPage(); }
        }

        static FrameworkElement Rate(string label,TextBlock data,string symbol,string color)
        {
            return Box(Split(Icon(symbol,color,22),Stack(Text(label,12,Sub,true),Gap(data,0,3)),true,13),
                Card,12,Line,16,13);
        }

        FrameworkElement Traffic()
        {
            var speed=Text("—",18,White,true);
            var received=Text("—",18,White,true);
            var sent=Text("—",18,White,true);
            var title=Text("Reading adapter…",15,White,true);
            var status=Text("Live traffic",12,Mint,true);
            var readings=new System.Windows.Controls.Primitives.UniformGrid { Rows=1, Columns=3 };
            readings.Children.Add(Gap(Rate("Link speed",speed,"network",Lavender),0,0,8));
            readings.Children.Add(Gap(Rate("Receiving",received,"down",Mint),4,0,4));
            readings.Children.Add(Gap(Rate("Sending",sent,"up",Blue),8));
            var note=Body("",Sub,12.5);
            Action update=()=>{
                title.Text=link.Name;
                status.Text=link.Connected?"Live traffic · 2 sec":"No IPv4 route";
                speed.Text=Num(link.LinkMbps," Mbps");
                received.Text=Num(link.DownMbps," Mbps");
                sent.Text=Num(link.UpMbps," Mbps");
                bool limited=link.Ethernet && link.LinkMbps<=100;
                note.Foreground=B(limited ? Amber : Sub);
                note.Text=!link.Connected?"Waiting for an active adapter. The test uses an IPv4 connection." :
                    limited ? "Ethernet negotiated "+Num(link.LinkMbps," Mbps")+". If your plan is faster, check the cable and router port. The other readings show current traffic." :
                    "Link speed is the adapter’s local connection rate. Receiving and sending show current traffic, not your ISP speed.";
            };
            meters.Add(s=>update()); update();
            return Stack(Gap(Split(title,status),0,0,0,10),readings,Gap(note,0,9));
        }

        void InternetPage(StackPanel host)
        {
            host.Children.Add(Traffic());
            var first=prefs.NetworkBase;
            var latest=prefs.NetworkLast;
            var run=ActionButton(first==null?"Test connection":"Retest connection","pulse",()=>RunTest(true),true);
            host.Children.Add(Heading("Connection quality",run,18));
            var table=Stack(CompareHeader("Baseline","Latest"),Rule());
            if (first!=null) table.Children.Add(CompareLine("Test time",Stamp(first.TimeUtc),latest==null?"—":Stamp(latest.TimeUtc),""));
            var metrics=new[]{"Median latency","Jitter","Missed replies"};
            Func<ConnectionResult,double>[] values={x=>x.LatencyMs,x=>x.JitterMs,x=>x.LossPercent};
            for (int i=0;i<values.Length;i++)
            {
                double old=first==null?Double.NaN:values[i](first), now=latest==null?Double.NaN:values[i](latest);
                string unit=i==2?"%":" ms";
                string diff=Signed(now-old,i==2?" pts":" ms");
                table.Children.Add(CompareLine(metrics[i],Num(old,unit),Num(now,unit),diff,now<old?Mint:now>old?Amber:Sub));
            }
            host.Children.Add(Box(table,Card,13,Line,18,3));
            string detail="Runs 10 pings to Cloudflare (1.1.1.1) only on request. Lower is better. Routers can limit replies.";
            if (latest!=null) detail+=" Latest test received "+latest.Replies+" of "+latest.Attempts+" replies.";
            host.Children.Add(Gap(Split(Body(detail,Soft,12.5),latest==null?(UIElement)new Border():Link("Use latest as baseline",()=>Promote(true),Sub)),1,8));
            if (internetSettings==null)
            {
                host.Children.Add(Gap(Body("Scan again to check connection settings.",Amber),0,15));
                return;
            }
            var apply=ActionButton("Optimize internet","bolt",ApplyInternet,true);
            apply.IsEnabled=!blocked && InternetChoices().Count>0;
            host.Children.Add(Heading("Connection settings",apply,17));
            var list=Stack();
            foreach(var setting in internetSettings)
            {
                var s=setting;
                if (list.Children.Count>0) list.Children.Add(Rule());
                string why=s.Group=="internet"?BandwidthOptions.Detail(s):NetworkOptions.Detail(s);
                string icon=s.Group=="internet"?"down":"network";
                if (s.Ready)
                    list.Children.Add(Option(icon,Blue,s.Label,why,!excludedNet.Contains(s.Key),on=>{
                        if (on) excludedNet.Remove(s.Key); else excludedNet.Add(s.Key);
                        RenderPage(true);
                    }));
                else list.Children.Add(SummaryRow(icon,Blue,s.Label,why,s.Error==null?"Optimized":"Skipped"));
            }
            host.Children.Add(Box(list,Card,13,Line,16,1));
            host.Children.Add(Gap(Body("These settings affect all users. Windows may ask for administrator approval. Undo them in History.",Soft,12),2,9));
        }
    }
}
