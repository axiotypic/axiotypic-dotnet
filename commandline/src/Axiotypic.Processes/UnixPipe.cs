// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace Axiotypic.Processes;

/// <summary>Looks at the other end of a pipe that a program writes to, on Linux and macOS.</summary>
internal static partial class UnixPipe
{
    // POLLHUP, which has the same number on both.
    private const short HangUp = 0x10;

    /// <summary>Whether any process has the writing end open. It reads nothing, so it does not disturb a reading.</summary>
    public static bool HasWriter(StreamReader reader)
    {
        // Linux reports a hang-up without being asked. macOS does not.
        var request = new PollRequest { File = (int)((PipeStream)reader.BaseStream).SafePipeHandle.DangerousGetHandle(), Events = HangUp };

        // If the system cannot say, something may still have it open.
        return Poll(ref request, 1, timeout: 0) < 0 || (request.Returned & HangUp) is 0;
    }

    [LibraryImport("libc", EntryPoint = "poll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int Poll(ref PollRequest request, nuint count, int timeout);

    /// <summary>The system's pollfd.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PollRequest
    {
        public int File;
        public short Events;
        public short Returned;
    }
}
