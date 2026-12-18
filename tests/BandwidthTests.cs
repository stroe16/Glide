using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.ComponentModel;

namespace Glide
{
    internal static class BandwidthTests
    {
        static void Check(bool success,string label)
        {
            if (!success) throw new Exception(label);
        }

        static void Reject(Action operation)
        {
            try { operation(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Unexpected action accepted");
        }

        public static int Main(string[] args)
        {
            try
            {
                string baseline=BandwidthOptions.Interpret(45,99,0,99,99);
                string cap=BandwidthOptions.Interpret(20,9,0,99,99);
                Check(cap=="20" && baseline!=cap,"Default and limit");
                Reject(()=>BandwidthOptions.Interpret(45,7,0,99,99));
                Reject(()=>BandwidthOptions.Interpret(45,99,1024,99,99));
                Reject(()=>BandwidthOptions.Interpret(45,99,0,99,5));
                Reject(()=>BandwidthOptions.Interpret(10,8,0,99,99));
                Reject(()=>BandwidthOptions.Command(baseline,cap+" other"));
                Reject(()=>BandwidthOptions.Command("20","50"));
                string simulated=baseline;
                int calls=0;
                Func<ProcessStartInfo,int> launch=cmd=>{
                    Check(cmd.FileName==Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe") &&
                        cmd.Verb=="runas" && cmd.UseShellExecute,"Windows host");
                    Check(cmd.Arguments.Contains("-NoProfile") && cmd.Arguments.Contains("Get-DOConfig"),"Check policy after UAC");
                    Check(cmd.Arguments.EndsWith((calls==0?"-MaxBackgroundBandwidthPercentage 20":"-Reset")+"\""),"Expected command");
                    simulated=calls++==0 ? cap : baseline;
                    return 0;
                };
                BandwidthOptions.Apply(baseline,cap,()=>simulated,launch);
                Reject(()=>BandwidthOptions.Apply(baseline,cap,()=>simulated,launch));
                BandwidthOptions.Apply(cap,baseline,()=>simulated,launch);
                Check(calls==2 && simulated==baseline,"Simulated apply/undo");
                Reject(()=>BandwidthOptions.Apply(baseline,cap,()=>simulated,c=>{ throw new Win32Exception(1223); }));
                var fake=new Setting{ Key="internet.bandwidth", Goal=cap, Before=baseline, Read=()=>simulated,
                    Write=(from,to)=>{simulated=to;} };
                var selected=new List<Setting>{fake};
                var state=new Preferences();
                var engine=new Engine(state,p=>{});
                Reject(()=>engine.Apply(selected,false,true));
                var run=engine.Apply(selected,false,false,false,true);
                Check(run.Internet && run.Pending==1 && run.Changes.Single().Describe().Contains("20%"),"Recorded change");
                engine.Undo(run,selected);
                Check(simulated==baseline && run.Pending==0,"Internet undo");
                var live=BandwidthOptions.Create();
                live.Inspect();
                Console.WriteLine("Simulated limit, policy guard and recovery passed. Read only: "+BandwidthOptions.Detail(live));
                if (args.Contains("--default")) Check(live.Ready && live.Before==baseline,"Active provider should report default 45%.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
