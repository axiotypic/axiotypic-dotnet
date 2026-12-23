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

    /// <summary>Kills what is left in the session.</summary>
    /// <param name="hasProgramEnded">Whether the program that the session was made for has ended, and .NET has collected it.</param>
    /// <returns>Whether there was anything.</returns>
    public bool Kill(bool hasProgramEnded)
    {
        // The system gives the number of a session to no new process while anything is left in it. So a process that has
        // the number after the program has ended is another program, and the session is empty.
        if (hasProgramEnded && IsNumberInUse())
        {
            return false;
        }

        // The program leads both the session and its first process group. A negative number means the whole group.
        var isGroupLeft = Kill(-_id, KillSignal) is 0 || Marshal.GetLastPInvokeError() is not NoSuchProcess;

        // A shell gives each of its jobs a group of its own, so look for the rest of the session too. Without /proc, Linux
        // does not show it.
        return OperatingSystem.IsLinux() && !Directory.Exists("/proc/self") ? isGroupLeft : KillMembers(hasProgramEnded, OperatingSystem.IsLinux());
    }

    /// <summary>Kills each process in the session, whatever its group.</summary>
    /// <param name="hasProgramEnded">As in <see cref="Kill(bool)"/>.</param>
    /// <param name="isLinux">Whether to use what only Linux has. A test on Linux can also try what macOS runs.</param>
    /// <returns>Whether there was any.</returns>
    internal bool KillMembers(bool hasProgramEnded, bool isLinux)
    {
        var members = ProcessIds(isLinux).Where(id => isLinux ? KillOnLinux(id, hasProgramEnded) : KillElsewhere(id, hasProgramEnded)).ToList();
        return members.Count > 0;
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
                // macOS lists the kernel as 0, which the calls below take for this program.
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
        if (!IsMember(id))
        {
            return false;
        }

        // The process can end now, and its number can go to another one. The handle stays with the process that it was
        // opened for, so look at the session again once there is a handle, and signal through that.
        using var handle = new SafeFileHandle(SystemCall(OpenProcess, id, 0, 0, 0), ownsHandle: true);
        if (!IsMember(id) || (hasProgramEnded && IsNumberInUse()))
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

    // macOS has no such handle, so nothing comes between the look at the session and the signal. Its getsid does not find a
    // process that has ended, even if the parent has not collected it.
    private bool KillElsewhere(int id, bool hasProgramEnded)
    {
        if (GetSession(id) != _id || (hasProgramEnded && IsNumberInUse()))
        {
            return false;
        }

        _ = Kill(id, KillSignal);
        return true;
    }

    private bool IsNumberInUse() => Kill(_id, NoSignal) is 0 || Marshal.GetLastPInvokeError() is not NoSuchProcess;

    /// <summary>Whether a process is running and in the session, from /proc.</summary>
    private bool IsMember(int id)
    {
        try
        {
            return IsRunningIn(_id, File.ReadAllText($"/proc/{id}/stat"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It has ended since.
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
