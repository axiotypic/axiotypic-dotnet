// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes;

/// <summary>Asks a program and everything below it in the tree of processes to end, or kills them, on Linux.</summary>
/// <remarks>
/// Both first stop every process in the tree, because one that runs can start another at any time. .NET can kill a tree too,
/// but not ask it to end. And for each process that it kills, it looks through all processes on the system and all of their
/// threads. With a hundred to kill, that can take tens of seconds on a busy machine. This looks through the processes
/// about twice in all.
/// <para>
/// A process that is blocked while it starts another one stops only once it has done so, and no look finds the new one before
/// that. Since 4.19, Linux also gives the new one each signal that the process group gets in the meantime, but none that is
/// only for the process that starts it. So where a group has nothing but what the program started, signals go to the group.
/// </para>
/// </remarks>
internal static class LinuxProcessTree
{
    // SIGSTOP, which has the same number on every processor that .NET runs on.
    private const int StopSignal = 19;

    // SIGCONT, for which the same is true.
    private const int ContinueSignal = 18;

    // How long to wait in all for processes that are blocked. One can wait for a child that has stopped, and so forever.
    private static readonly TimeSpan s_patience = TimeSpan.FromMilliseconds(200);

    // How long to wait in all for processes that only need a processor. That always comes, so this is far more than it takes.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    // The same before asking. If this is too short, the kill follows at once and takes the time it needs.
    private static readonly TimeSpan s_askLimit = TimeSpan.FromSeconds(1);

