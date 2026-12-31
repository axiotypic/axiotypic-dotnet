// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Lets one or more readers follow a single boosted tree fit.</summary>
/// <remarks>Pass a fresh instance to <c>FitWithProgress</c> for each call. The monitor keeps only the
/// latest snapshot and retains no inputs or model. After cancellation or failure the last snapshot
/// remains available. Check the training call itself for completion or errors.</remarks>
public sealed class BoostingProgress
{
    private static readonly BoostingSnapshot s_waiting = new(BoostingPhase.Waiting, 0, 0);
    private BoostingSnapshot _latest = s_waiting;

    /// <summary>Reads the latest progress without waiting for the fit to finish.</summary>
    /// <returns>An immutable snapshot. Before training begins its phase is <see cref="BoostingPhase.Waiting"/>.
    /// Consecutive reads can return the same snapshot or skip rounds.</returns>
    public BoostingSnapshot Read() => Volatile.Read(ref _latest);

    internal void Begin(int treeLimit)
    {
        var preparing = new BoostingSnapshot(BoostingPhase.Preparing, treeLimit, 0);
        if (Interlocked.CompareExchange(ref _latest, preparing, s_waiting) != s_waiting)
        {
            throw new InvalidOperationException("A progress monitor belongs to a single boosted tree fit.");
        }
    }

    // Only the thread running the boosting loop publishes, after all work for a round has joined.
    internal void Publish(int trees, double? score = null, int? bestTreeCount = null, double? bestScore = null,
        string? scoreName = null)
    {
        var phase = trees == 0 ? BoostingPhase.InitialPrediction : BoostingPhase.TreeCompleted;
        Volatile.Write(ref _latest, new BoostingSnapshot(phase, _latest.TreeLimit, trees, score, bestTreeCount, bestScore,
            scoreName));
    }

    internal void Complete(int retainedTreeCount)
    {
        var last = _latest;
        Volatile.Write(ref _latest, new BoostingSnapshot(last.Phase, last.TreeLimit, last.CompletedTrees, last.Score,
            last.BestTreeCount, last.BestScore, last.ScoreName, retainedTreeCount));
    }
}
