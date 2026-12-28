// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>Tracks completed replicates across all workers of one seeded bootstrap or permutation test.</summary>
/// <remarks>
/// Pass a fresh monitor to each call. A second call with the same monitor throws
/// <see cref="InvalidOperationException"/>. A failed or canceled call leaves the last counts available.
/// The monitor keeps no samples, statistics or history.
/// </remarks>
public sealed class ResamplingProgress
{
    private int _total = -1;
    private int _completed;
    private bool _intervalStarted;

    /// <summary>Reads the latest counts from any thread. A reader can skip updates.</summary>
    /// <remarks>Only the return of the calculation establishes success, even when all replicates have finished.</remarks>
    public ResamplingSnapshot Read()
    {
        // Each field changes in one direction. Read in reverse order so a later phase always sees its final count.
        var intervalStarted = Volatile.Read(ref _intervalStarted);
        var completed = Volatile.Read(ref _completed);
        var total = Volatile.Read(ref _total);
        return new ResamplingSnapshot(completed, total < 0 ? null : total, intervalStarted);
    }

    internal void Begin(int total)
    {
        if (Interlocked.CompareExchange(ref _total, total, -1) != -1)
        {
            throw new InvalidOperationException("A progress monitor belongs to a single resampling calculation.");
        }
    }

    internal void CompleteReplicate() => Interlocked.Increment(ref _completed);

    internal void StartInterval() => Volatile.Write(ref _intervalStarted, true);
}
