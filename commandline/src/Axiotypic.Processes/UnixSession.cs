// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Axiotypic.Processes;

/// <summary>
/// The session that a program was started in, on Linux and macOS. Everything that the program starts belongs to it, even
/// after the program has ended, unless it asks for a session of its own.
/// </summary>
internal sealed partial class UnixSession
{
    private readonly int _id;

    public UnixSession(int id)
    {
        // The system takes 1, once negated, for every process there is.
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(id, 1);
        _id = id;
    }

    /// <summary>Whether the system shows which processes there are. Linux does not without /proc.</summary>
    private static bool CanList => !OperatingSystem.IsLinux() || Directory.Exists("/proc/self");

    /// <summary>
    /// Whether a program that .NET has not collected yet is running. .NET says that one has ended only a little after it has.
    /// </summary>
    /// <param name="id">The number of the program.</param>
    /// <param name="isLinux">As in <see cref="KillMembers"/>.</param>
    public static bool IsRunning(int id, bool isLinux) =>
        // As in IsMember, macOS does not find one that has ended.
        isLinux ? LinuxProcess.Find(id) is { IsRunning: true } : GetSession(id) >= 0;

    /// <summary>The number of the process group that a process is in, if everything in the group belongs to the run.</summary>
    /// <param name="id">The number of a process below the program, or of the program itself.</param>
    /// <returns>
    /// The number, or <see langword="null"/> if the process is in this program's own session, as in the terminal. Its group can
    /// then have this program in it. The program, or something below it, has made any other session.
    /// </returns>
    public static int? FindOwnGroup(int id)
    {
        var session = GetSession(id);
        // The system takes 1, once negated, for every process there is. It says 0 for a session that it does not show.
        return session > 1 && session != GetSession(0) && GetGroup(id) is > 1 and var group ? group : null;
    }

    /// <summary>Asks each process in the session to end, once.</summary>
    /// <param name="hasProgramEnded">As in <see cref="Kill(bool)"/>.</param>
    /// <param name="isLinux">As in <see cref="KillMembers"/>.</param>
    /// <param name="asked">The process groups that have been asked already, or null if none has.</param>
    /// <returns>Whether there was anything else to ask.</returns>
    public bool Ask(bool hasProgramEnded, bool isLinux, HashSet<int>? asked = null)
    {
        // As in Kill, the number is then that of another program.
        if (hasProgramEnded && IsNumberInUse())
        {
            return false;
        }

        asked ??= [];
        var hasAny = asked.Add(_id) && UnixSignal.IsThere(-_id, UnixSignal.Terminate);
        if (!CanList)
        {
            return hasAny;
        }

        try
        {
            foreach (var id in ProcessIds(isLinux).Where(id => !asked.Contains(GetGroup(id))))
            {
                hasAny |= Signal(id, UnixSignal.Terminate, hasProgramEnded, isLinux);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // As in Kill. What was not asked is killed later.
            return true;
        }

        return hasAny;
    }

    /// <summary>Kills what is left in the session.</summary>
    /// <param name="hasProgramEnded">Whether the program that the session was made for has ended, and .NET has collected it.</param>
    /// <returns>Whether there was anything, or this program could not look.</returns>
    public bool Kill(bool hasProgramEnded)
    {
        // The system gives the number of a session to no new process while anything is left in it. So a process that has
        // the number after the program has ended is another program, and the session is empty.
        if (hasProgramEnded && IsNumberInUse())
        {
            return false;
        }

        // The program leads both the session and its first process group. A negative number means the whole group.
        var isGroupLeft = UnixSignal.IsThere(-_id, UnixSignal.Kill);

        // A shell gives each of its jobs a group of its own, so look for the rest of the session too.
        if (!CanList)
        {
            return isGroupLeft;
        }

        try
        {
            return KillMembers(hasProgramEnded, OperatingSystem.IsLinux());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Inspection can fail if /proc is restricted or this program has too many files open. Retry until the limit.
            return true;
        }
    }

    /// <summary>Whether anything but the program that the session was made for is running in it, or this program could not look.</summary>
    /// <param name="hasProgramEnded">As in <see cref="Kill(bool)"/>.</param>
    /// <param name="isLinux">As in <see cref="KillMembers"/>.</param>
    public bool HasOther(bool hasProgramEnded, bool isLinux)
    {
        // As in Kill, the number is then that of another program.
        if (hasProgramEnded && IsNumberInUse())
        {
            return false;
        }

        if (!CanList)
        {
            // This counts the program too, until it has ended.
            return UnixSignal.IsThere(-_id, UnixSignal.None);
        }

        try
        {
            return ProcessIds(isLinux).Exists(id => id != _id && IsMember(id, isLinux));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // As in Kill.
            return true;
        }
    }

    /// <summary>Kills each process in the session, whatever its group.</summary>
    /// <param name="hasProgramEnded">As in <see cref="Kill(bool)"/>.</param>
    /// <param name="isLinux">Whether to use what only Linux has. A test on Linux can also try what macOS runs.</param>
    /// <returns>Whether there was any.</returns>
    internal bool KillMembers(bool hasProgramEnded, bool isLinux)
    {
        var hasAny = false;
        foreach (var id in ProcessIds(isLinux))
        {
            hasAny |= Signal(id, UnixSignal.Kill, hasProgramEnded, isLinux);
        }

        return hasAny;
    }

    private static List<int> ProcessIds(bool isLinux)
    {
        if (isLinux)
        {
            return [.. LinuxProcess.Ids()];
        }

        List<int> ids = [];
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                // macOS lists the kernel as 0. The calls below take that for this program, or for all of its group.
                if (process.Id > 0)
                {
                    ids.Add(process.Id);
                }
            }
        }

