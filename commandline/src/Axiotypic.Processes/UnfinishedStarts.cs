// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Win32.SafeHandles;

namespace Axiotypic.Processes;

/// <summary>
/// What was about to start or run a program on Linux when it was asked to end. The request can miss such a program, and the stop
/// would then wait for it until the grace period is over. This finds each one, and ends it or asks it again.
/// </summary>
/// <remarks>
/// A new process is first a copy of the one that starts it, its starter. Most then run a program in its place. That leaves two
/// ways to miss it:
/// <para>
/// A starter can be blocked, so that the new process is not there yet. The pause of a process group still reaches it, so it is
/// paused before it runs. The signal to go on may not. If the starter neither has a function for that signal nor holds it back,
/// Linux drops it before it looks for such a start. So the run never sends it to the group of a starter, but to each process in
/// it, and the new process always stays paused. If it is in another session and its starter has ended, nothing else even shows
/// that it is there. It has not run yet, so it has nothing to clean up, and this kills it. But one that ignores the request goes
/// on, because its starter was meant to finish.
/// </para>
/// <para>
/// The new process can also be there, but still be a copy. It then has the functions of its starter for signals. The one of a
/// shell only takes a note of the request, which is lost once the copy runs its program. So this asks that program.
/// </para>
/// </remarks>
internal sealed class UnfinishedStarts : IDisposable
{
    // SIGSTOP, which has the same number on every processor that .NET runs on.
    private const int StopSignal = 19;

    // SIGCONT, for which the same is true.
    private const int ContinueSignal = 18;

    private readonly List<(SafeFileHandle Handle, int Group)> _starters = [];
    private readonly List<(SafeFileHandle Handle, int Id)> _copies = [];
    private HashSet<int> _known = [];

    /// <summary>
    /// Whether a process is a copy that can lose the request to end. One with a function that its starter does not have has set it up
    /// by itself, and may even run a program to clean up.
    /// </summary>
    /// <param name="process">The process.</param>
    /// <param name="all">All processes, by number.</param>
    public static bool CanMissRequest(LinuxProcess process, IReadOnlyDictionary<int, LinuxProcess> all) =>
        process.IsCopy && process.IsHandling(UnixSignal.Terminate) &&
        all.TryGetValue(process.Parent, out var starter) && (process.Handled & ~starter.Handled) is 0;

    /// <summary>Takes note of what to look for. None of it must have been let go on yet.</summary>
    /// <param name="starters">The processes that are blocked. The pause must have been sent to the group of each.</param>
    /// <param name="copies">Those that can miss the request.</param>
    /// <param name="known">The numbers of all processes that were there after the pause.</param>
    public void Add(IEnumerable<LinuxProcess> starters, IEnumerable<LinuxProcess> copies, IEnumerable<int> known)
    {
        _starters.AddRange(starters.Select(process => (LinuxProcess.Open(process.Id, out _), process.Group)));
        _copies.AddRange(copies.Select(process => (LinuxProcess.Open(process.Id, out _), process.Id)));
        _known = [.. known];
    }

    /// <summary>
    /// Ends or asks each program that the request has missed. Call this again and again until everything that was asked has ended,
    /// and once after that.
    /// </summary>
    /// <returns>Whether there was one, or this program could not look.</returns>
    public bool End()
    {
        try
        {
            // Both have to look each time.
            return AskCopies() | EndPaused();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // This program may have too many files open. So look again.
            return true;
        }
    }

    public void Dispose()
    {
        _starters.ForEach(starter => starter.Handle.Dispose());
        _copies.ForEach(copy => copy.Handle.Dispose());
    }

    private bool AskCopies()
    {
        var hasAny = false;
        for (var i = _copies.Count - 1; i >= 0; i--)
        {
            var (handle, id) = _copies[i];
            // While the handle has a process, the number is still that of the same one.
            var process = LinuxProcess.Find(id);
            var isThere = LinuxProcess.Signal(handle, UnixSignal.None);
            if (isThere && process is { IsCopy: true, IsRunning: true })
            {
                continue;
            }

            // The request came before the program did, or is waiting still. Linux does not add a second one then.
            hasAny |= isThere && process is { IsRunning: true } && LinuxProcess.Signal(handle, UnixSignal.Terminate);
            handle.Dispose();
            _copies.RemoveAt(i);
        }

        return hasAny;
    }

    private bool EndPaused()
    {
        if (_starters is [])
        {
            return false;
        }

        // A starter that has ended by now starts nothing more, so this look is the last one for it. Its group cannot have gone to
        // another program since the look before, because the system first gives out all other numbers.
        var ended = _starters.FindAll(starter => !LinuxProcess.Signal(starter.Handle, UnixSignal.None));
        var groups = _starters.Select(starter => starter.Group).ToHashSet();
        var hasAny = false;
        foreach (var id in LinuxProcess.Ids().Where(id => !_known.Contains(id) && IsPaused(id, groups)))
        {
            // The number can have changed owners since, so look again once there is a handle.
            using var handle = LinuxProcess.Open(id, out _);
            if (!handle.IsInvalid && IsPaused(id, groups) && LinuxProcess.Find(id) is { } process)
            {
                hasAny |= LinuxProcess.Signal(handle, process.IsIgnoring(UnixSignal.Terminate) ? ContinueSignal : UnixSignal.Kill);
            }
        }

        foreach (var starter in ended)
        {
            starter.Handle.Dispose();
            _ = _starters.Remove(starter);
        }

        return hasAny;
    }

    // On a busy machine, the new process may not have got to its pause yet. The signal waits until then, so look for that first.
    private static bool IsPaused(int id, HashSet<int> groups) =>
        LinuxProcess.Find(id) is { } process && groups.Contains(process.Group) &&
        (LinuxProcess.IsSignalWaiting(id, StopSignal) || LinuxProcess.Find(id) is { State: 'T' });
}
