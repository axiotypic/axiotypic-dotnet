// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.Processes;

/// <summary>Sends signals to processes by number, on Linux and macOS.</summary>
internal static partial class UnixSignal
{
    /// <summary>Sends nothing, and says whether the process is there.</summary>
    public const int None = 0;

    public const int Kill = 9;

    /// <summary>Asks a process to end. It can clean up first, or do nothing.</summary>
    public const int Terminate = 15;

    /// <summary>The system's own number for the error that there is no such process.</summary>
    public const int NoSuchProcess = 3;

    /// <summary>Whether the last signal failed for another reason than that there is no such process.</summary>
    public static bool IsRefused => Marshal.GetLastPInvokeError() is not NoSuchProcess;

    /// <summary>Sends a signal, and says whether there is such a process or, for a negative number, such a group.</summary>
    public static bool IsThere(int id, int signal) => Send(id, signal) || IsRefused;

    /// <summary>Sends a signal, and says whether that worked. If not, <see cref="IsRefused"/> says more.</summary>
    public static bool Send(int id, int signal) => SendCore(id, signal) is 0;

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int SendCore(int id, int signal);
}