        return ids;
    }

    /// <summary>Sends a signal to a process if it is in the session, and says whether it is.</summary>
    private bool Signal(int id, int signal, bool hasProgramEnded, bool isLinux) =>
        isLinux ? SignalOnLinux(id, signal, hasProgramEnded) : SignalElsewhere(id, signal, hasProgramEnded);

    private bool SignalOnLinux(int id, int signal, bool hasProgramEnded)
    {
        if (!IsMember(id, isLinux: true))
        {
            return false;
        }

        // The process can end now, and its number can go to another one. The handle stays with the process that it was
        // opened for, so look at the session again once there is a handle, and signal through that.
        using var handle = LinuxProcess.Open(id, out _);
        if (!IsMember(id, isLinux: true) || (hasProgramEnded && IsNumberInUse()))
        {
            return false;
        }

        // Linux before 5.3 has no such handle. The process is then left alone, and the run says that it may be running.
        if (!handle.IsInvalid)
        {
            _ = LinuxProcess.Signal(handle, signal);
        }

        return true;
    }

    // macOS has no such handle, so the signal follows at once after the look at the session.
    private bool SignalElsewhere(int id, int signal, bool hasProgramEnded)
    {
        if (!IsMember(id, isLinux: false) || (hasProgramEnded && IsNumberInUse()))
        {
            return false;
        }

        _ = UnixSignal.Send(id, signal);
        return true;
    }

    private bool IsNumberInUse() => UnixSignal.IsThere(_id, UnixSignal.None);

    /// <summary>Whether a process is running and in the session.</summary>
    private bool IsMember(int id, bool isLinux)
    {
        if (!isLinux)
        {
            // On macOS, this does not find a process that has ended, even if the parent has not collected it.
            return GetSession(id) == _id;
        }

        return LinuxProcess.Find(id) is { IsRunning: true } process && process.Session == _id;
    }

    [LibraryImport("libc", EntryPoint = "getsid", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int GetSession(int id);

    [LibraryImport("libc", EntryPoint = "getpgid", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int GetGroup(int id);
}
