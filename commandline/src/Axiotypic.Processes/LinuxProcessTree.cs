// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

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
        List<(int Id, SafeFileHandle Handle)> stopped = [];
        // Those that were not at rest yet when this last looked at them.
        List<int> moving = [];
        var patience = s_patience;
        // Until .NET has seen the program end, the system gives its number to no other.
        Stop(program.Id, () => !program.HasExited);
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
        finally
        {
            // Whatever happens, nothing must stay stopped.
            KillStopped();
        }

        return isInReach;

        bool StopChildren()
        {
            _ = moving.RemoveAll(IsDoneWaiting);
            var count = seen.Count;
            var children = LinuxProcess.Ids().Select(LinuxProcess.Find).OfType<LinuxProcess>().Where(process => process.IsRunning)
                .ToLookup(process => process.Parent, process => process.Id);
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

            return seen.Count > count;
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

        void KillStopped()
        {
            // A process can exit before the stop takes effect. Keep its handle until the last signal.
            // On older kernels we have only numbers, so signal each child before its parent can collect it.
            for (var i = stopped.Count - 1; i > 0; i--)
            {
                var (id, handle) = stopped[i];
                using (handle)
                {
                    isInReach &= Signal(id, handle, UnixSignal.Kill) || !UnixSignal.IsRefused;
                }
            }

            if (stopped.Count > 0)
            {
                stopped[0].Handle.Dispose();
            }

            // The program can have ended just before it was stopped. .NET collects it then, and knows that it did.
            program.Kill();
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

        static bool Signal(int id, SafeFileHandle handle, int signal) =>
            handle.IsInvalid ? UnixSignal.Send(id, signal) : LinuxProcess.Signal(handle, signal);
    }
}
