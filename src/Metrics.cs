using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace Glide
{
    internal sealed class MachineSample
    {
        public double CpuPercent { get; set; }
        public long RamTotal { get; set; }
        public long RamAvailable { get; set; }
        public TimeSpan Uptime { get; set; }
        public string CpuName { get; set; }
        public string WindowsName { get; set; }
        public string ComputerName { get; set; }
        public List<VolumeInfo> Drives { get; set; }
        public List<AppUsage> Apps { get; set; }
    }

    internal sealed class VolumeInfo
    {
        public string Name { get; set; }
        public long Total { get; set; }
        public long Free { get; set; }
        public bool IsSystem { get; set; }
    }

    internal sealed class AppUsage
    {
        public string Name { get; set; }
        public long Bytes { get; set; }
        public double CpuPercent { get; set; }
        public int ProcessCount { get; set; }
        public bool CanClose { get { return WindowCount != 0; } }
        public int WindowCount { get { return Windows.Count; } }
        internal readonly List<AppWindows.Target> Windows = new List<AppWindows.Target>();

        public AppUsage() { CpuPercent = double.NaN; }
    }

    // Both timestamps come from GetProcessTimes in 100 ns units. PID alone
    // cannot identify a process: Windows may reuse it between two samples.
    internal struct ProcessUsage
    {
        internal int Id;
        internal string Name;
        internal long Bytes, Created, CpuTicks;
    }

    internal sealed class AppSampler
    {
        private Dictionary<int, ProcessUsage> previous = new Dictionary<int, ProcessUsage>();
        private long previousTime;

        internal List<AppUsage> Group(Dictionary<int, ProcessUsage> processes, long now, int cores)
        {
            double elapsed = (now - previousTime) / (double)Stopwatch.Frequency;
            double capacity = elapsed * TimeSpan.TicksPerSecond * cores;
            var totals = new Dictionary<string, AppUsage>(StringComparer.OrdinalIgnoreCase);
            foreach (ProcessUsage item in processes.Values)
            {
                AppUsage app;
                if (!totals.TryGetValue(item.Name, out app))
                    totals.Add(item.Name, app = new AppUsage { Name = item.Name });
                app.Bytes += item.Bytes;
                app.ProcessCount++;
                ProcessUsage old;
                if (capacity <= 0 || elapsed > 10 || item.Created <= 0 ||
                    !previous.TryGetValue(item.Id, out old) || old.Created != item.Created ||
                    item.CpuTicks < old.CpuTicks) continue;
                double percent = 100.0 * (item.CpuTicks - old.CpuTicks) / capacity;
                if (double.IsNaN(app.CpuPercent)) app.CpuPercent = 0;
                app.CpuPercent = Math.Min(100.0, app.CpuPercent + percent);
            }
            previous = processes;
            previousTime = now;
            return totals.Values.OrderByDescending(a => a.Bytes)
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    // Sample sequentially on a worker. Only CPU counters persist across snapshots.
    internal sealed class Metrics
    {
        private readonly string cpuName;
        private readonly string windowsName;
        private readonly string computerName;
        private long previousTotal, previousIdle;
        private AppSampler sampler;

        public Metrics()
        {
            computerName = "This PC";
            try { computerName = Environment.MachineName; }
            catch (InvalidOperationException) { }
            cpuName = ReadValue(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                                "ProcessorNameString", "Processor unavailable");
            const string version = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string product = ReadValue(version, "ProductName", "Windows");
            int build;
            // Some Windows 11 installations retain a Windows 10 ProductName.
            if (product.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(ReadValue(version, "CurrentBuild", ""), out build) && build >= 22000)
                product = "Windows 11" + product.Substring("Windows 10".Length);
            windowsName = (product + " " + ReadValue(version, "DisplayVersion", "")).Trim();
        }

        private static string ReadValue(string key, string name, string fallback)
        {
            try
            {
                string text = Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + key, name, null) as string;
                if (!String.IsNullOrWhiteSpace(text)) return text.Trim();
            }
            catch (Exception) { } // Registry information is optional.
            return fallback;
        }

        public MachineSample Sample(bool details)
        {
            MachineSample sample = new MachineSample
            {
                ComputerName = computerName, CpuName = cpuName, WindowsName = windowsName,
                CpuPercent = ReadCpu(), Uptime = TimeSpan.FromMilliseconds(GetTickCount64()),
                Drives = new List<VolumeInfo>(), Apps = new List<AppUsage>()
            };
            MemoryStatus memory = new MemoryStatus { Length = Marshal.SizeOf(typeof(MemoryStatus)) };
            if (GlobalMemoryStatusEx(ref memory))
            {
                sample.RamTotal = memory.TotalPhysical;
                sample.RamAvailable = memory.AvailablePhysical;
            }
            try { ReadDrives(sample.Drives); }
            catch (Exception) { } // Keep other counters when drive enumeration is restricted.
            if (details)
            {
                try { sample.Apps = ReadApps(); }
                catch (Exception) { } // Process information may be restricted independently.
            }
            else sampler = null; // Start a fresh interval after returning to Monitor.
            return sample;
        }

        private double ReadCpu()
        {
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return double.NaN;
            // Kernel time already includes idle time on Windows.
            long elapsed = kernel + user - previousTotal;
            long idleDelta = idle - previousIdle;
            bool valid = previousTotal > 0 && elapsed > 0 && idleDelta >= 0;
            previousTotal = kernel + user;
            previousIdle = idle;
            return valid ? Math.Max(0, 100.0 * (elapsed - idleDelta) / elapsed) : double.NaN;
        }

        private static void ReadDrives(List<VolumeInfo> drives)
        {
            string system = Path.GetPathRoot(Environment.SystemDirectory);
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                    VolumeInfo volume = new VolumeInfo
                    {
                        Name = drive.Name.TrimEnd('\\'), Total = drive.TotalSize,
                        Free = drive.AvailableFreeSpace,
                        IsSystem = String.Equals(system, drive.Name, StringComparison.OrdinalIgnoreCase)
                    };
                    if (volume.Total > 0 && volume.Free >= 0 && volume.Free <= volume.Total)
                        drives.Insert(volume.IsSystem ? 0 : drives.Count, volume);
                }
                catch (IOException) { } // A disk can disappear between reads.
                catch (UnauthorizedAccessException) { }
            }
        }

        private List<AppUsage> ReadApps()
        {
            HashSet<int> owned = CurrentUserProcesses();
            if (owned.Count == 0) return new List<AppUsage>();
            var processes = new Dictionary<int, ProcessUsage>();
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    if (!owned.Contains(process.Id)) continue;
                    try
                    {
                        string name = process.ProcessName;
                        if (String.IsNullOrWhiteSpace(name)) continue;
                        var item = new ProcessUsage { Id = process.Id, Name = name, Bytes = process.WorkingSet64 };
                        AppWindows.ReadTimes(item.Id, out item.Created, out item.CpuTicks);
                        processes.Add(item.Id, item);
                    }
                    catch (InvalidOperationException) { } // Process exited while sampling.
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            if (sampler == null) sampler = new AppSampler();
            var apps = sampler.Group(processes, Stopwatch.GetTimestamp(), Environment.ProcessorCount);
            AppWindows.Attach(processes, apps);
            return apps;
        }

        // Session ID alone would include Windows services running on the desktop.
        // WTS supplies the owner SID without opening a handle to each process.
        internal static HashSet<int> CurrentUserProcesses()
        {
            var ids = new HashSet<int>();
            SecurityIdentifier user;
            int session;
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent()) user = identity.User;
            using (Process current = Process.GetCurrentProcess()) session = current.SessionId;
            IntPtr records;
            int count;
            if (user == null || !WTSEnumerateProcessesW(IntPtr.Zero, 0, 1, out records, out count))
                return ids;
            try
            {
                int size = Marshal.SizeOf(typeof(SessionProcess));
                for (int i = 0; i < count; ++i)
                {
                    var item = (SessionProcess)Marshal.PtrToStructure(
                        IntPtr.Add(records, i * size), typeof(SessionProcess));
                    if (item.SessionId == session && item.UserSid != IntPtr.Zero &&
                        user.Equals(new SecurityIdentifier(item.UserSid)))
                        ids.Add(item.ProcessId);
                }
            }
            finally { WTSFreeMemory(records); }
            return ids;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SessionProcess
        {
            public int SessionId, ProcessId;
            public IntPtr ProcessName, UserSid;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public int Length, Load;
            public long TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile;
            public long TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("wtsapi32.dll", ExactSpelling = true)]
        private static extern bool WTSEnumerateProcessesW(IntPtr server, int reserved, int version,
                                                           out IntPtr processes, out int count);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("wtsapi32.dll")]
        private static extern void WTSFreeMemory(IntPtr memory);
    }
}
