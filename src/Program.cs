using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

[assembly: AssemblyTitle("Glide")]
[assembly: AssemblyCompany("Glide")]
[assembly: AssemblyDescription("Glide • Windows PC optimizer")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace Glide
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool auto = args.Length == 1 && args[0] == "--weekly";
            if (args.Length != 0 && !auto) return;
            try
            {
                bool owner;
                using (var single = new Mutex(true, @"Local\GlidePC-41b1bb27-ed49-473a-9945-044e2a2a0949", out owner))
                {
                    if (!owner)
                    {
                        if (!auto) MessageBox.Show("Glide is already open. Select it on your taskbar.", "Glide");
                        return;
                    }
                    try
                    {
                        var prefs = Store.Load();
                        if (auto) { Weekly.Check(prefs); return; }
                        var app = new Application();
                        app.Run(new Dashboard(prefs));
                    }
                    finally { single.ReleaseMutex(); }
                }
            }
            catch (Exception ex)
            {
                if (!auto) MessageBox.Show("Glide stopped to protect your settings.\n\n" + SystemOptions.Explain(ex)
                    + "\n\nYour saved backups are in %LocalAppData%\\GlidePC.", "Glide", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    internal sealed partial class Dashboard : Window
    {
        readonly Metrics metrics = new Metrics();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        readonly Grid root = new Grid();
        readonly Border rail = Box(null, Sidebar,0,Clear);
        readonly Preferences prefs;
        readonly HashSet<string> startup = new HashSet<string>();
        readonly Engine engine;
        readonly List<Action<MachineSample>> meters = new List<Action<MachineSample>>();
        readonly string[] tabs = { "Overview", "Tune-up", "Monitor", "History", "Auto care", "Platinum", "Internet", "Benchmark" };
        readonly string[] symbols = { "grid", "tune", "pulse", "history", "cycle", "spark", "network", "speed" };
        Plan plan;
        MachineSample sample;
        int page;
        bool busy, measuring, clean, blocked;
        string notice;
        bool warning;
        TextBlock device, os;
        Button zoom;

        internal Dashboard(Preferences state, bool preview = false)
        {
            prefs = state;
            engine = new Engine(prefs, Store.Save);
            Title = "Glide";
            Width = Math.Min(1090, SystemParameters.WorkArea.Width);
            Height = Math.Min(760, SystemParameters.WorkArea.Height);
            MinWidth = Math.Min(920, Width);
            MinHeight = Math.Min(600, Height);
            Background = B(Base);
            root.Background = Background;
            FontFamily = new FontFamily("Segoe UI");
            Foreground = B(White);
            FontSize = 14;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            WindowChrome.SetWindowChrome(this,new WindowChrome { CaptionHeight=34, CornerRadius=new CornerRadius(0),
                ResizeBorderThickness=new Thickness(6), GlassFrameThickness=new Thickness(0), UseAeroCaptionButtons=false });
            Content = root;
            var shell = Split(rail,scroll,true,0);
            scroll.Margin = new Thickness(0,33,0,0);
            scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = ScrollStyle();
            rail.Width = 196;
            rail.BorderThickness = new Thickness(0,0,1,0);
            rail.BorderBrush = B("#212935");
            root.Children.Add(shell);
            var min = Caption("minimize",()=>WindowState=WindowState.Minimized);
            zoom = Caption("maximize", ToggleSize);
            var close = Caption("close", Close);
            var bar = Row(min, zoom, close);
            bar.VerticalAlignment = VerticalAlignment.Top;
            bar.HorizontalAlignment = HorizontalAlignment.Right;
            WindowChrome.SetIsHitTestVisibleInChrome(bar,true);
            root.Children.Add(bar);
            StateChanged += (sender,args) => {
                bool max = WindowState == WindowState.Maximized;
                root.Margin = new Thickness(max ? SystemParameters.WindowResizeBorderThickness.Left + 4 : 0);
                zoom.Content = Icon(max ? "restore" : "maximize", Sub,17);
            };
            Closing += (sender,args) => {
                if (busy) { args.Cancel = true; if (testStop!=null) testStop.Cancel(); }
            };
            Closed += (sender,args) => timer.Stop();
            PreviewKeyDown += (sender,args) => {
                if (busy) { if (args.Key==Key.Escape && testStop!=null) testStop.Cancel(); return; }
                if (args.Key == Key.F5) { Scan(); args.Handled = true; }
                if (args.Key == Key.Escape && page != 0) { Go(0); args.Handled = true; }
            };
            if (preview) return;
            timer.Tick += (s,e) => Sample();
            Loaded += (s,e) => { Go(0); timer.Start(); Scan(); };
        }

        internal FrameworkElement Preview(int tab, Plan snapshot, MachineSample machine)
        {
            plan = snapshot;
            sample = machine;
            page = tab;
            if (page==6) { internetSettings=ReadInternet(plan); link=linkMeter.Read(); }
            RenderPage();
            return root;
        }

        Button Caption(string symbol, Action action)
        {
            var b = Clicker(symbol,Icon(symbol,Sub,17),action,Clear,symbol == "close" ? "#B13549" : "#1C2530",0);
            b.Width=46; b.Height=32;
            return b;
        }
        void ToggleSize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        void Go(int tab)
        {
            if (busy) return;
            page = tab;
            notice = null;
            if (page==6 && internetSettings==null) { Scan(); return; }
            RenderPage();
            scroll.ScrollToHome();
            Sample();
        }
        void BuildRail()
        {
            var side = new DockPanel();
            var mark = new System.Windows.Shapes.Path { Data=Geometry.Parse("M3,27L15,8L24,8L12,27Z M15,27L27,8L34,8L22,27Z"),
                Fill=B(Mint),Width=36,Height=34,VerticalAlignment=VerticalAlignment.Center };
            var brand = Gap(Row(mark,Gap(Text("Glide",25,White,true),6)),22,27,0,29);
            DockPanel.SetDock(brand,Dock.Top);
            side.Children.Add(brand);
            device = Text("This PC",13,White,true);
            os = Text("Windows",11.5,Soft);
            var pc = Gap(Stack(Rule(),Gap(Split(Icon("monitor",Sub,21),Stack(device,Gap(os,0,3)),true,11),5,20,0,1)),17,0,16,24);
            DockPanel.SetDock(pc,Dock.Bottom);
            side.Children.Add(pc);
            var nav = Gap(Stack(),14,0,14);
            nav.VerticalAlignment=VerticalAlignment.Top;
            foreach (int i in new[]{0,5,1,6,2,7,3,4})
            {
                int n=i;
                bool active = n==page;
                string color = active ? Mint : n==5 ? Lavender : Sub;
                var label=Row(Icon(symbols[n],color,19),Gap(Text(tabs[n],14,color,true),13));
                if (n == 4)
                {
                    nav.Children.Add(Gap(Rule(),8,16,8,20));
                    label.Children.Add(Gap(Text(prefs.Auto ? "On" : "Off",11,prefs.Auto ? Mint : Soft,true),14,1));
                }
                var item=Clicker(tabs[n],label,()=>Go(n),active ? "#18322F" : Clear,active ? "#1A3D38" : "#1B232F",9);
                item.HorizontalContentAlignment = HorizontalAlignment.Left;
                item.Padding = new Thickness(14,0,0,0);
                item.Height = 42;
                nav.Children.Add(Gap(item,0,0,0,5));
            }
            side.Children.Add(nav);
            rail.Child = side;
        }

        void RenderPage(bool keep = false)
        {
            double offset = keep ? scroll.VerticalOffset : 0;
            meters.Clear();
            BuildRail();
            var content = new StackPanel { Margin = new Thickness(32,6,32,17), MaxWidth = 1150 };
            var scan = ActionButton("Scan again","cycle",Scan);
            scan.Visibility = (page < 2 || page==5 || page==6) && !busy ? Visibility.Visible : Visibility.Collapsed;
            var title = Split(Text(tabs[page],28,White,true),scan);
            content.Children.Add(Gap(title,0,0,0,20));
            if (notice != null)
            {
                string color = warning ? Amber : Mint;
                var dismiss = Clicker("Dismiss",Icon("close",Sub,15),()=>{notice=null;RenderPage();});
                dismiss.Padding=new Thickness(4);
                var note = Split(Split(Icon(warning?"info":"ok",color,18),Body(notice,color),true,10), dismiss);
                content.Children.Add(Gap(Box(note,warning?"#332B22":"#15312D",10,Clear,14,9),0,0,0,14));
            }
            if (busy || plan == null) content.Children.Add(WorkPanel());
            else
            {
                switch (page)
                {
                    case 0: Overview(content); break;
                    case 1: Tune(content); break;
                    case 2: MonitorPage(content); break;
                    case 3: History(content); break;
                    case 4: Care(content); break;
                    case 5: PlatinumPage(content); break;
                    case 6: InternetPage(content); break;
                    case 7: BenchmarkPage(content); break;
                }
            }
            rail.IsEnabled = !busy;
            scroll.Content = content;
            scroll.ScrollToVerticalOffset(offset);
            RefreshMeters();
        }

        void RefreshMeters()
        {
            if (sample == null) return;
            device.Text=sample.ComputerName;
            os.Text=sample.WindowsName.Replace(" Pro "," ").Replace(" Home "," ");
            os.ToolTip = sample.WindowsName;
            foreach (var update in meters) update(sample);
        }

        async void Sample()
        {
            if (measuring || testStop!=null || WindowState == WindowState.Minimized) return;
            bool detail = page==2;
            bool network = page==6;
            measuring = true;
            try {
                sample=await Task.Run(()=>metrics.Sample(detail));
                if (network) link=await Task.Run(()=>linkMeter.Read());
                RefreshMeters();
            }
            catch (Exception) { /* A missing live counter does not affect tuning. */ }
            finally { measuring=false; }
        }

        string work = "Checking your PC…";
        void Start(string message)
        {
            work = message;
            busy = true;
            notice = null;
            warning = false;
            RenderPage();
        }

        void Fail(Exception ex, bool lockChanges)
        {
            warning = true;
            blocked |= lockChanges;
            notice = (blocked ? "Changes paused. Reopen Glide before trying again. " : "") + SystemOptions.Explain(ex);
        }

        async void Scan()
        {
            if (busy) return;
            Start("Checking your PC…");
            try
            {
                plan = await Task.Run(()=>Plan.Scan(true));
                internetSettings=null;
                if (page==6)
                {
                    internetSettings=await Task.Run(()=>ReadInternet(plan));
                    Sample();
                }
                startup.RemoveWhere(k=>!plan.Launchers.Any(s=>s.Key==k));
                if (plan.Files.Count==0) clean=false;
            }
            catch (Exception ex) { Fail(ex,false); }
            finally { busy = false; if (plan == null) plan = new Plan { Settings=SystemOptions.All(),Files=new CleanupResult() };
                RenderPage(); }
        }

        void Optimize() { ApplyPlan(false); }

        async void ApplyPlan(bool platinum)
        {
            if (blocked || busy || plan==null) return;
            var selected = platinum ? plan.Extended(prefs,startup,omitted) : plan.Selected(prefs,startup);
            bool recycle = platinum ? PlatinumFiles : clean && plan.Files.Count > 0;
            if (selected.Count == 0 && !recycle) return;
            Start(selected.Any(s=>s.Group=="service" || s.Group=="network")
                ? "Applying changes… Watch for a Windows approval prompt." : "Saving your settings and applying changes…");
            try
            {
                Session result = await Task.Run(()=>engine.Apply(selected,recycle,false,platinum));
                page = 3;
                warning = result.Errors>0;
                notice = (warning ? "Some actions need attention. " : "Tune-up complete. ") +
                    Count(result.Pending,"setting") + " changed." + (result.Cleanup ? " " + Count(result.Recycled,"file") + " moved to the Recycle Bin." : "");
                clean=false;
                internetSettings=null;
                startup.Clear();
                plan = await Task.Run(()=>Plan.Scan(true));
            }
            catch (Exception ex) { Fail(ex,true); }
            finally { busy=false; RenderPage(); }
        }

        async void Restore(Session session)
        {
            if (blocked || busy) return;
            Start("Restoring your saved settings…");
            try
            {
                if (prefs.Auto) Weekly.Configure(prefs,false);
                await Task.Run(()=>engine.Undo(session,session.Internet ?
                    NetworkOptions.All().Concat(new[]{BandwidthOptions.Create()}).ToList() : SystemOptions.All(session.Platinum)));
                warning = session.Pending>0;
                notice = warning ? "Some settings could not be restored. Your backup is still available." : "Settings restored.";
                internetSettings=null;
                plan = await Task.Run(()=>Plan.Scan(true));
            }
            catch (Exception ex) { Fail(ex,true); }
            finally { busy=false; RenderPage(); }
        }

        void Update(Action change)
        {
            if (blocked || busy) return;
            try { change(); Store.Save(prefs); notice=null; }
            catch (Exception ex) { Fail(ex,true); }
            RenderPage(!blocked);
        }
    }
}
