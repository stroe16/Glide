using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;

namespace Glide
{
    internal static class AppList
    {
        public static List<AppUsage> Order(IEnumerable<AppUsage> apps, string filter, bool closable, bool cpu, bool reverse)
        {
            var match=apps.Where(a=>(!closable || a.CanClose) &&
                a.Name.IndexOf(filter.Trim(),StringComparison.OrdinalIgnoreCase)>=0);
            Func<AppUsage,double> metric=a=>cpu ? a.CpuPercent : a.Bytes;
            return match.OrderBy(a=>Double.IsNaN(metric(a))).ThenBy(a=>reverse ? metric(a) : -metric(a))
                .ThenBy(a=>a.Name,StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    internal sealed partial class Dashboard
    {
        bool byCpu, ascending, windowsOnly;
        int appPage;
        string searchText="";
        const int PerPage=7;

        static Grid TableRow(UIElement first, UIElement second, UIElement third, UIElement fourth, int columnWidth=120)
        {
            var grid=new Grid();
            int i=0;
            foreach(var element in new[]{first,second,third,fourth})
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width=i==0 ? new GridLength(1,GridUnitType.Star) :
                    new GridLength(i==3 ? 115 : columnWidth) });
                Grid.SetColumn(element,i++);
                grid.Children.Add(element);
            }
            return grid;
        }

        static T Right<T>(T el) where T:FrameworkElement
        {
            el.HorizontalAlignment=HorizontalAlignment.Right;
            return el;
        }

        static TextBlock SmallValue(string value,string color=Sub)
        {
            return Right(Text(value,13,color,true));
        }

