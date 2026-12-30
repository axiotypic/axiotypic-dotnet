// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

/// <summary>Sends Ctrl+C to every program in the terminal of this one.</summary>
internal static partial class Interrupt
{
    private const int InterruptSignal = 2;

    /// <summary>A process on Windows can inherit that Ctrl+C is off. This turns it on for this one and what it starts.</summary>
    public static void TurnOn()
    {
        if (OperatingSystem.IsWindows() && !SetConsoleCtrlHandler(0, false))
        {
            throw new InvalidOperationException("Could not turn Ctrl+C on.");
        }
    }

    public static void Press()
    {
        // In both calls, 0 is for all: each process in this one's group, or on its console.
        if (OperatingSystem.IsWindows() ? !GenerateConsoleCtrlEvent(0, 0) : Kill(0, InterruptSignal) is not 0)
        {
            throw new InvalidOperationException("Could not send Ctrl+C.");
        }
    }

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int Kill(int id, int signal);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool SetConsoleCtrlHandler(nint handler, [MarshalAs(UnmanagedType.Bool)] bool add);

    [LibraryImport("kernel32", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static safe partial bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroup);
}