    /// <summary>Asks a program that this program started, and what is below it, to end.</summary>
    /// <param name="program">The program. It can have ended.</param>
    /// <param name="session">The program's session, which is asked too, or null if it has none of its own.</param>
    /// <param name="isAsked">Whether they have been asked already. This then only looks for what is below the program.</param>
    /// <param name="wasRunning">Whether the program was running. If not, its exit code is not an answer to the request.</param>
    /// <returns>
    /// What was below the program. It can go on after the program has ended, and nothing else shows where it came from. Dispose
    /// the handles. The result is <see langword="null"/> if not all of it could be found. Then nothing was asked, because the
    /// program could end and leave the rest out of reach.
    /// </returns>
    public static List<(int Id, SafeFileHandle Handle)>? Ask(Process program, UnixSession? session, bool isAsked, out bool wasRunning)
    {
        List<(int Id, SafeFileHandle Handle)> stopped = [];
        var isInReach = false;
        wasRunning = false;
        try
        {
            // Without a handle, a number can go to another process before the kill.
            // This stops no groups. Linux would not pass on the signal to continue, so a new process could stay stopped.
            isInReach = StopAll(program, [], stopped, groups: null, LinuxProcess.GetStopProgress, s_askLimit, LinuxProcess.Running) && stopped.TrueForAll(process => !process.Handle.IsInvalid);
            // Nothing can end by itself now, so this is certain.
            wasRunning = isInReach && !program.HasExited && UnixSession.IsRunning(program.Id, isLinux: true);
            if (isInReach && !isAsked)
            {
                // Each gets the signal once. A second one could end a program that is cleaning up.
                HashSet<int> asked = [];
                foreach (var (id, handle) in stopped)
                {
                    if (UnixSession.FindOwnGroup(id) is not { } group)
                    {
                        _ = LinuxProcess.Signal(handle, UnixSignal.Terminate);
                    }
                    else if (asked.Add(group))
                    {
                        _ = UnixSignal.Send(-group, UnixSignal.Terminate);
                    }
                }

                // This looks through all processes, so it comes last. One that was blocked can start another at any time.
                _ = session?.Ask(program.HasExited, isLinux: true, asked);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // As in StopAll. Nothing has been asked yet.
            isInReach = false;
        }
        finally
        {
            // Whatever happens, nothing must stay stopped. A child goes first. Its parent can end as soon as it goes on, and that
            // can leave the child's process group without a parent in the session. If the child were still stopped, the system
            // would then send it SIGHUP too, which ends most programs before they can clean up.
            for (var i = stopped.Count - 1; i >= 0; i--)
            {
                _ = Signal(stopped[i].Id, stopped[i].Handle, ContinueSignal);
            }
        }

        // .NET looks after the program itself.
        foreach (var (_, handle) in stopped.Where(process => !isInReach || process.Id == program.Id))
        {
            handle.Dispose();
        }

        return isInReach ? stopped.FindAll(process => process.Id != program.Id) : null;
    }

    /// <summary>Whether a process that <see cref="Ask"/> found is still running, or this program could not look.</summary>
    public static bool IsRunning((int Id, SafeFileHandle Handle) process)
    {
        try
        {
            // While the handle has a process, the number is still that of the same one.
            return LinuxProcess.Find(process.Id) is { IsRunning: true } && LinuxProcess.Signal(process.Handle, UnixSignal.None);
        }
        catch (IOException)
        {
            // This program has too many files open.
            return true;
        }
    }

    /// <summary>Kills a program that this program started, and what is below it.</summary>
    /// <param name="program">The program. It can have ended.</param>
    /// <param name="others">What <see cref="Ask"/> found below the program. This kills those too, and what is below them.</param>
    /// <returns>Whether all of it was found, and the system allowed this program to kill what is below the program.</returns>
    /// <exception cref="System.ComponentModel.Win32Exception">The system refused to kill the program itself.</exception>
    public static bool Kill(Process program, IReadOnlyList<(int Id, SafeFileHandle Handle)> others) =>
        Kill(program, others, LinuxProcess.GetStopProgress, s_limit, LinuxProcess.Running);

    /// <inheritdoc cref="Kill(Process, IReadOnlyList{ValueTuple{int, SafeFileHandle}})"/>
    /// <param name="program">As there.</param>
    /// <param name="others">As there.</param>
    /// <param name="getProgress">Says how far the process with a number has come since it got the signal to stop.</param>
    /// <param name="limit">How long to wait in all for processes that only need a processor.</param>
    /// <param name="look">Finds the processes that are running.</param>
    internal static bool Kill(
        Process program,
        IReadOnlyList<(int Id, SafeFileHandle Handle)> others,
        Func<int, StopProgress> getProgress,
        TimeSpan limit,
        Func<IEnumerable<LinuxProcess>> look)
    {
        List<(int Id, SafeFileHandle Handle)> stopped = [];
        Dictionary<int, int> groups = [];
        var isInReach = true;
        try
        {
            isInReach = StopAll(program, others, stopped, groups, getProgress, limit, look);
        }
        finally
        {
            // Whatever happens, nothing must stay stopped.
            // A process can exit before the stop takes effect. Keep its handle until the last signal.
            // On older kernels we have only numbers, so signal each child before its parent can collect it.
            for (var i = stopped.Count - 1; i >= 0; i--)
            {
                var (id, handle) = stopped[i];
                using (handle)
                {
                    // The first of a group is the last to go, so the number is still that of the group.
                    if (UnixSession.FindOwnGroup(id) is { } group && groups.TryGetValue(group, out var first) && first == id)
                    {
                        _ = UnixSignal.Send(-group, UnixSignal.Kill);
                    }

                    isInReach &= id == program.Id || Signal(id, handle, UnixSignal.Kill) || !UnixSignal.IsRefused;
                }
            }

            // The program can have ended just before it was stopped. .NET collects it then, and knows that it did.
            program.Kill();
        }

        return isInReach;
    }

    /// <summary>Stops a program, some other processes and what is below each of them, so that none can start anything.</summary>
    /// <param name="program">The program.</param>
    /// <param name="others">The other processes.</param>
    /// <param name="stopped">Gets each process that was stopped, in that order, so each comes after its parent.</param>
    /// <param name="groups">
    /// Gets each process group that was stopped as a whole, with the first process that was found in it. If it is null, this
    /// stops only the processes that it finds.
    /// </param>
    /// <param name="getProgress">As in <see cref="Kill(Process, IReadOnlyList{ValueTuple{int, SafeFileHandle}}, Func{int, StopProgress}, TimeSpan, Func{IEnumerable{LinuxProcess}})"/>.</param>
    /// <param name="limit">As there.</param>
    /// <param name="look">As there.</param>
    /// <returns>Whether all of them were found and stopped.</returns>
    private static bool StopAll(
        Process program,
        IReadOnlyList<(int Id, SafeFileHandle Handle)> others,
        List<(int Id, SafeFileHandle Handle)> stopped,
        Dictionary<int, int>? groups,
        Func<int, StopProgress> getProgress,
        TimeSpan limit,
        Func<IEnumerable<LinuxProcess>> look)
    {
        var isInReach = true;
        HashSet<int> seen = [program.Id];
        // Those that were not at rest yet when this last looked at them.
        List<int> moving = [];
        var patience = s_patience;
        // Until .NET has seen the program end, the system gives its number to no other.
        Stop(program.Id, () => !program.HasExited);
        foreach (var (id, handle) in others)
        {
            // What outlived one that has ended may still be cleaning up.
            if (IsRunning((id, handle)))
            {
                StopGroup(id);
            }

            if (LinuxProcess.Signal(handle, StopSignal))
            {
                _ = seen.Add(id);
                stopped.Add((id, handle));
                moving.Add(id);
            }
            else if (UnixSignal.IsRefused)
            {
                isInReach = false;
            }
        }

        try
        {
            // What is at rest starts nothing more. So when a look finds nothing new, that was all.
            while (stopped.Count > 0 && StopChildren())
            {
            }

            // One that still runs can have started another since.
            isInReach &= moving is [] || limit > TimeSpan.Zero;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The program may have too many files open, or /proc may be missing or inaccessible.
            isInReach = false;
        }

        return isInReach;

        bool StopChildren()
        {
            _ = moving.RemoveAll(IsDoneWaiting);
            var count = seen.Count;
            var children = look().ToLookup(process => process.Parent, process => process.Id);
            // The list grows on the way, so this gets to every level of the tree.
            for (var i = 0; i < stopped.Count; i++)
            {
                var (parent, handle) = stopped[i];
                foreach (var id in children[parent].Where(seen.Add))
                {
                    // Either number may have changed owners since the snapshot.
                    Stop(id, () => LinuxProcess.Find(id)?.Parent == parent && (handle.IsInvalid || LinuxProcess.Signal(handle, UnixSignal.None)));
                }
            }

            // One that was blocked and has gone on may have started another during the look.
            return seen.Count > count || moving.RemoveAll(IsDoneWaiting) > 0;
        }

        // The group comes before the process, because Linux does not pass on a signal that is waiting already.
        void StopGroup(int id)
        {
            if (groups is { } && UnixSession.FindOwnGroup(id) is { } group && groups.TryAdd(group, id))
            {
                _ = UnixSignal.Send(-group, StopSignal);
            }
        }

        // Charge only the wait between inspections. Reading the state of many threads can use the whole budget.
        bool IsDoneWaiting(int id)
        {
            var spinner = default(SpinWait);
            while (true)
            {
                StopProgress progress;
                try
                {
                    progress = getProgress(id);
                }
                catch (UnauthorizedAccessException)
                {
                    // We cannot confirm the stop, but can still look for children in /proc.
                    isInReach = false;
                    return true;
                }

                if (progress is StopProgress.AtRest)
                {
                    return true;
                }

                ref var left = ref (progress is StopProgress.Blocked ? ref patience : ref limit);
                if (left <= TimeSpan.Zero)
                {
                    return false;
                }

                var start = Stopwatch.GetTimestamp();
                spinner.SpinOnce();
                left -= Stopwatch.GetElapsedTime(start);
            }
        }

        void Stop(int id, Func<bool> isStillIt)
        {
            // The handle stays with one process, so check that it is the right one once there is a handle.
            var handle = LinuxProcess.Open(id, out var error);
            try
            {
                // Fall back to a number only on kernels without process handles. A failed open can mean
                // that the process has already gone and the number belongs to someone else.
                if (handle.IsInvalid && error is not LinuxProcess.NotImplemented)
                {
                    isInReach &= error is UnixSignal.NoSuchProcess;
                    return;
                }

                if (!isStillIt())
                {
                    return;
                }

                StopGroup(id);
                if (Signal(id, handle, StopSignal))
                {
                    stopped.Add((id, handle));
                    handle = null;
                    moving.Add(id);
                }
                else if (UnixSignal.IsRefused)
                {
                    isInReach = false;
                }
            }
            finally
            {
                handle?.Dispose();
            }
        }
    }

    private static bool Signal(int id, SafeFileHandle handle, int signal) =>
        handle.IsInvalid ? UnixSignal.Send(id, signal) : LinuxProcess.Signal(handle, signal);
}
