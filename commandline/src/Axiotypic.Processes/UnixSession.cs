// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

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

    // pidfd_open and pidfd_send_signal, which have the same numbers on every processor that .NET runs on.
    private const int OpenProcess = 434;
    private const int SignalProcess = 424;

    private readonly int _id;

    public UnixSession(int id)
    {
        // The system takes 1, once negated, for every process there is.
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(id, 1);
        _id = id;
    }

    /// <summary>Whether the system shows which processes there are. Linux does not without /proc.</summary>
    private static bool CanList => !OperatingSystem.IsLinux() || Directory.Exists("/proc/self");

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
        var isGroupLeft = IsThere(-_id, KillSignal);

        // A shell gives each of its jobs a group of its own, so look for the rest of the session too.
        if (!CanList)
        {
            return isGroupLeft;
        }

        try
        {
            return KillMembers(hasProgramEnded, OperatingSystem.IsLinux());
        }
        catch (IOException)
        {
            // A look through /proc opens files, and this program can have too many open. It may have fewer next time.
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
            return IsThere(-_id, NoSignal);
        }

        try
        {
            return ProcessIds(isLinux).Exists(id => id != _id && IsMember(id, isLinux));
        }
        catch (IOException)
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
            hasAny |= isLinux ? KillOnLinux(id, hasProgramEnded) : KillElsewhere(id, hasProgramEnded);
        }

        return hasAny;
    }

    /// <summary>Whether the text of a /proc/[id]/stat is of a process that is in a session and still running.</summary>
    internal static bool IsRunningIn(int session, string status)
    {
        // The name, in parentheses, can hold any character. The state, the parent, the group and the session follow, and
        // the number of threads is the eighteenth.
        var fields = status[(status.LastIndexOf(')', StringComparison.Ordinal) + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 18 || fields[3] != session.ToString(CultureInfo.InvariantCulture))
        {
            return false;
        }

        // Linux also lists a process that has ended until its parent collects it, and in a container nothing may. A process
        // whose first thread has ended while others go on looks the same, but for the number of threads.
        return fields[0] is not ("Z" or "X" or "x") || fields[17] is not ("0" or "1");
    }

    private static List<int> ProcessIds(bool isLinux)
    {
        if (isLinux)
        {
            return [.. Directory.EnumerateDirectories("/proc")
                .Select(directory => int.TryParse(Path.GetFileName(directory), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
                .Where(id => id > 0)];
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

    private bool KillOnLinux(int id, bool hasProgramEnded)
    {
        if (!IsMember(id, isLinux: true))
        {
            return false;
        }

        // The process can end now, and its number can go to another one. The handle stays with the process that it was
        // opened for, so look at the session again once there is a handle, and signal through that.
        using var handle = new SafeFileHandle(SystemCall(OpenProcess, id, 0, 0, 0), ownsHandle: true);
        if (!IsMember(id, isLinux: true) || (hasProgramEnded && IsNumberInUse()))
        {
            return false;
        }

        // Linux before 5.3 has no such handle. The process is then left alone, and the run says that it may be running.
        if (!handle.IsInvalid)
        {
            _ = SystemCall(SignalProcess, handle.DangerousGetHandle(), KillSignal, 0, 0);
        }

        return true;
    }

    // macOS has no such handle, so the signal follows at once after the look at the session.
    private bool KillElsewhere(int id, bool hasProgramEnded)
    {
        if (!IsMember(id, isLinux: false) || (hasProgramEnded && IsNumberInUse()))
        {
            return false;
        }

        _ = Kill(id, KillSignal);
        return true;
    }

    private bool IsNumberInUse() => IsThere(_id, NoSignal);

    /// <summary>Sends a signal, and says whether there is such a process or, for a negative number, such a group.</summary>
    private static bool IsThere(int id, int signal) => Kill(id, signal) is 0 || Marshal.GetLastPInvokeError() is not NoSuchProcess;

    /// <summary>Whether a process is running and in the session.</summary>
    private bool IsMember(int id, bool isLinux)
    {
        if (!isLinux)
        {
            // On macOS, this does not find a process that has ended, even if the parent has not collected it.
            return GetSession(id) == _id;
        }

        try
        {
            return IsRunningIn(_id, File.ReadAllText($"/proc/{id}/stat"));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException || exception.HResult is NoSuchProcess)
        {
            // It has ended since, or it is not for this program to see. The last is the system's own number, which .NET
            // passes on when the process ends between the opening and the reading.
            return false;
        }
    }

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int Kill(int id, int signal);

    [LibraryImport("libc", EntryPoint = "getsid", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial int GetSession(int id);

    // Not every C library has functions for these two calls.
    [LibraryImport("libc", EntryPoint = "syscall", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static safe partial nint SystemCall(nint number, nint first, nint second, nint third, nint fourth);
}
