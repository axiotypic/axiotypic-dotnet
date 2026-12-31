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
/// A process that is stopped while it starts another finishes that first. If a disk holds it up, that can be after the last
/// look. So this also signals the process groups in the tree. The system passes such a signal on to a process whose start is
/// under way, which then stops before it runs, and cannot leave the group. But the system drops a signal that the starter has
/// waiting already, and then does not pass it on either. So a group always gets a signal before the processes in it do.
/// </para>
/// <para>
/// Newer C libraries hold back all signals while they start a process. One that is stopped just before that would still start
/// it after it was asked to end, and only then end. Nothing would show where the new one came from. So this first lets such a
/// process go on for a moment, and then stops it and looks again. A shell that does little but start programs is often there
/// again. If the request would only end it, this kills it instead, because nothing can hold that back. A program can also hold
/// back signals for good and wait for them in another way. It sleeps then, or has a thread that does, and is only asked.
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

    // How long one process that holds back signals can go on, and how long all of them can. It takes far less than a
    // millisecond to start a process, but on a busy machine it has to wait for a processor.
    private static readonly TimeSpan s_holdLimit = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan s_allHoldLimit = TimeSpan.FromMilliseconds(200);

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
    public static List<(int Id, SafeFileHandle Handle)>? Ask(Process program, UnixSession? session, bool isAsked, out bool wasRunning) =>
        Ask(program, session, isAsked, s_holdLimit, out wasRunning);

    /// <inheritdoc cref="Ask(Process, UnixSession?, bool, out bool)"/>
    /// <param name="program">As there.</param>
    /// <param name="session">As there.</param>
    /// <param name="isAsked">As there.</param>
    /// <param name="holdLimit">How long a process that holds back signals can go on.</param>
    /// <param name="wasRunning">As there.</param>
    internal static List<(int Id, SafeFileHandle Handle)>? Ask(
        Process program, UnixSession? session, bool isAsked, TimeSpan holdLimit, out bool wasRunning)
    {
        List<(int Id, SafeFileHandle Handle)> stopped = [];
        Dictionary<int, int> groups = [];
        HashSet<int> holders = [];
        HashSet<int> killed = [];
        var isInReach = false;
        wasRunning = false;
        try
        {
            // Without a handle, a number can go to another process before the kill.
            isInReach = StopAll(program, [], stopped, groups, LinuxProcess.GetStopProgress, s_askLimit, holdLimit, holders) &&
                stopped.TrueForAll(process => !process.Handle.IsInvalid);
            // Nothing can end by itself now, so this is certain.
            wasRunning = isInReach && !program.HasExited && UnixSession.IsRunning(program.Id, isLinux: true);
            if (isInReach && !isAsked)
            {
                killed.UnionWith(holders.Where(id => LinuxProcess.Find(id) is { Threads: 1 } process && process.IsOpenTo(UnixSignal.Terminate)));
                stopped.ForEach(process => SignalGroup(process, groups, UnixSignal.Terminate));

                // A process can be both in the session and in the tree. It still gets the signal once, because the system does not
                // add one that is waiting already. A second one could end a program that is cleaning up.
                _ = session?.Ask(program.HasExited, isLinux: true);
                stopped.ForEach(process => _ = LinuxProcess.Signal(process.Handle, UnixSignal.Terminate));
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
                var (id, handle) = stopped[i];
                if (killed.Contains(id))
                {
                    // Before its group goes on, because it would go on too.
                    _ = Signal(id, handle, UnixSignal.Kill);
                }

                SignalGroup(stopped[i], groups, ContinueSignal);
                _ = Signal(id, handle, ContinueSignal);
            }
        }

        // .NET looks after the program itself.
        foreach (var (_, handle) in stopped.Where(process => !isInReach || process.Id == program.Id))
        {
            handle.Dispose();
        }

        return isInReach ? stopped.FindAll(process => process.Id != program.Id) : null;
    }

    /// <summary>
    /// Whether a process that <see cref="Ask(Process, UnixSession?, bool, out bool)"/> found is still running, or this program
    /// could not look.
    /// </summary>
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
    /// <param name="others">
    /// What <see cref="Ask(Process, UnixSession?, bool, out bool)"/> found below the program. This kills those too, and what is
    /// below them.
    /// </param>
    /// <returns>Whether all of it was found, and the system allowed this program to kill what is below the program.</returns>
    /// <exception cref="System.ComponentModel.Win32Exception">The system refused to kill the program itself.</exception>
    public static bool Kill(Process program, IReadOnlyList<(int Id, SafeFileHandle Handle)> others) =>
        Kill(program, others, LinuxProcess.GetStopProgress, s_limit);

    /// <inheritdoc cref="Kill(Process, IReadOnlyList{ValueTuple{int, SafeFileHandle}})"/>
    /// <param name="program">As there.</param>
    /// <param name="others">As there.</param>
    /// <param name="getProgress">Says how far the process with a number has come since it got the signal to stop.</param>
    /// <param name="limit">How long to wait in all for processes that only need a processor.</param>
    internal static bool Kill(
        Process program, IReadOnlyList<(int Id, SafeFileHandle Handle)> others, Func<int, StopProgress> getProgress, TimeSpan limit)
    {
        List<(int Id, SafeFileHandle Handle)> stopped = [];
        Dictionary<int, int> groups = [];
        var isInReach = true;
        try
        {
            isInReach = StopAll(program, others, stopped, groups, getProgress, limit, holdLimit: TimeSpan.Zero, holders: null);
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
                    SignalGroup(stopped[i], groups, UnixSignal.Kill);
                    isInReach &= id == program.Id || Signal(id, handle, UnixSignal.Kill) || !UnixSignal.IsRefused;
                }
            }

            // The program can have ended just before it was stopped. .NET collects it then, and knows that it did.
            program.Kill();
        }

        return isInReach;
    }

    /// <summary>
    /// Stops a program, some other processes, what is below each of them and what shares a process group with one of those, so
    /// that none can start anything.
    /// </summary>
    /// <param name="program">The program.</param>
    /// <param name="others">The other processes.</param>
    /// <param name="stopped">Gets each process that was stopped, in that order, so each comes after its parent.</param>
    /// <param name="groups">
    /// Gets each process group that was stopped, by the number of the first process in it that was. That process comes last
    /// when the others are signaled, and keeps the number of the group in use until then.
    /// </param>
    /// <param name="getProgress">As in <see cref="Kill(Process, IReadOnlyList{ValueTuple{int, SafeFileHandle}}, Func{int, StopProgress}, TimeSpan)"/>.</param>
    /// <param name="limit">As there.</param>
    /// <param name="holdLimit">As in <see cref="Ask(Process, UnixSession?, bool, TimeSpan, out bool)"/>.</param>
    /// <param name="holders">
    /// Gets each process that still holds back all signals in the end, but not one that slept while it did. It is null before a
    /// kill, which nothing can hold back.
    /// </param>
    /// <returns>Whether all of them were found and stopped.</returns>
    private static bool StopAll(
        Process program,
        IReadOnlyList<(int Id, SafeFileHandle Handle)> others,
        List<(int Id, SafeFileHandle Handle)> stopped,
        Dictionary<int, int> groups,
        Func<int, StopProgress> getProgress,
        TimeSpan limit,
        TimeSpan holdLimit,
        HashSet<int>? holders)
    {
        var isInReach = true;
        HashSet<int> seen = [program.Id];
        HashSet<int> seenGroups = [];
        HashSet<int> released = [];
        HashSet<int> sleepers = [];
        var allHoldLimit = s_allHoldLimit;
        // Those that were not at rest yet when this last looked at them.
        List<int> moving = [];
        var patience = s_patience;
        if (holders is not null && LinuxProcess.Find(program.Id) is { IsAsleepHoldingSignals: true })
        {
            _ = sleepers.Add(program.Id);
        }

        // Until .NET has seen the program end, the system gives its number to no other.
        Stop(program.Id, () => !program.HasExited);
        foreach (var (id, handle) in others)
        {
            if (StopWithGroup(id, handle))
            {
                _ = seen.Add(id);
            }
        }

        try
        {
            // What is at rest starts nothing more. So when a look finds nothing new, that was all.
            while (stopped.Count > 0 && (StopChildren() || (holders is not null && LetHoldersGoOn())))
            {
            }

            holders?.UnionWith(stopped.Select(process => process.Id).Where(id => LinuxProcess.IsHoldingSignals(id, sleepers)));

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
            var running = LinuxProcess.Ids().Select(LinuxProcess.Find).OfType<LinuxProcess>().Where(process => process.IsRunning).ToList();
            var children = running.ToLookup(process => process.Parent, process => process.Id);
            // A stop hides that a process slept, so note it here.
            sleepers.UnionWith(running.Where(process => process.IsAsleepHoldingSignals).Select(process => process.Id));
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

            StopRestOfGroups(running);
            return seen.Count > count;
        }

        // The parent of a process can have ended, so that it is not below any other here. But the signals for its group reach it
        // too. So it has to be found, or the run would not wait for it, and would kill the group while it cleans up.
        void StopRestOfGroups(List<LinuxProcess> running)
        {
            var firsts = stopped.Where(process => groups.ContainsKey(process.Id)).ToDictionary(process => groups[process.Id]);
            var rest = running.Where(process => firsts.ContainsKey(process.Group) && !seen.Contains(process.Id)).ToDictionary(process => process.Id);
            // The next look finds what is below these. So here too, each comes after its parent.
            foreach (var process in rest.Values.Where(process => !rest.ContainsKey(process.Parent)))
            {
                var first = firsts[process.Group];
                _ = seen.Add(process.Id);
                // The first process keeps the number of the group in use.
                Stop(process.Id, () => UnixSession.GetGroup(process.Id) == process.Group && Signal(first.Id, first.Handle, UnixSignal.None));
            }
        }

        // Lets each process that holds back signals go on once. Returns whether any did, because it can have started another.
        bool LetHoldersGoOn()
        {
            var waiting = stopped.FindAll(process => !released.Contains(process.Id) && LinuxProcess.IsHoldingSignals(process.Id, sleepers));
            var hasAny = false;
            // As in Ask, a child goes first.
            for (var i = waiting.Count - 1; i >= 0 && allHoldLimit > TimeSpan.Zero; i--)
            {
                var (id, handle) = waiting[i];
                _ = released.Add(id);
                hasAny = true;
                _ = Signal(id, handle, ContinueSignal);
                var spinner = default(SpinWait);
                var left = holdLimit;
                while (left > TimeSpan.Zero && LinuxProcess.IsHoldingSignals(id, sleepers))
                {
                    var start = Stopwatch.GetTimestamp();
                    // This must not sleep, because the process would go on longer than it has to.
                    spinner.SpinOnce(sleep1Threshold: -1);
                    left -= Stopwatch.GetElapsedTime(start);
                }

                allHoldLimit -= holdLimit - left;
                if (Signal(id, handle, StopSignal))
                {
                    moving.Add(id);
                }
            }

            return hasAny;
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

                if (StopWithGroup(id, handle))
                {
                    handle = null;
                }
            }
            finally
            {
                handle?.Dispose();
            }
        }

        bool StopWithGroup(int id, SafeFileHandle handle)
        {
            // In the terminal, the group can be this program's own. But the run started all that is in another session.
            var group = UnixSession.GetGroup(id);
            var isApart = group > 1 && UnixSession.GetSession(id) != UnixSession.GetSession(0);
            // The numbers are of this process only if it is still there.
            var isNewGroup = isApart && Signal(id, handle, UnixSignal.None) && seenGroups.Add(group);
            if (isNewGroup)
            {
                _ = UnixSignal.Send(-group, StopSignal);
            }

            if (Signal(id, handle, StopSignal))
            {
                stopped.Add((id, handle));
                moving.Add(id);
                if (isNewGroup)
                {
                    groups.Add(id, group);
                }

                return true;
            }

            isInReach &= !UnixSignal.IsRefused;
            if (isNewGroup)
            {
                // Nothing keeps the number of the group in use now, so let go of it.
                _ = UnixSignal.Send(-group, ContinueSignal);
                _ = seenGroups.Remove(group);
            }

            return false;
        }
    }

    /// <summary>Sends a signal to the whole group that a process was the first of to be stopped, if there is one.</summary>
    private static void SignalGroup((int Id, SafeFileHandle Handle) process, Dictionary<int, int> groups, int signal)
    {
        // One that was let go on can have ended. Then nothing keeps the number of the group in use.
        if (groups.TryGetValue(process.Id, out var group) && Signal(process.Id, process.Handle, UnixSignal.None))
        {
            _ = UnixSignal.Send(-group, signal);
        }
    }

    private static bool Signal(int id, SafeFileHandle handle, int signal) =>
        handle.IsInvalid ? UnixSignal.Send(id, signal) : LinuxProcess.Signal(handle, signal);
}
