using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Glide
{
    internal static class AppWindows
    {
        internal sealed class Target
        {
            internal readonly IntPtr Window;
            internal readonly int Id;
            internal readonly uint ThreadId;
            internal readonly long Created;
            internal readonly string Name;

            internal Target(IntPtr window, int id, uint threadId, long created, string name)
            {
                Window = window;
                Id = id;
                ThreadId = threadId;
                Created = created;
                Name = name;
            }
        }

        const int QueryLimitedInformation = 0x1000;
        const uint CloseMessage = 0x0010;
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        static readonly HashSet<string> Excluded = new HashSet<string>(Names) {
            "Glide", "System", "Idle", "Registry", "explorer", "dwm", "sihost", "svchost",
            "csrss", "wininit", "winlogon", "lsass", "services", "smss", "conhost", "dllhost",
            "rundll32", "taskhostw", "taskmgr", "RuntimeBroker", "ApplicationFrameHost",
            "ShellExperienceHost", "StartMenuExperienceHost", "ShellHost", "SearchHost",
            "SearchApp", "TextInputHost", "LockApp", "LogonUI", "SystemSettings", "ctfmon",
            "SecurityHealthHost", "SecurityHealthSystray", "SecHealthUI", "MsMpEng", "consent"
        };

        // A failed timing read leaves a missing CPU sample, never a guess.
        internal static void ReadTimes(int id, out long created, out long cpuTicks)
        {
            created = cpuTicks = 0;
            using (var handle = OpenProcess(QueryLimitedInformation, false, id))
            {
                long start, exit, kernel, user;
                if (handle.IsInvalid || !GetProcessTimes(handle, out start, out exit, out kernel, out user)) return;
                created = start;
                cpuTicks = kernel + user;
            }
        }

        internal static void Attach(Dictionary<int,ProcessUsage> processes, List<AppUsage> apps)
        {
            var groups = apps.ToDictionary(app => app.Name, Names);
            EnumWindows(delegate(IntPtr window, IntPtr unused) {
                try
                {
                    int pid;
                    ProcessUsage process;
                    AppUsage app;
                    if (GetWindowThreadProcessId(window, out pid) == 0 || !processes.TryGetValue(pid, out process)
                        || process.Created <= 0 || !groups.TryGetValue(process.Name, out app)) return true;
                    var target = Inspect(window);
                    if (target != null && target.Id == pid && target.Created == process.Created && Names.Equals(target.Name, app.Name))
                        app.Windows.Add(target);
                }
                catch (Exception) { } // Exclude windows that disappeared or could not be verified.
                return true;
            }, IntPtr.Zero);
        }

        static bool Allowed(int pid, string name)
        {
            return pid > 4 && pid != GetCurrentProcessId() && !String.IsNullOrWhiteSpace(name) && !Excluded.Contains(name);
        }

        static Target Inspect(IntPtr window)
        {
            const uint Owner = 4, Cloaked = 14;
            const int ExtendedStyle = -20, ToolWindow = 0x80, NoActivate = 0x08000000;
            int pid, cloaked;
            uint thread = GetWindowThreadProcessId(window, out pid);
            if (thread == 0 || pid == GetCurrentProcessId() || !IsWindowVisible(window) || !IsWindowEnabled(window)
                || GetWindow(window, Owner) != IntPtr.Zero || window == GetShellWindow() || GetWindowTextLengthW(window) == 0
                || (GetWindowLongW(window, ExtendedStyle) & (ToolWindow | NoActivate)) != 0
                || DwmGetWindowAttribute(window, Cloaked, out cloaked, sizeof(int)) != 0 || cloaked != 0) return null;
            var kind = new StringBuilder(256);
            if (GetClassNameW(window, kind, kind.Capacity) == 0 || kind.ToString() == "#32770") return null;
            using (var handle = OpenProcess(QueryLimitedInformation, false, pid))
            {
                long start, exit, kernel, user;
                bool critical;
                if (handle.IsInvalid || !IsProcessCritical(handle, out critical) || critical ||
                    !GetProcessTimes(handle, out start, out exit, out kernel, out user) || start <= 0) return null;
                var path = new StringBuilder(1024);
                int length = path.Capacity;
                if (!QueryFullProcessImageNameW(handle, 0, path, ref length)) return null;
                string name = Path.GetFileNameWithoutExtension(path.ToString());
                int current;
                if (!Allowed(pid, name) || GetWindowThreadProcessId(window, out current) != thread || current != pid) return null;
                return new Target(window, pid, thread, start, name);
            }
        }

        // The confirmation belongs to an immutable snapshot, not to the app
        // name or position in the sorted list. Never target new windows.
        internal static int RequestClose(AppUsage app)
        {
            if (app == null || !app.CanClose) return 0;
            var owned = Metrics.CurrentUserProcesses();
            return Deliver(app, owned, Inspect, window => PostMessageW(window, CloseMessage, IntPtr.Zero, IntPtr.Zero));
        }

        internal static int Deliver(AppUsage app, HashSet<int> owned, Func<IntPtr, Target> inspect, Func<IntPtr, bool> send)
        {
            int sent = 0;
            var visited = new HashSet<IntPtr>();
            foreach (Target original in app.Windows)
            {
                if (original == null || !owned.Contains(original.Id) || !Allowed(original.Id, original.Name) ||
                    !Names.Equals(original.Name, app.Name) || original.Created <= 0 || original.ThreadId == 0 ||
                    original.Window == IntPtr.Zero || original.Window == new IntPtr(0xffff) || !visited.Add(original.Window)) continue;
                try
                {
                    var current = inspect(original.Window);
                    if (current != null && current.Window == original.Window && current.Id == original.Id &&
                        current.Created == original.Created && current.ThreadId == original.ThreadId &&
                        Names.Equals(current.Name, original.Name) && send(original.Window)) sent++;
                }
                catch (Exception) { } // Fail closed on inspection and posting errors.
            }
            return sent; // Posted requests, not confirmation of app exit.
        }

        delegate bool WindowVisitor(IntPtr window, IntPtr data);
        [DllImport("kernel32.dll")] static extern int GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(int access, bool inherit, int id);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(SafeProcessHandle process, out long start,
            out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool IsProcessCritical(SafeProcessHandle process, out bool critical);
        [DllImport("kernel32.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
        static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, StringBuilder path, ref int length);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor, IntPtr data);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int id);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", ExactSpelling=true)] static extern int GetWindowLongW(IntPtr window, int index);
        [DllImport("user32.dll", ExactSpelling=true)] static extern int GetWindowTextLengthW(IntPtr window);
        [DllImport("user32.dll", ExactSpelling=true, CharSet=CharSet.Unicode)]
        static extern int GetClassNameW(IntPtr window, StringBuilder name, int length);
        [DllImport("user32.dll", ExactSpelling=true)] static extern bool PostMessageW(IntPtr window, uint message, IntPtr w, IntPtr l);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, uint attribute, out int value, int size);
    }
}
