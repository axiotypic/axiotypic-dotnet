// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Processes;

/// <summary>Kills a program and everything below it in the tree of processes, on Linux.</summary>
/// <remarks>
/// .NET can do this too. But for each process that it kills, it looks through all processes on the system and all of their
/// threads. With a hundred to kill, that can take tens of seconds on a busy machine. This looks through the processes
/// about twice in all.
/// </remarks>
internal static class LinuxProcessTree
{
    // SIGSTOP, which has the same number on every processor that .NET runs on.
    private const int StopSignal = 19;

    // How long to wait in all for processes that are blocked. One can wait for a child that has stopped, and so forever.
    private static readonly TimeSpan s_patience = TimeSpan.FromMilliseconds(200);

    // How long to wait in all for processes that only need a processor. That always comes, so this is far more than it takes.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    /// <summary>Kills a program that this program started, and what is below it.</summary>
    /// <returns>Whether all of it was found, and the system allowed this program to kill what is below the program.</returns>
    /// <exception cref="System.ComponentModel.Win32Exception">The system refused to kill the program itself.</exception>
    public static bool Kill(Process program) => Kill(program, LinuxProcess.GetStopProgress, s_limit);

    /// <inheritdoc cref="Kill(Process)"/>
    /// <param name="program">The program.</param>
    /// <param name="getProgress">Says how far the process with a number has come since it got the signal to stop.</param>
    /// <param name="limit">How long to wait in all for processes that only need a processor.</param>
    internal static bool Kill(Process program, Func<int, StopProgress> getProgress, TimeSpan limit)
    {
        var isInReach = true;
        HashSet<int> seen = [program.Id];
        // In the order in which they were stopped, so each comes after its parent.
        List<int> stopped = [];
        // Those that were not at rest yet when this last looked at them.
        List<int> moving = [];
        var patience = s_patience;
        // Until .NET has seen the program end, the system gives its number to no other.
        Stop(program.Id, () => !program.HasExited);
        try
        {
            // What is at rest starts nothing more. So when a look finds nothing new, that was all.
            while (StopChildren())
            {
            }

            // One that still runs can have started another since.
            isInReach &= moving is [] || limit > TimeSpan.Zero;
        }
        catch (IOException)
        {
            // This program has too many files open, or there is no /proc.
            isInReach = false;
        }
        finally
        {
            // Whatever happens, nothing must stay stopped.
            KillStopped();
        }

        return isInReach;

        bool StopChildren()
        {
            _ = moving.RemoveAll(ComesToRest);
            var count = seen.Count;
            var children = LinuxProcess.Ids().Select(LinuxProcess.Find).OfType<LinuxProcess>().Where(process => process.IsRunning)
                .ToLookup(process => process.Parent, process => process.Id);
            // The list grows on the way, so this gets to every level of the tree.
            for (var i = 0; i < stopped.Count; i++)
            {
                var parent = stopped[i];
                foreach (var id in children[parent].Where(seen.Add))
                {
                    // Since the look, the number can have gone to another process.
                    Stop(id, () => LinuxProcess.Find(id)?.Parent == parent);
                }
            }

            return seen.Count > count;
        }

        // Only the waiting counts, and not the time to look at a process. With hundreds of them, that alone takes longer than
        // the patience.
        bool ComesToRest(int id)
        {
            var spinner = default(SpinWait);
            while (true)
            {
                var start = Stopwatch.GetTimestamp();
                var progress = getProgress(id);
                if (progress is StopProgress.AtRest)
                {
                    return true;
                }

                ref var left = ref (progress is StopProgress.Blocked ? ref patience : ref limit);
                if (left <= TimeSpan.Zero)
                {
                    return false;
                }

                spinner.SpinOnce();
                left -= Stopwatch.GetElapsedTime(start);
            }
        }

        void KillStopped()
        {
            // A stopped process neither ends nor collects a child that has. So with the children first, each number is still
            // that of the process that was stopped.
            for (var i = stopped.Count - 1; i > 0; i--)
            {
                isInReach &= UnixSignal.Send(stopped[i], UnixSignal.Kill) || !UnixSignal.IsRefused;
            }

            // The program can have ended just before it was stopped. .NET collects it then, and knows that it did.
            program.Kill();
        }

        void Stop(int id, Func<bool> isStillIt)
        {
            // The handle stays with one process, so check that it is the right one once there is a handle.
            using var handle = LinuxProcess.Open(id);
            if (!isStillIt())
            {
                return;
            }

            if (handle.IsInvalid ? UnixSignal.Send(id, StopSignal) : LinuxProcess.Signal(handle, StopSignal))
            {
                stopped.Add(id);
                moving.Add(id);
            }
            else if (UnixSignal.IsRefused)
            {
                // It belongs to another user, for example.
                isInReach = false;
            }
        }
    }
}
