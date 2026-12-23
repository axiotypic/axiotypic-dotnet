// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes;

/// <summary>
/// A Windows job that holds a program and everything that it starts, even what outlives the program that started it.
/// Closing the job leaves them running.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsJob : IDisposable
{
    private const int BasicAccountingInformation = 1;
    private const int BasicProcessIdList = 3;

    private const int AccessDenied = 5;
    private const int MoreData = 234;

    // SYNCHRONIZE and PROCESS_QUERY_LIMITED_INFORMATION, the least that is needed. Windows can refuse more than that for a
    // process that has more rights than this one.
    private const uint WaitAndQuery = 0x0010_1000;

    // The code that .NET also gives a program that it kills. It is never 0, which would look like success.
    private const uint KilledExitCode = uint.MaxValue;

    private readonly SafeJobHandle _handle;

    // The processes that were in the job before the first kill.
    private List<int>? _members;

    // Those that had not ended when the job was last looked at, once nothing in it was running.
    private List<int>? _ending;

    private WindowsJob(SafeJobHandle handle)
    {
        _handle = handle;
    }

    /// <summary>Puts a program that has not run yet in a job of its own, or returns null if Windows refuses.</summary>
    public static WindowsJob? TryCreate(SafeProcessHandle process)
    {
        SafeJobHandle handle;
        unsafe
        {
            // Two null pointers: the default security and no name.
            handle = CreateJobObject(0, 0);
        }

        if (!handle.IsInvalid && AssignProcessToJobObject(handle, process))
        {
            return new WindowsJob(handle);
        }

        handle.Dispose();
        return null;
    }

    // Temporary. The part of the wait to leave out.
    internal static string? Skip { get; set; } = Environment.GetEnvironmentVariable("AXIOTYPIC_SKIP");

    // Temporary.
    internal static System.Collections.Concurrent.ConcurrentQueue<(int Count, double Milliseconds)> Times { get; } = new();

    /// <summary>Kills what is left in the job.</summary>
    /// <returns>Whether anything has not ended yet, or may not have. Until it has, Windows can keep its files open.</returns>
    public bool Kill()
    {
        // Before the kill, because Windows leaves out what has been killed.
        _members ??= ReadMembers();
        _ = TerminateJobObject(_handle, KilledExitCode);
        unsafe
        {
            // The size is that of the structure. Windows writes no size back to a null pointer.
            if (!QueryInformationJobObject(_handle, BasicAccountingInformation, out JobAccounting information, (uint)sizeof(JobAccounting), 0) ||
                information.ActiveProcesses > 0)
            {
                return true;
            }
        }

        // The kill takes a process out of the job's count and list at once, before the process has ended. If a job inside this
        // one was killed just before, its processes were not in the list above either. So look for what belongs to the job
        // among all the processes that there are. Nothing in the job can start another now. Without an answer from Windows,
        // the job is not known to be empty.
        if ((Skip is "list" && _ending is { } ? _ending : ReadAll()) is not { } all)
        {
            return true;
        }

        var isFirst = _ending is null;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        _ending = all.FindAll(id => _ending?.Contains(id) is not false && IsEnding(id));
        if (isFirst)
        {
            Times.Enqueue((all.Count, watch.Elapsed.TotalMilliseconds));
        }

        return _ending.Count > 0;
    }

    /// <summary>Whether the job has a program other than the one with this number, or Windows did not say.</summary>
    public bool HasOther(int program) => ReadMembers()?.Exists(id => id != program) is not false;

    public void Dispose() => _handle.Dispose();

    /// <summary>Whether a process that Windows still lists belongs to the job, and has not ended.</summary>
    private bool IsEnding(int id)
    {
        using var process = OpenProcess(WaitAndQuery, inheritHandle: false, id);
        // Without a handle, only the list from before the kill can say that a process is not in the job. That it is refused does
        // not show that it is running, because its number lasts for as long as any program has a handle to it. But Windows
        // no longer lists it then.
        return Skip is "others" && _members?.Contains(id) is false ? false : process.IsInvalid
            ? Skip is not "denied" && Marshal.GetLastPInvokeError() is AccessDenied && _members?.Contains(id) is not false
            : IsProcessInJob(process, _handle, out var isInJob) && isInJob && !process.TryWaitForExit(TimeSpan.Zero, out _);
    }

    /// <summary>
    /// The numbers of the processes that are running in the job, and in any job inside it, or null if Windows does not say.
    /// </summary>
    private List<int>? ReadMembers()
    {
        // Two counts of 32 bits, and then the numbers, each as wide as a pointer.
        const int Header = 2 * sizeof(uint);
        // Most programs start nothing.
        for (var capacity = 1; ; capacity *= 2)
        {
            var buffer = new byte[Header + (capacity * nint.Size)];
            bool isRead;
            unsafe
            {
                isRead = QueryInformationJobObject(_handle, BasicProcessIdList, buffer, (uint)buffer.Length, 0);
            }

            // If they do not all fit, Windows fails or gives the full count with the numbers that do.
            if (isRead && BitConverter.ToInt32(buffer, 0) <= capacity)
            {
                // A process number has 32 bits, and Windows puts the low ones first.
                return [.. Enumerable.Range(0, BitConverter.ToInt32(buffer, sizeof(uint)))
                    .Select(index => BitConverter.ToInt32(buffer, Header + (index * nint.Size)))];
            }

            if (!isRead && Marshal.GetLastPInvokeError() is not MoreData)
            {
                return null;
            }
        }
    }

    /// <summary>The numbers of all the processes that there are, or null if Windows does not say.</summary>
    private static List<int>? ReadAll()
    {
        for (var capacity = 128; ; capacity *= 2)
        {
            var ids = new int[capacity];
            uint size;
            unsafe
            {
                if (!EnumProcesses(ids, (uint)(capacity * sizeof(int)), out size))
                {
                    return null;
                }
            }

            // Windows does not say how many there are. If it filled the array, there may be more.
            var count = (int)(size / sizeof(int));
            if (count < capacity)
            {
                // 0 is not a process that can be opened.
                return [.. ids.Take(count).Where(id => id > 0)];
            }
        }
    }

    [LibraryImport("kernel32", EntryPoint = "CreateJobObjectW", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static unsafe partial SafeJobHandle CreateJobObject(nint attributes, nint name);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool AssignProcessToJobObject(SafeJobHandle job, SafeProcessHandle process);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool TerminateJobObject(SafeJobHandle job, uint exitCode);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryInformationJobObject(SafeJobHandle job, int kind, out JobAccounting information, uint size, nint returnedSize);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryInformationJobObject(SafeJobHandle job, int kind, Span<byte> information, uint size, nint returnedSize);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool IsProcessInJob(SafeProcessHandle process, SafeJobHandle job, [MarshalAs(UnmanagedType.Bool)] out bool isInJob);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int id);

    [LibraryImport("kernel32", EntryPoint = "K32EnumProcesses", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool EnumProcesses(Span<int> ids, uint size, out uint returnedSize);

    /// <summary>JOBOBJECT_BASIC_ACCOUNTING_INFORMATION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct JobAccounting
    {
        public readonly long TotalUserTime;
        public readonly long TotalKernelTime;
        public readonly long ThisPeriodTotalUserTime;
        public readonly long ThisPeriodTotalKernelTime;
        public readonly uint TotalPageFaultCount;
        public readonly uint TotalProcesses;
        public readonly uint ActiveProcesses;
        public readonly uint TotalTerminatedProcesses;
    }

    private sealed partial class SafeJobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeJobHandle()
            : base(ownsHandle: true)
        {
        }

        protected override bool ReleaseHandle()
        {
            unsafe
            {
                // SafeHandle calls this once, after the last use.
                return CloseHandle(handle);
            }
        }

        [LibraryImport("kernel32")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static unsafe partial bool CloseHandle(nint handle);
    }
}
