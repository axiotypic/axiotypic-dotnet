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

    // The code that .NET also gives a program that it kills. It is never 0, which would look like success.
    private const uint KilledExitCode = uint.MaxValue;

    private readonly SafeJobHandle _handle;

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

    /// <summary>Kills what is left in the job.</summary>
    /// <returns>Whether there was anything, or Windows did not say.</returns>
    public bool Kill()
    {
        _ = TerminateJobObject(_handle, KilledExitCode);
        unsafe
        {
            // The size is that of the structure. Windows writes no size back to a null pointer.
            return !QueryInformationJobObject(_handle, BasicAccountingInformation, out JobAccounting information, (uint)sizeof(JobAccounting), 0) ||
                information.ActiveProcesses > 0;
        }
    }

    /// <summary>Whether the job has a program other than the one with this number, or Windows did not say.</summary>
    public bool HasOther(int program)
    {
        unsafe
        {
            // There is room for one number. Windows fails or gives the full count if there are more.
            return !QueryInformationJobObject(_handle, BasicProcessIdList, out JobProcessIds information, (uint)sizeof(JobProcessIds), 0) ||
                information.AssignedProcesses > 1 ||
                (information.ListedProcesses is 1 && information.FirstId != (nuint)program);
        }
    }

    public void Dispose() => _handle.Dispose();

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
    private static unsafe partial bool QueryInformationJobObject(SafeJobHandle job, int kind, out JobProcessIds information, uint size, nint returnedSize);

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

    /// <summary>JOBOBJECT_BASIC_PROCESS_ID_LIST.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct JobProcessIds
    {
        public readonly uint AssignedProcesses;
        public readonly uint ListedProcesses;
        public readonly nuint FirstId;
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
