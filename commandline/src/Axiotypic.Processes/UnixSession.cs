// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;

namespace Axiotypic.Processes;

/// <summary>
/// The session that a program was started in, on Linux and macOS. Everything that the program starts belongs to it, even
/// after the program has ended, unless it asks for a session of its own.
/// </summary>
internal sealed partial class UnixSession
{
    private const int NoSuchProcess = 3;
    private const int KillSignal = 9;

    // Sends nothing, and says whether the process is there.
    private const int NoSignal = 0;

    private readonly int _id;

    public UnixSession(int id)
    {
        // The system takes 1, once negated, for every process there is.
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(id, 1);
        _id = id;
    }

    /// <summary>Kills what is left in the session.</summary>
    /// <param name="hasProgramEnded">Whether the program that the session was made for has ended, and .NET has collected it.</param>
    /// <returns>Whether there was anything.</returns>
    public bool Kill(bool hasProgramEnded)
    {
        // The system gives the number of a session to no new process while anything is left in it. So a process that has
        // the number after the program has ended is another program, and the session is empty.
        if (hasProgramEnded && (Kill(_id, NoSignal) is 0 || Marshal.GetLastPInvokeError() is not NoSuchProcess))
        {
            return false;
        }

        // The program leads both the session and its first process group. A negative number means the whole group.
        var isGroupEmpty = Kill(-_id, KillSignal) is not 0 && Marshal.GetLastPInvokeError() is NoSuchProcess;
        if (!OperatingSystem.IsLinux() || !Directory.Exists("/proc/self"))
        {
            return !isGroupEmpty;
        }

        // Linux also counts a process that has ended until its parent collects it, and in a container nothing may. It says
        // which ones those are. It also shows the other groups in the session, which a shell makes for its jobs.
        var members = Directory.EnumerateDirectories("/proc").Select(Member).OfType<int>().ToList();
        foreach (var member in members)
        {
            _ = Kill(member, KillSignal);
        }

        return members.Count > 0;
    }

    /// <summary>The process in a directory of /proc, if it is running and in the session.</summary>
    private int? Member(string directory)
    {
        if (!int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }

        try
        {
            // The name, in parentheses, can hold any character. The state, the parent, the group and the session follow.
            var status = File.ReadAllText(Path.Combine(directory, "stat"));
            return status[(status.LastIndexOf(')', StringComparison.Ordinal) + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries) is [not ("Z" or "X" or "x"), _, _, var session, ..] &&
                session == _id.ToString(CultureInfo.InvariantCulture)
                ? id
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It has ended since.
            return null;
        }
    }

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int Kill(int id, int signal);
}
