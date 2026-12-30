// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Counts the finished studies of one simulation across all workers.</summary>
/// <remarks>
/// Pass a fresh monitor to each call. A second call with the same monitor throws <see cref="InvalidOperationException"/>. The
/// last counts stay available after a cancellation.
/// </remarks>
public sealed class StudySimulationProgress
{
    private int _scheduled = -1;
    private int _completed;
    private int _failed;

    /// <summary>Reads the latest counts from any thread. A reader can skip updates.</summary>
    public StudySimulationSnapshot Read()
    {
        // The total is set before the first study finishes. Read it last, so that a count never comes without it.
        var failed = Volatile.Read(ref _failed);
        var completed = Volatile.Read(ref _completed);
        var scheduled = Volatile.Read(ref _scheduled);
        return new StudySimulationSnapshot(completed, failed, scheduled < 0 ? null : scheduled);
    }

    internal void Begin(int scheduled)
    {
        if (Interlocked.CompareExchange(ref _scheduled, scheduled, -1) != -1)
        {
            throw new InvalidOperationException("A progress monitor belongs to a single simulation.");
        }
    }

    internal void Finish(StudyStatus status)
    {
        if (status == StudyStatus.Completed)
        {
            Interlocked.Increment(ref _completed);
        }
        else if (status == StudyStatus.Failed)
        {
            Interlocked.Increment(ref _failed);
        }
    }
}
