// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Processes;

/// <summary>Temporary. The stop from before the fix, to compare with.</summary>
internal sealed partial class WindowsJob
{
    public bool Lists(int id) => ReadMembers()!.Contains(id);

    public bool KillAsBefore()
    {
        _ = TerminateJobObject(_handle, KilledExitCode);
        unsafe
        {
            return QueryInformationJobObject(_handle, BasicAccountingInformation, out JobAccounting information, (uint)sizeof(JobAccounting), 0) &&
                information.ActiveProcesses > 0;
        }
    }
}