        void RunningApps(StackPanel host)
        {
            var query=new TextBox { Text=searchText, FontSize=13, Foreground=B(White), Background=B(Clear),
                BorderThickness=new Thickness(0), CaretBrush=B(Mint), VerticalContentAlignment=VerticalAlignment.Center,
                MaxLength=100, Width=144, Padding=new Thickness(0,0,2,0) };
            AutomationProperties.SetName(query,"Search apps");
            var hint=Text("Search apps",13,Soft);
            hint.IsHitTestVisible=false;
            hint.Visibility=searchText.Length==0?Visibility.Visible:Visibility.Hidden;
            var input=new Grid();
            input.Children.Add(query); input.Children.Add(hint);
            var find=Box(Row(Gap(Icon("find",Soft,16),0,1,7),input),Card,8,Line,10,6);
            find.Cursor=Cursors.IBeam;
            find.MouseLeftButtonDown+=(sender,args)=>query.Focus();
            var filter=Clicker("Show closable apps only",Row(Icon(windowsOnly?"ok":"monitor",windowsOnly?Mint:Sub,15),
                Gap(Text("Can close",12.5,windowsOnly?Mint:Sub,true),6)),()=>{
                windowsOnly=!windowsOnly; appPage=0; RenderPage(true);
            },windowsOnly?"#193832":Card);
            filter.BorderBrush=B(Line); filter.Height=33; filter.Padding=new Thickness(10,0,10,0);
            filter.ToolTip="Only show apps with a window Glide can ask to close";
            host.Children.Add(Heading("Running apps",Row(Gap(filter,0,0,9),find),19));
            var rows=Stack();
            var counter=Text("",12,Sub);
            var status=Body("",Sub,12.5);
            status.Visibility=Visibility.Collapsed;
            var arrows=Row();
            var columnHeaders=Stack();

            Action redraw=null;
            var prev=Clicker("Previous apps",Icon("back",Sub,16),()=>{appPage=Math.Max(0,appPage-1);redraw();});
            var next=Clicker("Next apps",Icon("next",Sub,16),()=>{appPage++;redraw();});
            prev.Height=prev.Width=next.Height=next.Width=28;
            arrows.Children.Add(prev); arrows.Children.Add(Gap(next,5));
            Func<string,bool,Button> sort=(name,cpu)=>{
                bool selected=cpu==byCpu;
                var button=Right(Clicker("Sort by "+name,Row(Text(name,13,selected?Mint:Sub,true),
                    Gap(Icon(selected && ascending?"up":"down",selected?Mint:Soft,14),4,2)),()=>{
                        ascending=cpu==byCpu && !ascending; byCpu=cpu;
                        appPage=0;redraw();
                    }));
                button.Padding=new Thickness(7,4,0,4);
                button.ToolTip=selected && !ascending ? "Lowest first" : "Highest first";
                return button;
            };

            bool confirming=false;
            Action<AppUsage> close=app=>{
                if(!app.CanClose) return;
                MessageBoxResult answer;
                confirming=true;
                try
                {
                    answer=MessageBox.Show(this,"Ask "+app.Name+" to close "+Count(app.WindowCount,"window")+
                        "?\n\nSave your work first. The app can prompt you to save, cancel the request or keep running in the background.",
                        "Close "+app.Name+"?",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No);
                }
                finally
                {
                    confirming=false;
                    Keyboard.ClearFocus();
                    redraw();
                }
                if (answer!=MessageBoxResult.Yes) return;
                int sent=0;
                try { sent=AppWindows.RequestClose(app); }
                catch (Exception) { /* Do not escalate if Windows denies the request. */ }
                status.Text=sent>0 ? "Asked "+app.Name+" to close "+Count(sent,"window")+". Check for save prompts." :
                    "Could not reach the original window. The app may have closed or restarted.";
                status.Foreground=B(sent>0?Mint:Amber);
                status.Visibility=Visibility.Visible;
                Sample();
            };

            Action renderHeader=()=>{
                columnHeaders.Children.Clear();
                columnHeaders.Children.Add(Gap(TableRow(Text("App",13,Sub,true),sort("CPU",true),sort("Memory",false),
                    SmallValue("Action")),0,4,1,6));
            };
            bool cpuState=!byCpu,dirState=!ascending;
            redraw=()=>{
                if (cpuState!=byCpu || dirState!=ascending)
                {
                    cpuState=byCpu; dirState=ascending; renderHeader();
                }
                var list=AppList.Order(sample==null?new List<AppUsage>():sample.Apps,searchText,windowsOnly,byCpu,ascending);
                appPage=Math.Min(appPage,Math.Max(0,(list.Count-1)/PerPage));
                int start=appPage*PerPage;
                prev.IsEnabled=appPage>0;
                next.IsEnabled=start+PerPage<list.Count;
                counter.Text=list.Count==0 ? "0 apps" : (start+1)+"–"+Math.Min(list.Count,start+PerPage)+" of "+Count(list.Count,"app");
                rows.Children.Clear();
                if (list.Count==0) rows.Children.Add(Gap(Body(sample==null || sample.Apps.Count==0 ?
                    "Waiting for app data…" : "No apps match this filter."),0,18,0,18));
                foreach(var item in list.Skip(start).Take(PerPage))
                {
                    var app=item;
                    string cpu=Double.IsNaN(app.CpuPercent) ? "—" : app.CpuPercent.ToString("0.0")+"%";
                    var name=Text(app.Name,13.5,White,true);
                    name.ToolTip=app.Name+" · "+Count(app.ProcessCount,"process group member");
                    var primary=Split(name,Text(app.ProcessCount>1 ? "×"+app.ProcessCount : "",12,Soft));
                    FrameworkElement action;
                    if (app.CanClose)
                    {
                        var button=Right(Clicker("Close "+app.Name,Row(Icon("close",Sub,14),Gap(Text("Close",12.5,White,true),4)),
                            ()=>close(app),"#212B38","#6B3944",7));
                        button.Padding=new Thickness(10,4,10,4);
                        button.ToolTip="Request a normal close for "+Count(app.WindowCount,"window");
                        action=button;
                    }
                    else
                    {
                        action=Right(Text("—",13,Soft));
                        action.ToolTip="No eligible window to close";
                    }
                    var line=TableRow(primary,SmallValue(cpu,byCpu?Mint:Sub),SmallValue(Size(app.Bytes),byCpu?Sub:Mint),action);
                    line.Height=40;
                    rows.Children.Add(line); rows.Children.Add(Rule());
                }
            };
            query.TextChanged+=(sender,args)=>{
                searchText=query.Text;
                hint.Visibility=searchText.Length==0?Visibility.Visible:Visibility.Hidden;
                appPage=0; redraw();
            };
            host.Children.Add(Box(Stack(columnHeaders,Rule(),rows,Gap(Split(counter,arrows),0,6),status),Card,14,Line,17,7));
            host.Children.Add(Gap(Body("Click CPU or Memory to sort. Usage is grouped by process name. Shared memory may count more than once.",Soft,12),2,8));
            // Keep the intended target stable while the user is pointing at a close button.
            meters.Add(s=>{
                if (confirming) return;
                if (rows.IsKeyboardFocusWithin || (rows.IsMouseOver &&
                    rows.Children.OfType<Grid>().SelectMany(g=>g.Children.OfType<Button>()).Any(b=>b.IsMouseOver)))
                    counter.Text="App list paused while targeting Close";
                else redraw();
            });
            redraw();
        }
    }
}
