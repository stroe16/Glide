using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Glide
{
    internal sealed partial class Dashboard
    {
        static FrameworkElement Dot(string label, string color)
        {
            return Row(Gap(new Ellipse { Width=7,Height=7,Fill=B(color) },0,2,7),Text(label,12,color,true));
        }
        static FrameworkElement Heading(string title, UIElement right = null, double top = 23)
        {
            return Gap(Split(Text(title,18,White,true),right ?? new Border()),0,top,0,13);
        }
        int SelectedCount
        {
            get { return plan.Selected(prefs,startup).Count + (clean && plan.Files.Count>0 ? 1 : 0); }
        }
        Button OptimizeButton()
        {
            var button = ActionButton("Optimize PC","bolt",Optimize,true);
            button.IsEnabled = !blocked && SelectedCount > 0;
            return button;
        }

        FrameworkElement Hero()
        {
            int n = SelectedCount;
            bool available = plan.Settings.Any(s=>s.Ready && s.Group!="startup" && !Plan.IsExtra(s));
            bool more = PlatinumCount>n;
            bool unknown = plan.Power.Error != null || plan.Delay.Error != null || plan.Effects.Any(s=>s.Error!=null);
            string headline = n > 0 ? Count(n,"change") + " ready" : more ? "Platinum is ready" :
                available ? "Choose your settings" : unknown ? "Scan complete" : "You're up to date";
            string caption = n > 0 ? "Apply your standard tune-up in one click." :
                more ? Count(PlatinumCount,"additional change") + " available for your PC." :
                available ? "Your recommended changes are switched off." :
                unknown ? "Some settings are unavailable. Review your plan for details." : "Your recommended Windows settings are already in place.";
            var buttons = n > 0 ? Row(OptimizeButton(),Gap(Link("Review Platinum",()=>Go(5),White),13))
                : more ? Row(ActionButton("Review Platinum","spark",()=>Go(5),true),Gap(Link("History",()=>Go(3),White),13))
                : Row(ActionButton("Review plan","tune",()=>Go(1),true),Gap(Link("History",()=>Go(3),White),13));
            var left = Stack(Row(Icon("ok",Mint,15),Gap(Text("SCAN COMPLETE",11.5,Mint,true),7)),
                Gap(Text(headline,30,White,true),0,7),
                Gap(Text(caption,14,"#BDCDD1"),0,4),
                Gap(buttons,0,21));
            left.HorizontalAlignment=HorizontalAlignment.Left;
            var grid = new Grid { Height=200,ClipToBounds=true };
            var art = new Layers { Width=525, ClipToBounds=true, HorizontalAlignment=HorizontalAlignment.Right, IsHitTestVisible=false };
            grid.Children.Add(art);
            grid.Children.Add(Gap(left,28,0,0));
            grid.SizeChanged += (sender,args) => {
                art.Margin = new Thickness(0,0,Math.Min(0,(args.NewSize.Width-790)*.39),0);
                art.Visibility = args.NewSize.Width < 584 ? Visibility.Collapsed : Visibility.Visible;
                grid.Clip = new RectangleGeometry(new Rect(args.NewSize),16,16);
            };
            var frame = Box(grid,"#112527",17,"#28504D");
            frame.Background = new LinearGradientBrush {
                StartPoint=new Point(0,.15), EndPoint=new Point(1,.75),
                GradientStops = new GradientStopCollection {
                    new GradientStop(((SolidColorBrush)B("#192E35")).Color,0),
                    new GradientStop(((SolidColorBrush)B("#13242C")).Color,.46),
                    new GradientStop(((SolidColorBrush)B("#0F302E")).Color,1)
                }
            };
            frame.ToolTip = "Checked " + plan.Time.ToString("t") + ". Original settings are saved before each change.";
            return frame;
        }

        void Overview(StackPanel host)
        {
            host.Children.Add(Hero());
            host.Children.Add(Heading("System resources",Row(Dot("Live",Mint),Gap(Link("Monitor",()=>Go(2),Sub),11)),16));
            host.Children.Add(Gauges());
            host.Children.Add(Heading("Platinum",Link("View all six",()=>Go(5)),14));
            host.Children.Add(PlatinumGrid());
            host.Children.Add(Heading("Standard tune-up",Link("Customize",()=>Go(1)),14));
            var rows = Stack();
            int effects = plan.Effects.Count(s=>s.Ready);
            bool error = plan.Effects.Any(s=>s.Error!=null);
            rows.Children.Add(SummaryRow("windows",Blue,"Visual effects",
                effects > 0 ? "Turn off " + Count(effects,"Windows animation") : error ? "Some effects could not be checked" : "Animations already reduced",
                effects>0 ? (prefs.Effects ? "Selected" : "Skipped") : error ? "Review" : "Optimized"));
            rows.Children.Add(Rule());
            rows.Children.Add(SummaryRow("clock",Mint,"Submenu delay",
                DelayText(),plan.Delay.Error!=null ? "Unavailable" : plan.Delay.Ready ? (prefs.Delay ? "Selected" : "Skipped") :
                plan.Delay.Before=="150" ? "Optimized" : "Custom"));
            rows.Children.Add(Rule());
            rows.Children.Add(SummaryRow("bolt",Lavender,"Power mode",
                plan.Power.Error ?? (plan.Power.Ready ? "Best performance when plugged in · May increase power use and heat" : "Best performance when plugged in"),
                plan.Power.Error!=null ? "Unavailable" : plan.Power.Ready ? (prefs.Power ? "Selected" : "Skipped") : "Optimized"));
            if (startup.Count>0 || clean)
            {
                rows.Children.Add(Rule());
                rows.Children.Add(SummaryRow("tune",Mint,"Optional changes", String.Join("  ·  ", new[] {
                    startup.Count>0 ? Count(startup.Count,"startup app") : null, clean ? "Move old .tmp files to the Recycle Bin" : null
                }.Where(t=>t!=null)),"Selected"));
            }
            host.Children.Add(Box(rows,Card,14,Line,19,3));
            host.Children.Add(Gap(Row(Icon("shield",Soft,15),Gap(Text("Glide saves your original settings locally. Undo changes in History.",12,Soft),7)),1,14));
        }

        FrameworkElement SummaryRow(string symbol, string color, string title, string description, string status)
        {
            bool yes = status == "Selected" || status == "Optimized";
            var badge = Row(yes ? Gap(Icon("ok",Mint,15),0,0,5) : null, Text(status,12,yes ? Mint : Sub,true));
            var main = Split(Tile(symbol,color),Stack(Text(title,14,White,true),Gap(Body(description,Sub,12.5),0,2)),true,13);
            return Gap(Split(main,badge),0,9,0,9);
        }

        string DelayText()
        {
            return plan.Delay.Error ?? (plan.Delay.Ready ? "Open submenus after 150 ms instead of 400 ms" :
                "Keep your current delay of " + plan.Delay.Before + " ms");
        }

        Grid Gauges()
        {
            var grid = new Grid();
            string[] labels = {"CPU usage","Memory","Storage"};
            string[] icons = {"cpu","memory","disk"};
            string[] colors = {Mint,Blue,Lavender};
            for (int i=0;i<3;i++)
            {
                int k=i;
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                var label = Text(labels[k],13,Sub,true);
                var value = Text("—",26,White,true);
                var foot = Text("Reading…",12,Soft);
                var dial = new Dial(B(colors[k]));
                var face = new Grid();
                face.Children.Add(dial);
                face.Children.Add(Icon(icons[k],colors[k],21));
                var card = Box(Split(Stack(label,Gap(value,0,3),Gap(foot,0,4)),face,false,7),Card,14,Line,17,15);
                card.Margin = new Thickness(k*4.5,0,(2-k)*4.5,0);
                Grid.SetColumn(card,k);
                grid.Children.Add(card);
                meters.Add(s=>{
                    double n = Double.NaN;
                    if (k==0)
                    {
                        n=s.CpuPercent;
                        foot.Text = Count(Environment.ProcessorCount,"thread");
                        card.ToolTip=s.CpuName;
                    }
                    if (k==1 && s.RamTotal>0)
                    {
                        n=100.0*(s.RamTotal-s.RamAvailable)/s.RamTotal;
                        foot.Text=Size(s.RamAvailable) + " available";
                        card.ToolTip=Size(s.RamTotal) + " total memory";
                    }
                    if (k==2)
                    {
                        var d=s.Drives.FirstOrDefault(volume=>volume.IsSystem);
                        if (d!=null)
                        {
                            label.Text="Storage (" + d.Name + ")";
                            n=100.0*(d.Total-d.Free)/d.Total;
                            foot.Text=Size(d.Free)+" free";
                            card.ToolTip=Size(d.Total)+" on the Windows drive";
                        }
                    }
                    value.Text=Double.IsNaN(n) ? "—" : Math.Round(n)+"%";
                    dial.Set(n);
                });
            }
            return grid;
        }

        FrameworkElement Option(string symbol, string color, string label, string description, bool on, Action<bool> change)
        {
            var descriptionBlock = Stack(Text(label,14,White,true), Gap(Body(description),0,4));
            var content = symbol == null ? (UIElement)descriptionBlock : Split(Tile(symbol,color),descriptionBlock,true,14);
            var button = Switch(label,on,change);
            button.IsEnabled = !blocked;
            return Gap(Split(content,button,false,18),0,15,0,15);
        }

        void Tune(StackPanel host)
        {
            host.Children.Add(Split(Stack(Text(Count(SelectedCount,"change") + " selected",17,White,true),
                Gap(Body("Glide saves original settings before applying your plan."),0,3)), OptimizeButton()));
            host.Children.Add(Heading("Recommended"));
            var effects = plan.Effects.Where(s=>s.Ready).Select(s=>s.Label).ToArray();
            string description = effects.Length==0 ? "All available animations are already off."
                : effects.Length==5 ? "Reduce motion in windows, menus, drop-downs, lists and tooltips."
                : "Turn off these effects — " + String.Join(", ",effects.Select(e=>e.ToLowerInvariant())) + ".";
            if (plan.Effects.Any(s=>s.Error!=null)) description += " Some effects are unavailable.";
            string power = plan.Power.Error ?? (plan.Power.Ready ? "Switch from " + SystemOptions.PowerName(plan.Power.Before)
                + " to Best performance when plugged in. This may raise power use and temperature." : "Already set to Best performance when plugged in.");
            var primary = Stack(
                Option("windows",Blue,"Visual effects",description,prefs.Effects,v=>Update(()=>prefs.Effects=v)),
                Rule(),Option("clock",Mint,"Submenu delay",plan.Delay.Error ?? DelayText()+". Custom delays stay unchanged.",prefs.Delay,v=>Update(()=>prefs.Delay=v)),
                Rule(),Option("bolt",Lavender,"Power mode",power,prefs.Power,v=>Update(()=>prefs.Power=v)));
            host.Children.Add(Box(primary,Card,14,Line,19,2));
            host.Children.Add(Heading("Optional for this run"));
            var secondary = Stack();
            foreach (var s in plan.Launchers)
            {
                var app = s;
                string detail = "Stop opening at sign-in. You can still launch the app yourself.";
                if (app.Key=="startup.Medal") detail="Stop opening at sign-in. Clip capture will wait until you open Medal.";
                secondary.Children.Add(Option("launch",Mint,app.Label,detail,startup.Contains(app.Key),v=>{
                    if (v) startup.Add(app.Key); else startup.Remove(app.Key);
                    RenderPage(true);
                }));
                secondary.Children.Add(Rule());
            }
            if (!plan.Launchers.Any())
            {
                secondary.Children.Add(Gap(Split(Tile("launch",Mint),
                    Stack(Text("Startup apps",14,White,true),Gap(Body("No supported launchers are active in your sign-in list."),0,3)),true),0,16,0,16));
                secondary.Children.Add(Rule());
            }
            string files = plan.Files.Error ?? (plan.Files.Count==0 ? "No eligible files found." :
                "Move " + Count(plan.Files.Count,"file") + " (" + Size(plan.Files.Bytes) + ") to the Recycle Bin. Restore files there.");
            var temp = Option("trash",Amber,"Old temporary files",files + " Only .tmp files inactive for 14 days in your Temp folder qualify." +
                (plan.Files.Limited ? " Partial scan." : ""),clean, v=>{ clean=v; platinumClean=v; RenderPage(true); });
            if (plan.Files.Count==0) temp.IsEnabled=false;
            secondary.Children.Add(temp);
            host.Children.Add(Box(secondary,Card,14,Line,19,2));
            host.Children.Add(Gap(Body("Only supported game launchers and capture apps appear here. Glide leaves other startup entries alone.",Soft,12),2,12));
        }

        void MonitorPage(StackPanel host)
        {
            host.Children.Add(Gap(Split(Stack(Text(sample == null ? "This PC" : sample.ComputerName,16,White,true),
                Gap(Text(sample==null ? "Reading processor…" : sample.CpuName,13,Sub),0,4)),
                Dot("Live · 2 sec",Mint)),0,0,0,20));
            host.Children.Add(Gauges());
            RunningApps(host);
            var drives = Stack();
            var uptime = Text("Reading…",13,Sub);
            host.Children.Add(Heading("Local drives",uptime));
            host.Children.Add(Box(drives,Card,14,Line,19,10));
            meters.Add(s=>{
                uptime.Text="Uptime  " + (s.Uptime.Days>0 ? s.Uptime.Days+"d " : "") + s.Uptime.Hours+"h "+s.Uptime.Minutes+"m";
                drives.Children.Clear();
                if (s.Drives.Count==0) drives.Children.Add(Body("Drive information unavailable."));
                foreach (var d in s.Drives)
                {
                    bool low = d.Free/(double)d.Total < .1;
                    var row = Split(Text(d.Name + (d.IsSystem ? "   Windows" : ""),13,White,true),
                        Text(Size(d.Free)+" free of "+Size(d.Total),13,low?Amber:Sub));
                    drives.Children.Add(Gap(Stack(row,Gap(Bar(1.0-d.Free/(double)d.Total,low?Amber:Blue),0,9)),0,9,0,9));
                }
            });
        }

        static Border Bar(double fraction, string color)
        {
            Grid layout = new Grid { Height=5 };
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(fraction,GridUnitType.Star) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1-fraction,GridUnitType.Star) });
            layout.Children.Add(Box(null,color,3,Clear));
            return Box(layout,"#303A46",3,Clear);
        }

        void History(StackPanel host)
        {
            if (prefs.Baseline!=null || prefs.NetworkBase!=null)
            {
                var testLinks=Row(prefs.Baseline==null ? null : Link("PC benchmark",()=>Go(7)),
                    prefs.NetworkBase==null ? null : Link("Connection test",()=>Go(6)));
                host.Children.Add(Gap(Split(Body("Retest to compare with your baseline."),testLinks),0,0,0,13));
            }
            if (prefs.History.Count == 0)
            {
                var intro = Stack(Gap(Icon("history",Mint,36),0,0,0,19),Text("No changes yet",20,White,true),
                    Gap(Body("After your first tune-up, you can review and undo settings here."),0,8),
                    Gap(ActionButton("Review plan","tune",()=>Go(1)),0,22));
                foreach (FrameworkElement child in intro.Children) child.HorizontalAlignment = HorizontalAlignment.Center;
                host.Children.Add(Box(intro,Card,16,Line,24,76));
                return;
            }
            host.Children.Add(Gap(Body(prefs.Auto ? "Undo also turns off Auto care to keep your restored settings in place." :
                "Undo restores saved settings. Glide skips values that have since changed."),0,0,0,16));
            foreach (var item in prefs.History)
            {
                var session = item;
                bool canRestore = Engine.CanUndo(prefs,session);
                var body = Stack();
                UIElement right;
                if (canRestore)
                {
                    var undo=ActionButton(prefs.Auto ? "Undo & stop Auto care" : "Undo settings","undo",()=>Restore(session));
                    undo.IsEnabled=!blocked;
                    right=undo;
                }
                else right=Text(session.Pending>0 ? "Undo newer changes first" : session.Changes.Any(c=>c.Restored) ? "Restored" : "Recorded",13,Sub);
                body.Children.Add(Gap(Split(Stack(Text(session.Automatic ? "Auto care" : session.Internet ? "Internet" : session.Platinum ? "Platinum" : "PC tune-up",16,White,true),
                    Gap(Text(session.TimeUtc.ToLocalTime().ToString("f"),12,Soft),0,4)),right),0,0,0,15));
                body.Children.Add(Rule());
                foreach (var change in session.Changes)
                {
                    var line = Body(change.Describe(),change.Restored ? Soft : Sub);
                    var state = Text(change.Restored?"Restored":change.Applied?"Applied":"Skipped",12,change.Restored?Sub:change.Applied?Mint:Amber,true);
                    body.Children.Add(Gap(Split(line,state),0,10));
                    if (!String.IsNullOrEmpty(change.Error)) body.Children.Add(Gap(Body(change.Error,Amber,12),0,3));
                }
                if (session.Cleanup)
                {
                    body.Children.Add(Gap(Body(Count(session.Recycled,"file") + " (" + Size(session.Bytes) + ") moved to the Recycle Bin. Restore files there."),0,10));
                    if (session.CleanupNote != null) body.Children.Add(Body(session.CleanupNote,Amber));
                }
                if (session.Changes.Count==0 && !session.Cleanup) body.Children.Add(Gap(Body("No settings changed."),0,10));
                host.Children.Add(Gap(Box(body,Card,14,Line,20,19),0,0,0,15));
            }
        }

        void Care(StackPanel host)
        {
            var intro = Stack(Text("Weekly tune-up",21,White,true),
                Gap(Body("At sign-in, Glide checks whether seven days have passed since its last automatic check. When due, it applies the recommended settings you selected in Tune-up, saves a backup and exits.",Sub,14),0,8),
                Gap(Link("Review plan",()=>Go(1)),0,9));
            ((FrameworkElement)intro.Children[2]).HorizontalAlignment = HorizontalAlignment.Left;
            host.Children.Add(Box(intro,"#14282C",14,"#254446",22,20));
            host.Children.Add(Heading("Automation"));
            var care = Option("cycle",Mint,"Auto care","Add Glide to Windows startup for this account. Keep this copy of Glide in its current folder. Turn this off before moving it.",prefs.Auto,v=>{
                try { Weekly.Configure(prefs,v); notice=v?"Auto care will check at your next sign-in.":"Auto care turned off."; warning=false; }
                catch(Exception ex) { Fail(ex,false); }
                RenderPage();
            });
            var trash = Option("trash",Amber,"Include old temporary files","Move eligible .tmp files inactive for 14 days to the Recycle Bin. Restore them from there.",prefs.AutoClean,v=>Update(()=>prefs.AutoClean=v));
            trash.IsEnabled = prefs.Auto;
            trash.Opacity = prefs.Auto ? 1 : .58;
            host.Children.Add(Box(Stack(care,Rule(),trash),Card,14,Line,19,2));
            string last = prefs.LastCheck == DateTime.MinValue ? "Never" : prefs.LastCheck.ToLocalTime().ToString("g");
            host.Children.Add(Gap(Split(Text("Last automatic check",13,Sub),Text(last,13,Sub)),3,17,3));
            host.Children.Add(Gap(Body("Auto care skips Platinum settings and launchers. It does not keep a service running.",Soft,12),3,18));
        }
    }
}
