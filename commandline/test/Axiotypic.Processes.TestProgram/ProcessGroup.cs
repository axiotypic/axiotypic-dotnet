// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

/// <summary>Moves this program to another process group on Linux and macOS.</summary>
internal static partial class ProcessGroup
{
    /// <summary>Joins a group in the same session.</summary>
    public static void Join(int group)
    {
        if (SetGroup(0, group) is not 0)
        {
            throw new InvalidOperationException($"Could not join process group {group}: error {Marshal.GetLastPInvokeError()}.");
        }
    }

    [LibraryImport("libc", EntryPoint = "setpgid", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int SetGroup(int id, int group);
}
