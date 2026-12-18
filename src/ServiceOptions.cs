using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Glide
{
    internal static class ServiceOptions
    {
        const string Key = "service.maps", Label = "Downloaded Maps Manager";
        const string Automatic = "auto", Delayed = "delayed-auto", Manual = "demand";

        public static IEnumerable<Setting> All()
        {
            // Keep the entry available for Undo even when it is already set to Manual.
            yield return Maps(ReadMaps, RunSc);
        }

        internal static Setting Maps(Func<string> read, Func<ProcessStartInfo, int> run)
        {
            return new Setting {
                Key = Key, Label = Label, Goal = Manual, Read = read,
                Write = (expected, value) => {
                    // Neither the service name nor any command text comes from backup data.
                    string args;
                    if ((expected == Automatic || expected == Delayed) && value == Manual)
                        args = "config MapsBroker start= demand";
                    else if (expected == Manual && value == Automatic)
                        args = "config MapsBroker start= auto";
                    else if (expected == Manual && value == Delayed)
                        args = "config MapsBroker start= delayed-auto";
                    else throw SystemOptions.Conflict();

                    string system = Environment.SystemDirectory;
                    var command = new ProcessStartInfo(Path.Combine(system, "sc.exe"), args) {
                        WorkingDirectory = system, Verb = "runas", UseShellExecute = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    if (read() != expected) throw SystemOptions.Conflict();
                    int code;
                    try { code = run(command); }
                    catch (Win32Exception ex)
                    {
                        if (ex.NativeErrorCode != 1223) throw;
                        throw new InvalidOperationException("Administrator approval was canceled.");
                    }
                    if (code != 0) throw new Win32Exception(code);
                    if (read() != value) throw new InvalidOperationException("Windows could not verify the service startup type.");
                }
            };
        }

        static int RunSc(ProcessStartInfo command)
        {
            using (Process process = Process.Start(command))
            {
                if (process == null) throw new InvalidOperationException("Windows could not open Service Control.");
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        public static string Detail(Setting s)
        {
            if (s.Error != null) return s.Error;
            if (s.Before == Manual) return "Already set to Manual. Apps can start it when needed.";
            if (!s.Ready) return "Service unavailable.";
            return "Switch from " + ModeName(s.Before) + " to Manual for all users. Apps can start it on demand. Requires administrator approval.";
        }

        public static string Describe(string key, string before, string after)
        {
            return (key == Key ? Label : "Windows service") + "   ·   " +
                ModeName(before) + " → " + ModeName(after);
        }

        static string ModeName(string mode)
        {
            if (mode == Automatic) return "Automatic";
            if (mode == Delayed) return "Automatic (delayed)";
            if (mode == Manual) return "Manual";
            return "Unknown";
        }

        internal static string Mode(uint type, uint start, uint severity, bool delayed, uint status, bool dependents)
        {
            const uint OwnProcess = 0x10, SharedProcess = 0x20, NormalError = 1, Stopped = 1;
            if ((type != OwnProcess && type != SharedProcess) || severity > NormalError)
                throw new InvalidOperationException("Keeping a custom service configuration.");
            if (status != Stopped)
                throw new InvalidOperationException("The service is active. Try again after it stops on its own.");
            if (dependents)
                throw new InvalidOperationException("Other services depend on this service.");
            if (start == 3) return Manual; // Windows ignores the delayed flag for on-demand services.
            if (start == 2) return delayed ? Delayed : Automatic;
            throw new InvalidOperationException("Keeping the current service startup type.");
        }

        static string ReadMaps()
        {
            const uint Connect = 1, QueryConfig = 1, QueryStatus = 4, EnumerateDependents = 8;
            const uint DelayedInfo = 3, AllStates = 3;
            IntPtr manager = OpenSCManager(null, null, Connect);
            if (manager == IntPtr.Zero) throw new Win32Exception();
            IntPtr service = IntPtr.Zero;
            try
            {
                service = OpenService(manager, "MapsBroker", QueryConfig | QueryStatus | EnumerateDependents);
                if (service == IntPtr.Zero) throw new Win32Exception();

                // QUERY_SERVICE_CONFIG starts with three DWORDs. The SDK caps its buffer at 8 KiB.
                uint needed, delayed = 0, count;
                byte[] buffer = new byte[8192];
                if (!QueryServiceConfig(service, buffer, (uint)buffer.Length, out needed)) throw new Win32Exception();
                uint type = BitConverter.ToUInt32(buffer, 0), start = BitConverter.ToUInt32(buffer, 4);
                uint severity = BitConverter.ToUInt32(buffer, 8);
                if (start == 2 && !QueryServiceConfig2(service, DelayedInfo, out delayed, sizeof(uint), out needed))
                    throw new Win32Exception();

                // A zero-size probe detects both running and stopped dependents without listing them.
                bool enumerated = EnumDependentServices(service, AllStates, IntPtr.Zero, 0, out needed, out count);
                if (!enumerated && Marshal.GetLastWin32Error() != 234) throw new Win32Exception();
                if (!QueryServiceStatus(service, buffer)) throw new Win32Exception();
                uint status = BitConverter.ToUInt32(buffer, 4); // SERVICE_STATUS.dwCurrentState
                return Mode(type, start, severity, delayed != 0, status, !enumerated || count != 0);
            }
            finally
            {
                if (service != IntPtr.Zero) CloseServiceHandle(service);
                CloseServiceHandle(manager);
            }
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenSCManager(string machine, string database, uint access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr OpenService(IntPtr manager, string name, uint access);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryServiceConfig(IntPtr service, [Out] byte[] data, uint length, out uint needed);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryServiceConfig2(IntPtr service, uint level, out uint value, uint length, out uint needed);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool EnumDependentServices(IntPtr service, uint states, IntPtr data, uint length, out uint needed, out uint count);
        [DllImport("advapi32.dll", SetLastError = true)]
        static extern bool QueryServiceStatus(IntPtr service, [Out] byte[] status);
        [DllImport("advapi32.dll")]
        static extern bool CloseServiceHandle(IntPtr handle);
    }
}
