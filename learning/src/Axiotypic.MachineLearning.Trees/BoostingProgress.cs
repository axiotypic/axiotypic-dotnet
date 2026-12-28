// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Reports the latest completed round of a single boosted tree fit.</summary>
/// <remarks>
/// Pass a fresh monitor to FitWithProgress. Any number of readers can poll it without taking part in training.
/// The monitor keeps no history, inputs or model. The last publication remains available after cancellation or failure.
/// </remarks>
public sealed class BoostingProgress
{
    private static readonly BoostingSnapshot s_waiting = new(BoostingPhase.Waiting, 0, 0);
    private BoostingSnapshot _latest = s_waiting;

    /// <summary>Returns the latest immutable snapshot. A reader can skip intermediate rounds.</summary>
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
    internal void Publish(int trees, double? score = null, int? bestTreeCount = null, double? bestScore = null)
    {
        var phase = trees == 0 ? BoostingPhase.InitialPrediction : BoostingPhase.TreeCompleted;
        Volatile.Write(ref _latest, new BoostingSnapshot(phase, _latest.TreeLimit, trees, score, bestTreeCount, bestScore));
    }
}
