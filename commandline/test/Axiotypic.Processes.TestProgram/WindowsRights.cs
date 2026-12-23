// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using Microsoft.Win32.SafeHandles;

/// <summary>Gives up rights, so that there is a program that another one may not open.</summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsRights
{
    private const uint AdjustPrivileges = 0x20;

    /// <summary>Lets no other program open this one.</summary>
    public static void DenyOthers()
    {
        using var self = Process.GetCurrentProcess();
        new Permissions(self.SafeHandle).RemoveAll(self.SafeHandle);
    }

    /// <summary>
    /// Turns off the privileges of this program and of what it starts. One of them lets an administrator open any program,
    /// and .NET turns it on when it first opens one.
    /// </summary>
    public static void GiveUpPrivileges()
    {
        // This opens one, so .NET does not turn the privilege on again later.
        using var self = Process.GetCurrentProcess();
        if (!OpenProcessToken(self.SafeHandle, AdjustPrivileges, out var token))
        {
            throw new Win32Exception();
        }

        using (token)
        {
            unsafe
            {
                // The null pointers are for a list of privileges, which turning off all of them does not need.
                if (!AdjustTokenPrivileges(token, disableAll: true, 0, 0, 0, 0))
                {
                    throw new Win32Exception();
                }
            }
        }
    }

    [LibraryImport("advapi32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

    [LibraryImport("advapi32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool AdjustTokenPrivileges(
        SafeAccessTokenHandle token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, nint state, uint size, nint previousState, nint returnedSize);

    private sealed class Permissions(SafeHandle process) : ObjectSecurity<int>(isContainer: false, ResourceType.KernelObject, process, AccessControlSections.Access)
    {
        public void RemoveAll(SafeHandle process)
        {
            // A list with nothing in it, which allows nobody anything.
            SetSecurityDescriptorSddlForm("D:P", AccessControlSections.Access);
            Persist(process);
        }
    }
}
