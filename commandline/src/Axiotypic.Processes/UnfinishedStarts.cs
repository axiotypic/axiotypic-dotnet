// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes;

/// <summary>
/// What was about to start another process on Linux when it was asked to end. The stop would wait for a new process that stays
/// paused until the grace period is over. This finds each one, and ends it or lets it go on.
/// </summary>
/// <remarks>
/// A starter can be blocked, so that the new process is not there yet. The pause of a process group still reaches it, so it is
/// paused before it runs. The signal to go on may not. If the starter neither has a function for that signal nor holds it back,
/// Linux drops it before it looks for such a start. So the run never sends it to the group of a starter, but to each process in
/// it, and the new process always stays paused. If it is in another session and its starter has ended, nothing else even shows
/// that it is there. It has not run yet, so it has nothing to clean up, and this kills it. But one that ignores the request goes
/// on, because its starter was meant to finish.
/// </remarks>
internal sealed class UnfinishedStarts : IDisposable
{
    // SIGSTOP, which has the same number on every processor that .NET runs on.
    private const int StopSignal = 19;

    // SIGCONT, for which the same is true.
    private const int ContinueSignal = 18;

    private readonly List<(SafeFileHandle Handle, int Group)> _starters = [];
    private HashSet<int> _known = [];

    /// <summary>Takes note of what to look for. None of it must have been let go on yet.</summary>
    /// <param name="starters">The processes that are blocked. The pause must have been sent to the group of each.</param>
    /// <param name="known">The numbers of all processes that were there after the pause.</param>
    public void Add(IEnumerable<LinuxProcess> starters, IEnumerable<int> known)
    {
        _starters.AddRange(starters.Select(process => (LinuxProcess.Open(process.Id, out _), process.Group)));
        _known = [.. known];
    }

    /// <summary>
    /// Ends each new process that is paused, or lets it go on. Call this again and again until everything that was asked has
    /// ended, and once after that.
    /// </summary>
    /// <param name="found">
    /// Gets each of them. It is still running for a while, and its starter can end before it. Then nothing else shows where it came
    /// from.
    /// </param>
    /// <returns>Whether there was one, or this program could not look.</returns>
    public bool End(ICollection<(int Id, SafeFileHandle Handle)> found)
    {
        if (_starters is [])
        {
            return false;
        }

        try
        {
            // A starter that has ended by now starts nothing more, so this look is the last one for it. Its group cannot have gone to
            // another program since the look before, because the system first gives out all other numbers.
            var ended = _starters.FindAll(starter => !LinuxProcess.Signal(starter.Handle, UnixSignal.None));
            var groups = _starters.Select(starter => starter.Group).ToHashSet();
            var hasAny = false;
            foreach (var id in LinuxProcess.Ids().Where(id => !_known.Contains(id) && FindPaused(id, groups) is not null))
            {
                // The number can have changed owners since, so look again once there is a handle.
                var handle = LinuxProcess.Open(id, out _);
                try
                {
                    if (!handle.IsInvalid && FindPaused(id, groups) is { } process)
                    {
                        hasAny = true;
                        _ = LinuxProcess.Signal(handle, process.IsIgnoring(UnixSignal.Terminate) ? ContinueSignal : UnixSignal.Kill);
                        // If it pauses again, it does so by itself.
                        _ = _known.Add(id);
                        found.Add((id, handle));
                        handle = null;
                    }
                }
                finally
                {
                    handle?.Dispose();
                }
            }

            foreach (var starter in ended)
            {
                starter.Handle.Dispose();
                _ = _starters.Remove(starter);
            }

            return hasAny;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // This program may have too many files open. So look again.
            return true;
        }
    }

    public void Dispose() => _starters.ForEach(starter => starter.Handle.Dispose());

    /// <summary>
    /// The process with a number, if it is in one of the groups and paused before it ran. One that has run a program has paused
    /// by itself, and may go on when something else is done.
    /// </summary>
    private static LinuxProcess? FindPaused(int id, HashSet<int> groups)
    {
        if (LinuxProcess.Find(id) is not { IsCopy: true } process || !groups.Contains(process.Group))
        {
            return null;
        }

        // On a busy machine, it may not have got to its pause yet. The signal waits until then, so look for that first.
        return LinuxProcess.IsSignalWaiting(id, StopSignal) || LinuxProcess.Find(id) is { IsCopy: true, State: 'T' } ? process : null;
    }
}
