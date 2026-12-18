using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Threading;

namespace Glide
{
    // Use the effective Delivery Optimization settings. Never overwrite managed
    // values, business hours, absolute limits or existing user preferences.
    internal static class BandwidthOptions
    {
        const string Scope = @"root\Microsoft\Windows\DeliveryOptimization";
        const string Original = "default45", Limit = "20";

        public static Setting Create()
        {
            return new Setting {
                Key="internet.bandwidth", Label="Background downloads", Goal=Limit,
                Read=Read, Write=(before,next)=>Apply(before,next,Read,Launch)
            };
        }

        public static string Describe(string before,string after)
        {
            return "Windows background downloads   ·   Default (45%) → 20%";
        }

        public static string Detail(Setting option)
        {
            if (option.Error!=null) return option.Error;
            if (option.Before==Limit) return "The background download limit is already 20%.";
            return "Reduce Windows Delivery Optimization’s background limit from 45% to 20%. Other apps have more room during downloads. Updates may take longer.";
        }

        internal static string Interpret(int value,int source,int absolute,int absoluteProvider,int scheduleProvider)
        {
            if (absolute!=0 || absoluteProvider!=99 || scheduleProvider!=99)
                throw new InvalidOperationException("Keeping the existing bandwidth limit or download schedule.");
            if (source==99 && value==45) return Original;
            if ((source==9 || source==8) && value==20) return Limit;
            throw new InvalidOperationException("Keeping the current custom or managed download limit.");
        }

        static int[] Query(string className, params string[] fields)
        {
            using (var search = new ManagementObjectSearcher(Scope,"SELECT * FROM "+className))
            {
                search.Options.Timeout=TimeSpan.FromSeconds(4);
                using (var rows=search.Get())
                foreach (ManagementBaseObject row in rows)
                using (row)
                {
                    var values=new int[fields.Length];
                    for(int i=0;i<fields.Length;i++)
                    {
                        object raw=row[fields[i]];
                        if (raw==null) throw new InvalidOperationException("Missing download limit information.");
                        values[i]=Convert.ToInt32(raw,CultureInfo.InvariantCulture);
                    }
                    return values;
                }
            }
            throw new InvalidOperationException("Windows could not verify the download limit.");
        }

        static string Read()
        {
            int[] rates,schedule;
            try
            {
                rates=Query("MSFT_DeliveryOptimizationConfig","DownBackLimitPct","DownBackLimitPctProvider",
                    "DownBackLimitBps","DownBackLimitBpsProvider");
                schedule=Query("MSFT_DeliveryOptimizationExtendedConfig","SetHoursToLimitDownloadBackgroundProvider");
            }
            catch(Exception) { throw new InvalidOperationException("Delivery Optimization settings are unavailable on this account."); }
            return Interpret(rates[0],rates[1],rates[2],rates[3],schedule[0]);
        }

        // All commands are literals. Resolve modules inside Windows PowerShell,
        // never from the working directory or a user-controlled module path.
        internal static ProcessStartInfo Command(string before,string after)
        {
            string operation;
            if (before==Original && after==Limit)
                operation="if($c.DownBackLimitPct -ne 45 -or $c.DownBackLimitPctProvider -ne 99){exit 8}; Set-DOPercentageMaxBackgroundBandwidth -MaxBackgroundBandwidthPercentage 20";
            else if (before==Limit && after==Original)
                operation="if($c.DownBackLimitPct -ne 20 -or $c.DownBackLimitPctProvider -notin 8,9){exit 8}; Set-DOPercentageMaxBackgroundBandwidth -Reset";
            else throw SystemOptions.Conflict();
            const string check=@"$ErrorActionPreference='Stop'; $env:PSModulePath=$PSHOME+'\Modules'; " +
                @"Import-Module ($PSHOME+'\Modules\CimCmdlets\CimCmdlets.psd1'); " +
                @"Import-Module ($PSHOME+'\Modules\DeliveryOptimization\DeliveryOptimization.psd1'); " +
                "$c=Get-DOConfig -Verbose 4>$null; " +
                "if($c.DownBackLimitBps -ne 0 -or $c.DownBackLimitBpsProvider -ne 99 -or $c.SetHoursToLimitDownloadBackgroundProvider -ne 99){exit 8}; ";
            string exe=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
            return new ProcessStartInfo(exe,"-NoLogo -NoProfile -NonInteractive -Command \""+check+operation+"\""){
                UseShellExecute=true, Verb="runas", WorkingDirectory=Environment.SystemDirectory, WindowStyle=ProcessWindowStyle.Hidden
            };
        }

        static int Launch(ProcessStartInfo cmd)
        {
            using (var proc=Process.Start(cmd))
            {
                if (proc==null) throw new InvalidOperationException("Windows could not start Delivery Optimization.");
                proc.WaitForExit();
                return proc.ExitCode;
            }
        }

        internal static void Apply(string before,string next,Func<string> read,Func<ProcessStartInfo,int> launch)
        {
            var cmd=Command(before,next);
            if (read()!=before) throw SystemOptions.Conflict();
            int exit;
            try { exit=launch(cmd); }
            catch(Win32Exception error)
            {
                if(error.NativeErrorCode==1223) throw new InvalidOperationException("Administrator approval was canceled.");
                throw;
            }
            if(exit==8) throw SystemOptions.Conflict();
            if(exit!=0) throw new InvalidOperationException("Windows could not apply the background download limit.");
            for (int i=0;i<5;i++)
            {
                if (read()==next) return;
                Thread.Sleep(200);
            }
            throw new InvalidOperationException("The new download limit could not be verified.");
        }
    }
}
