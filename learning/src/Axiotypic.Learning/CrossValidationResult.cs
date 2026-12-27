// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>The predictions and scores from a complete validation run.</summary>
public class CrossValidationResult
{
    internal CrossValidationResult(ulong seed, int[] assignments, double[] predictions, double[] foldScores,
        double pooledScore)
    {
        Seed = seed;
        FoldAssignments = Array.AsReadOnly(assignments);
        Predictions = Array.AsReadOnly(predictions);
        FoldScores = Array.AsReadOnly(foldScores);
        // TrainingMean recovers small terms after severe cancellation. A metric
        // may also return NaN or infinity, which must propagate through the mean.
        MeanFoldScore = TensorPrimitives.IsFiniteAll<double>(foldScores)
            ? TrainingMean.Compute(foldScores).Mean
            : SpanPrimitives.Mean<double>(foldScores);
        PooledScore = pooledScore;
    }

    /// <summary>Gets the run seed, including when generated automatically.</summary>
    public ulong Seed { get; }

    /// <summary>
    /// Gets the zero-based index of the fold that held out each source row, or -1 for a row that was only trained on.
    /// </summary>
    /// <remarks>To use the same folds again, pass them to <see cref="Splits.FromAssignments"/>.</remarks>
    public IReadOnlyList<int> FoldAssignments { get; }

    /// <summary>
    /// Gets one held-out prediction per observation, in source order, or NaN for a row that was only trained on.
    /// </summary>
    /// <remarks>For a classifier, each one is the probability of the positive label.</remarks>
    public IReadOnlyList<double> Predictions { get; }

    /// <summary>Gets the score on each held-out partition in fold order.</summary>
    public IReadOnlyList<double> FoldScores { get; }

    /// <summary>Gets the unweighted mean of all fold scores.</summary>
    /// <remarks>NaN if any score is NaN, or if the scores include infinities of opposite signs.</remarks>
    public double MeanFoldScore { get; }

    /// <summary>Gets the score computed once across all held-out predictions in source order.</summary>
    public double PooledScore { get; }
}

/// <summary>The predictions, scores and fitted models from a complete validation run.</summary>
/// <typeparam name="TModel">The type of model fitted by the plan, including any fitted transforms.</typeparam>
public sealed class CrossValidationResult<TModel> : CrossValidationResult
{
    internal CrossValidationResult(ulong seed, int[] assignments, double[] predictions, double[] foldScores,
        double pooledScore, TModel[] foldModels)
        : base(seed, assignments, predictions, foldScores, pooledScore)
    {
        FoldModels = Array.AsReadOnly(foldModels);
    }

    /// <summary>Gets the models used for prediction, in the same order as <see cref="CrossValidationResult.FoldScores"/>.</summary>
    /// <remarks>For a held-out row, its entry in <see cref="CrossValidationResult.FoldAssignments"/> indexes this list.
    /// The list is read-only. It holds the fitted models themselves, without copying them.</remarks>
    public IReadOnlyList<TModel> FoldModels { get; }
}
