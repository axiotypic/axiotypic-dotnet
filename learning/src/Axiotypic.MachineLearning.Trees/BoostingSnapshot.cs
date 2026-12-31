// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Describes one instant in a boosted tree fit, including any completed rounds.</summary>
/// <remarks>Round zero uses the starting prediction alone. Scores and best rounds always refer to the
/// first early stopping metric. Without early stopping the score and retained tree count properties stay null.</remarks>
public sealed class BoostingSnapshot
{
    internal BoostingSnapshot(BoostingPhase phase, int treeLimit, int completedTrees, double? score = null,
        int? bestTreeCount = null, double? bestScore = null, string? scoreName = null,
        int? retainedTreeCount = null)
    {
        Phase = phase;
        TreeLimit = treeLimit;
        CompletedTrees = completedTrees;
        Score = score;
        BestTreeCount = bestTreeCount;
        BestScore = bestScore;
        ScoreName = scoreName;
        RetainedTreeCount = retainedTreeCount;
    }

    /// <summary>Gets the last step the fit reported. Only the fit itself reports success or failure.</summary>
    public BoostingPhase Phase { get; }

    /// <summary>Gets the maximum number of trees requested, or zero while waiting.</summary>
    public int TreeLimit { get; }

    /// <summary>Gets the number of finished trees, including any that early stopping discards.</summary>
    public int CompletedTrees { get; }

    /// <summary>Gets the name of the first metric, or null before scoring or without early stopping.</summary>
    public string? ScoreName { get; }

    /// <summary>Gets the number of trees the model kept after early stopping, or null before the fit
    /// finishes or without early stopping.</summary>
    public int? RetainedTreeCount { get; }

    /// <summary>Gets the latest value of the first held-out metric, or null before scoring or without early stopping.</summary>
    public double? Score { get; }

    /// <summary>Gets the first round with the best score so far, or null before scoring or without early stopping.</summary>
    /// <remarks>Zero means the starting prediction is best. With early stopping the final value equals
    /// <see cref="BoostedTreesRegressionModel.TreeCount"/> for regression. A classifier can keep a different number
    /// of trees if another metric ends the fit. See <see cref="BoostedTreesClassificationModel.TreeCount"/> and
    /// <see cref="EarlyStoppingClassificationReport.EndedBy"/>.</remarks>
    public int? BestTreeCount { get; }

    /// <summary>Gets the best value of the first held-out metric so far, or null before scoring or without early stopping.</summary>
    public double? BestScore { get; }
}
