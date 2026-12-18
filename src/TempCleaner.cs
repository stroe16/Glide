using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Glide
{
    internal sealed class CleanupResult
    {
        internal int Count;
        internal long Bytes;
        internal int Skipped;
        internal bool Limited;
        internal string Error;
    }

    internal static class TempCleaner
    {
        const int MaxFiles = 100;
        const long MaxBytes = 256L * 1024 * 1024;
        const uint OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000;
        const uint ReadAttributes = 0x80, ReadData = 1, OpenExisting = 3;
        const FileAttributes UnsafeFile = FileAttributes.Directory | FileAttributes.ReparsePoint |
            FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReadOnly |
            FileAttributes.Device | FileAttributes.Offline | FileAttributes.Encrypted;

        internal static CleanupResult Run(bool apply)
        {
            if (!apply || Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
                return RunForUser(apply);

            // The Windows Shell requires a single-threaded apartment.
            CleanupResult result = null;
            Thread worker = new Thread(delegate() { result = RunForUser(true); });
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
            worker.Join();
            return result;
        }

        static CleanupResult RunForUser(bool apply)
        {
            try
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string temp = Path.Combine(local, "Temp");
                if (!String.IsNullOrEmpty(profile) && Same(Path.Combine(profile, @"AppData\Local"), local)
                    && Same(temp, Path.GetTempPath().TrimEnd('\\')))
                    return Scan(temp, apply ? new Recycler(Recycle) : null);
            }
            catch (Exception) { }
            return new CleanupResult { Error = "Could not verify the local Temp folder." };
        }

        static bool Same(string a, string b)
        {
            return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        internal delegate bool Recycler(string path, Func<bool> stillSafe);

        // The only production caller supplies the verified current-user path above.
        // Tests can supply an isolated directory and a simulated recycler.
        internal static CleanupResult Scan(string folder, Recycler recycle)
        {
            CleanupResult result = new CleanupResult();
            try
            {
                if (folder.Length < 4 || folder[1] != ':' || folder[2] != '\\' ||
                    !Same(Path.GetFullPath(folder), folder) ||
                    new DriveInfo(Path.GetPathRoot(folder)).DriveType != DriveType.Fixed)
                    throw new IOException();

                // Deny renames of the directory and verify the actual target to catch redirections.
                using (SafeFileHandle dir = CreateFile(folder, ReadAttributes, FileShare.ReadWrite,
                    IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero))
                {
                    FileInfoNative info;
                    if (!MatchesPath(dir, folder) || !GetFileInformationByHandle(dir, out info) ||
                        (info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                        throw new IOException();

                    DateTime threshold = DateTime.UtcNow.AddDays(-14);
                    long cutoff = threshold.ToFileTimeUtc();
                    Stopwatch clock = Stopwatch.StartNew();
                    int examined = 0, attempted = 0;
                    foreach (FileSystemInfo entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                    {
                        if (++examined > 10000 || attempted >= MaxFiles || clock.ElapsedMilliseconds >= 5000)
                        {
                            result.Limited = true;
                            break;
                        }
                        // Screen cached directory metadata before opening any candidate.
                        if (!entry.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                            entry.CreationTimeUtc > threshold || entry.LastWriteTimeUtc > threshold ||
                            entry.LastAccessTimeUtc > threshold) continue;
                        string path = entry.FullName;
                        if ((entry.Attributes & UnsafeFile) != 0 ||
                            path.Length >= 260 || path.IndexOf(':', 2) >= 0 ||
                            !Same(Path.GetDirectoryName(path), folder))
                        {
                            result.Skipped++;
                            continue;
                        }

                        // Keep this handle open to exclude active readers/writers. The Shell needs
                        // delete sharing to move a file to the Recycle Bin on the same volume.
                        using (SafeFileHandle file = OpenCandidate(path))
                        {
                            FileInfoNative before;
                            if (file.IsInvalid || !GetFileInformationByHandle(file, out before))
                            {
                                result.Skipped++;
                                continue;
                            }
                            if (before.Created > cutoff || before.Modified > cutoff || before.Accessed > cutoff)
                                continue;
                            if (!Eligible(before) || !MatchesPath(file, path))
                            {
                                result.Skipped++;
                                continue;
                            }
                            if (before.SizeLow > MaxBytes - result.Bytes)
                            {
                                result.Limited = true;
                                continue;
                            }
                            attempted++;
                            if (recycle != null && !recycle(path, delegate { return Unchanged(path, before); }))
                            {
                                result.Skipped++;
                                continue;
                            }
                            result.Count++;
                            result.Bytes += before.SizeLow;
                        }
                    }
                }
            }
            catch (Exception)
            {
                result.Error = "The local Temp scan could not finish.";
            }
            return result;
        }

        static bool Eligible(FileInfoNative info)
        {
            return (info.Attributes & UnsafeFile) == 0 && info.Links == 1 &&
                info.Created > 0 && info.Modified > 0 && info.SizeHigh == 0;
        }

        static SafeFileHandle OpenCandidate(string path)
        {
            return CreateFile(path, ReadAttributes | ReadData, FileShare.Delete,
                IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
        }

        static bool Unchanged(string path, FileInfoNative before)
        {
            // Revalidate the directory entry at the Shell's last pre-operation callback.
            using (SafeFileHandle check = CreateFile(path, ReadAttributes, FileShare.Read | FileShare.Delete,
                IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
            {
                FileInfoNative now;
                return MatchesPath(check, path) && GetFileInformationByHandle(check, out now) &&
                    Eligible(now) && now.Volume == before.Volume && now.IndexLow == before.IndexLow &&
                    now.IndexHigh == before.IndexHigh && now.Modified == before.Modified &&
                    now.Created == before.Created && now.SizeLow == before.SizeLow;
            }
        }

        static bool MatchesPath(SafeFileHandle handle, string path)
        {
            if (handle.IsInvalid) return false;
            StringBuilder name = new StringBuilder(512);
            uint size = GetFinalPathNameByHandle(handle, name, (uint)name.Capacity, 0);
            return size > 0 && size < name.Capacity && Same(name.ToString(), @"\\?\" + path);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct FileInfoNative
        {
            internal FileAttributes Attributes;
            internal long Created, Accessed, Modified;
            internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFile(string path, uint access, FileShare sharing, IntPtr security,
            uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint size, uint flags);

        [DllImport("kernel32.dll")]
        static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoNative info);

        static bool Recycle(string path, Func<bool> stillSafe)
        {
            const uint Silent = 0x4, NoConfirmation = 0x10, NoErrorUI = 0x400, NoRecursion = 0x1000,
                NoConnectedElements = 0x2000, WarnBeforeDestroy = 0x4000, RecycleOnDelete = 0x80000;
            Guid itemId = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
            Guid operationId = new Guid("3ad05575-8857-4850-9277-11b85bdb8e09");
            IntPtr item = IntPtr.Zero;
            IFileOperation operation = null;
            try
            {
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref itemId, out item) < 0 ||
                    item == IntPtr.Zero) return false;
                operation = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(operationId));
                operation.SetOperationFlags(Silent | NoConfirmation | NoErrorUI | NoRecursion |
                    NoConnectedElements | WarnBeforeDestroy | RecycleOnDelete);
                RecycleGuard guard = new RecycleGuard(stillSafe);
                operation.DeleteItem(item, guard);
                operation.PerformOperations();
                return guard.Recycled;
            }
            catch (COMException) { return false; }
            finally
            {
                if (operation != null) Marshal.ReleaseComObject(operation);
                if (item != IntPtr.Zero) Marshal.Release(item);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IntPtr item);

        // Unused entries preserve the Windows SDK IFileOperation vtable order.
        [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise();
            void Unadvise();
            void SetOperationFlags(uint flags);
            void SetProgressMessage();
            void SetProgressDialog();
            void SetProperties();
            void SetOwnerWindow();
            void ApplyPropertiesToItem();
            void ApplyPropertiesToItems();
            void RenameItem();
            void RenameItems();
            void MoveItem();
            void MoveItems();
            void CopyItem();
            void CopyItems();
            void DeleteItem(IntPtr item, [MarshalAs(UnmanagedType.Interface)] IRecycleProgress guard);
            void DeleteItems();
            void NewItem();
            void PerformOperations();
        }
    }

    [ComVisible(true), Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IRecycleProgress
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int hr);
        [PreserveSig] int PreRenameItem(uint flags, IntPtr item, IntPtr name);
        [PreserveSig] int PostRenameItem(uint flags, IntPtr item, IntPtr name, int hr, IntPtr dest);
        [PreserveSig] int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
        [PreserveSig] int PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int hr, IntPtr dest);
        [PreserveSig] int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name);
        [PreserveSig] int PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int hr, IntPtr dest);
        [PreserveSig] int PreDeleteItem(uint flags, IntPtr item);
        [PreserveSig] int PostDeleteItem(uint flags, IntPtr item, int hr, IntPtr dest);
        [PreserveSig] int PreNewItem(uint flags, IntPtr folder, IntPtr name);
        [PreserveSig] int PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int hr, IntPtr dest);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class RecycleGuard : IRecycleProgress
    {
        readonly Func<bool> stillSafe;
        internal bool Recycled;
        internal RecycleGuard(Func<bool> stillSafe) { this.stillSafe = stillSafe; }
        const int Abort = unchecked((int)0x80004004);

        public int PreDeleteItem(uint flags, IntPtr item)
        {
            const uint DeleteRecycleIfPossible = 0x80;
            try { return (flags & DeleteRecycleIfPossible) != 0 && stillSafe() ? 0 : Abort; }
            catch (Exception) { return Abort; }
        }
        public int PostDeleteItem(uint flags, IntPtr item, int hr, IntPtr dest)
        {
            Recycled = hr >= 0 && dest != IntPtr.Zero;
            return 0;
        }
        public int StartOperations() { return 0; }
        public int FinishOperations(int hr) { return 0; }
        public int PreRenameItem(uint f, IntPtr i, IntPtr n) { return Abort; }
        public int PostRenameItem(uint f, IntPtr i, IntPtr n, int h, IntPtr d) { return 0; }
        public int PreMoveItem(uint f, IntPtr i, IntPtr p, IntPtr n) { return Abort; }
        public int PostMoveItem(uint f, IntPtr i, IntPtr p, IntPtr n, int h, IntPtr d) { return 0; }
        public int PreCopyItem(uint f, IntPtr i, IntPtr p, IntPtr n) { return Abort; }
        public int PostCopyItem(uint f, IntPtr i, IntPtr p, IntPtr n, int h, IntPtr d) { return 0; }
        public int PreNewItem(uint f, IntPtr p, IntPtr n) { return Abort; }
        public int PostNewItem(uint f, IntPtr p, IntPtr n, IntPtr t, uint a, int h, IntPtr d) { return 0; }
        public int UpdateProgress(uint total, uint done) { return 0; }
        public int ResetTimer() { return 0; }
        public int PauseTimer() { return 0; }
        public int ResumeTimer() { return 0; }
    }
}
