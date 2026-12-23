// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes;

/// <summary>Temporary. What a measurement needs to see of a job.</summary>
internal sealed partial class WindowsJob
{
    public (uint Total, uint Active) Account()
    {
        unsafe
        {
            return QueryInformationJobObject(_handle, BasicAccountingInformation, out var information, (uint)sizeof(JobAccounting), 0)
                ? (information.TotalProcesses, information.ActiveProcesses)
                : throw new System.ComponentModel.Win32Exception();
        }
    }

    public void Terminate() => _ = TerminateJobObject(_handle, KilledExitCode);

    public List<int> List()
    {
        for (var size = 64; ; size *= 2)
        {
            var buffer = new byte[8 + (size * nint.Size)];
            unsafe
            {
                if (QueryList(_handle, 3, buffer, (uint)buffer.Length, 0))
                {
                    var ids = MemoryMarshal.Cast<byte, nint>(buffer.AsSpan(8));
                    return [.. ids[..BitConverter.ToInt32(buffer, 4)].ToArray().Select(id => (int)id)];
                }
            }

            if (Marshal.GetLastPInvokeError() is not 234)
            {
                throw new System.ComponentModel.Win32Exception();
            }
        }
    }

    public string Limit(uint count)
    {
        var limit = new Limits { Flags = 8, ActiveProcessLimit = count };
        unsafe
        {
            return SetInformationJobObject(_handle, 2, limit, (uint)sizeof(Limits)) ? "ok" : $"error {Marshal.GetLastPInvokeError()}";
        }
    }

    public string Has(SafeProcessHandle process) =>
        IsProcessInJob(process, _handle, out var isInJob) ? $"{isInJob}" : $"error {Marshal.GetLastPInvokeError()}";

    public static HashSet<int> All()
    {
        var ids = new int[8192];
        unsafe
        {
            return EnumProcesses(ids, (uint)(ids.Length * sizeof(int)), out var size) ? [.. ids.Take((int)size / sizeof(int))] : throw new System.ComponentModel.Win32Exception();
        }
    }

    [LibraryImport("kernel32", EntryPoint = "QueryInformationJobObject", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryList(SafeJobHandle job, int kind, Span<byte> information, uint size, nint returnedSize);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetInformationJobObject(SafeJobHandle job, int kind, in Limits information, uint size);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool IsProcessInJob(SafeProcessHandle process, SafeJobHandle job, [MarshalAs(UnmanagedType.Bool)] out bool isInJob);

    [LibraryImport("kernel32", EntryPoint = "K32EnumProcesses", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool EnumProcesses(Span<int> ids, uint size, out uint returnedSize);

    /// <summary>JOBOBJECT_BASIC_LIMIT_INFORMATION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint Flags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }
}
