using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Glide
{
    internal sealed partial class Dashboard
    {
        static readonly string[] Groups = { "files", "registry", "service", "network", "gaming", "input" };
        static readonly string[] Names = { "Junk file cleanup", "Registry settings", "Windows services", "Network tuning", "Game smoothness", "Mouse & keyboard" };
        static readonly string[] Marks = { "trash", "windows", "care", "network", "pulse", "mouse" };
        static readonly string[] Hues = { Mint, Blue, Lavender, Blue, Mint, Lavender };
        readonly HashSet<string> omitted = new HashSet<string>();
        bool platinumClean = true;
        int expanded = -1;

        bool PlatinumFiles { get { return platinumClean && plan.Files.Count > 0 && plan.Files.Error == null; } }
        int PlatinumCount { get { return plan.Extended(prefs,startup,omitted).Count + (PlatinumFiles ? 1 : 0); } }

        int Available(int i)
        {
            if (i==0) return plan.Files.Count>0 && plan.Files.Error==null ? 1 : 0;
            return plan.Settings.Count(s=>s.Group==Groups[i] && s.Ready);
        }

        int Included(int i)
        {
            if (i==0) return PlatinumFiles ? 1 : 0;
            return plan.Settings.Count(s=>s.Group==Groups[i] && s.Ready && !omitted.Contains(s.Key));
        }

        bool SomeUnavailable(int i)
        {
            return i==0 ? plan.Files.Error!=null || plan.Files.Limited :
                plan.Settings.Any(s=>s.Group==Groups[i] && s.Error!=null);
        }

        string Status(int i)
        {
            if (Available(i)>0)
                return Included(i)==0 ? "Skipped" : Included(i)<Available(i) ? Included(i)+" of "+Available(i) : "Selected";
            if (SomeUnavailable(i)) return "Review";
            if (i==0) return "Clear";
            if (plan.Settings.Where(s=>s.Group==Groups[i]).All(s=>s.Before==null)) return "Default";
            return "Already set";
        }

        string ShortDetail(int i)
        {
            if (i==0)
            {
                if (plan.Files.Error!=null) return plan.Files.Error;
                if (plan.Files.Count==0) return plan.Files.Limited ? "Scan limit reached. No eligible files in this batch." : "No old .tmp files eligible for recycling.";
                return "Move " + Count(plan.Files.Count,"old .tmp file")+" ("+Size(plan.Files.Bytes)+") to the Recycle Bin.";
            }
            var options=plan.Settings.Where(s=>s.Group==Groups[i]).ToList();
            if (options.All(s=>s.Error!=null)) return options.First().Error;
            if (i==1) return options[0].Ready ? "Turn off transparency in Windows menus and surfaces." : DesktopOptions.Detail(options[0]);
            if (i==2) return options[0].Ready ? "Switch Downloaded Maps Manager to Manual for all users. Requires admin approval." :
                ServiceOptions.Detail(options[0]);
            if (i==3) return SomeUnavailable(i) ? "Some network settings could not be verified. Expand for details." :
                Available(i)>0 ? "Restore recommended TCP or receive-side scaling settings. Requires admin approval." :
                "TCP auto-tuning is normal and receive-side scaling is enabled.";
            if (i==4)
            {
                bool mode=options.Any(s=>s.Key=="gaming.mode" && s.Ready);
                bool flip=options.Any(s=>s.Key=="gaming.flip" && s.Ready);
                if (mode && flip) return "Enable Game Mode and windowed game optimizations.";
                if (mode) return "Enable Game Mode to prioritize games. Results vary by game.";
                if (flip) return "Enable windowed game optimizations for compatible DX10/11 games.";
                return SomeUnavailable(i) ? "Review settings that Windows could not verify." : "Keeping your current Game Mode and windowed game settings.";
            }
            var labels = new List<string>();
            foreach (var s in options.Where(x=>x.Ready && !omitted.Contains(x.Key)))
            {
                if (s.Key=="input.mouse") labels.Add("acceleration off");
                if (s.Key=="input.delay") labels.Add("shorter key repeat delay");
                if (s.Key=="input.speed") labels.Add("faster key repeat");
                if (s.Key=="input.trails") labels.Add("trails off");
            }
            if (labels.Count==0) return "Pointer movement and held-key repeat preferences.";
            var summary=String.Join(", ",labels);
            return Char.ToUpper(summary[0])+summary.Substring(1)+".";
        }

        FrameworkElement PlatinumGrid()
        {
            var grid=new System.Windows.Controls.Primitives.UniformGrid {Columns=2,Rows=3};
            for (int i=0;i<Groups.Length;i++)
            {
                int n=i;
                string status=Status(i);
                var cell=Split(Row(Tile(Marks[i],Hues[i]),Gap(Text(Names[i],14,White,true),10)),
                    Text(status,12,SomeUnavailable(i)?Amber:Included(i)>0?Mint:Sub,true));
                var button=Clicker(Names[i],cell,()=>{ expanded=n; Go(5); },Card,"#1E2936",10);
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                button.BorderBrush=B(Line);
                button.Padding=new Thickness(13,9,15,9);
                button.ToolTip=ShortDetail(i);
                grid.Children.Add(Gap(button,i%2==1?5:0,0,i%2==0?5:0,8));
            }
            return grid;
        }

        void SetGroup(int i,bool value)
        {
            if (i==0) platinumClean=value;
            foreach (var s in plan.Settings.Where(x=>x.Group==Groups[i] && x.Ready))
                if (value) omitted.Remove(s.Key); else omitted.Add(s.Key);
            RenderPage(true);
        }

        static string Detail(Setting s)
        {
            if (s.Error!=null) return s.Error;
            switch(s.Group)
            {
                case "input": return InputOptions.Detail(s);
                case "network": return NetworkOptions.Detail(s);
                case "service": return ServiceOptions.Detail(s);
                default: return DesktopOptions.Detail(s);
            }
        }

        FrameworkElement ExtraInfo(int i)
        {
            var list=Stack();
            if (i==0)
            {
                list.Children.Add(Gap(Body("Only .tmp files inactive for at least 14 days in your local Temp folder qualify. Restore files in the Recycle Bin. Space stays in use until the bin is emptied. No apps are uninstalled."),0,11,0,10));
                if (plan.Files.Limited) list.Children.Add(Body("The scan reached its safety limit.",Amber));
            }
            foreach (var option in plan.Settings.Where(s=>s.Group==Groups[i]))
            {
                var s=option;
                var text=Stack(Text(s.Label,13,White,true),Gap(Body(Detail(s),s.Error==null ? Sub : Amber,12.5),0,3));
                FrameworkElement toggle;
                if (s.Ready)
                {
                    toggle=Switch(s.Label,!omitted.Contains(s.Key),v=>{
                        if (v) omitted.Remove(s.Key); else omitted.Add(s.Key);
                        RenderPage(true);
                    });
                    toggle.IsEnabled=!blocked;
                }
                else toggle=Text(s.Error!=null ? "Skipped" : s.Before==null ? "Default" : "Already set",12,Soft,true);
                list.Children.Add(Gap(Split(text,toggle),0,10,0,10));
            }
            if (i==5) list.Children.Add(Gap(Body("These settings change pointer movement and how held keys repeat. They do not shorten the first keypress or change device polling rates.",Soft,12),0,2,0,10));
            return Gap(Box(list,"#101720",9,Clear,15,4),11,0,11,10);
        }

        void PlatinumPage(StackPanel host)
        {
            var apply=ActionButton("Apply Platinum","spark",()=>ApplyPlan(true),true);
            apply.IsEnabled=PlatinumCount>0 && !blocked;
            var regular=plan.Selected(prefs,startup).Count;
            string summary=regular==0 ? "Expand a row to review individual settings." :
                "Includes "+Count(regular,"setting")+" from Tune-up. Expand a row to customize.";
            var intro=Split(Stack(Text(Count(PlatinumCount,"change")+" selected",19,White,true),Gap(Body(summary),0,4)),apply);
            host.Children.Add(Gap(Box(intro,"#182631",13,"#2C4251",19,14),0,0,0,16));
            var content=Stack();
            for (int i=0;i<Groups.Length;i++)
            {
                int n=i;
                if (i>0) content.Children.Add(Rule());
                var label=Stack(Text(Names[i],14.5,White,true),Gap(Body(ShortDetail(i),Sub,12.5),0,2));
                var main=Split(Tile(Marks[i],Hues[i]),label,true,13);
                var expand=Clicker("Details for " + Names[i],Split(main,Icon(expanded==n?"up":"down",Soft,16)),
                    ()=>{ expanded=expanded==n ? -1 : n; RenderPage(true); });
                expand.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                expand.Padding=new Thickness(10,11,10,11);
                FrameworkElement end;
                if (Available(i)>0)
                {
                    var toggle=Switch(Names[i],Included(i)>0,v=>SetGroup(n,v));
                    toggle.IsEnabled=!blocked;
                    end=Row(Text(Included(i)>0 && Included(i)<Available(i) ? Status(i) : "",12,Sub),Gap(toggle,5));
                }
                else end=Text(Status(i),12,SomeUnavailable(i)?Amber:Sub,true);
                content.Children.Add(Gap(Split(expand,end,false,9),0,1,7,1));
                if (expanded==i) content.Children.Add(ExtraInfo(i));
            }
            host.Children.Add(Box(content,Card,14,Line,8,2));
            host.Children.Add(Gap(Split(Split(Icon("shield",Soft,16), Body("Undo settings in History. Restore recycled files from the Recycle Bin.",Soft,12),true,7),
                Link("Tune-up",()=>Go(1))),1,11));
            host.Children.Add(Gap(Body("Input adjustments affect pointer feel and key repeat. They don’t change hardware latency. Game Mode may help with stutter, but results vary.",Soft,12),1,6));
        }
    }
}
