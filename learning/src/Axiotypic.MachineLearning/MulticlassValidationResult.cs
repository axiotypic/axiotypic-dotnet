// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>The held-out class probabilities and scores from a validation run.</summary>
/// <remarks>Every declared class keeps its column in the probabilities and its row and column in each confusion matrix,
/// even if no held-out row of a fold has that class.</remarks>
public sealed class MulticlassValidationResult
{
    private readonly double[] _probabilities;

    internal MulticlassValidationResult(ulong seed, ClassLabels classes, int[] assignments, double[] probabilities,
        double[] foldLogLosses, MulticlassConfusionMatrix[] foldDecisions, double pooledLogLoss,
        MulticlassConfusionMatrix pooledDecisions)
    {
        Seed = seed;
        Classes = classes;
        FoldAssignments = ImmutableCollectionsMarshal.AsImmutableArray(assignments);
        _probabilities = probabilities;
        FoldLogLosses = ImmutableCollectionsMarshal.AsImmutableArray(foldLogLosses);
        FoldDecisions = ImmutableCollectionsMarshal.AsImmutableArray(foldDecisions);
        MeanFoldLogLoss = CrossValidationResult.Mean(foldLogLosses);
        PooledLogLoss = pooledLogLoss;
        PooledDecisions = pooledDecisions;
    }

    /// <summary>Gets the run seed, including when generated automatically.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the declared classes, in the order of the probability columns.</summary>
    public ClassLabels Classes { get; }

    /// <summary>Gets the zero-based index of the fold that held out each source row, or -1 for a row that was only trained
    /// on.</summary>
    /// <remarks>To use the same folds again, pass them to <see cref="Splits.FromAssignments"/>.</remarks>
    public IReadOnlyList<int> FoldAssignments { get; }

    /// <summary>Gets the held-out probabilities, with one row per source row and one column per class.</summary>
    /// <remarks>A row that was only trained on holds NaN. The view borrows storage from this result and does not allow
    /// writes.</remarks>
    public ReadOnlyTensorSpan<double> Probabilities => new(_probabilities, [FoldAssignments.Count, Classes.Count]);

    /// <summary>Reads the held-out probabilities for one source row without copying them.</summary>
    /// <param name="row">Zero-based source row.</param>
    /// <returns>One probability per class in the declared order, or NaN for each class if the row was only trained
    /// on.</returns>
    /// <exception cref="ArgumentOutOfRangeException">There is no such row.</exception>
    public ReadOnlySpan<double> GetProbabilities(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, FoldAssignments.Count);
        return _probabilities.AsSpan(row * Classes.Count, Classes.Count);
    }

    /// <summary>Gets the log loss on the held-out rows of each fold, in fold order.</summary>
    /// <remarks>A loss is infinite if the model gave the probability 0 to a class that occurred. It is NaN if every
    /// held-out row of the fold has a scoring weight of 0.</remarks>
    public IReadOnlyList<double> FoldLogLosses { get; }

    /// <summary>Gets the unweighted mean of the fold losses. It is NaN if any of them is.</summary>
    public double MeanFoldLogLoss { get; }

    /// <summary>Gets the log loss computed once across all held-out rows.</summary>
    public double PooledLogLoss { get; }

    /// <summary>Gets the confusion matrix of each fold, in fold order, with the actual classes on the rows.</summary>
    public IReadOnlyList<MulticlassConfusionMatrix> FoldDecisions { get; }

    /// <summary>Gets the confusion matrix of all held-out rows, with the actual classes on the rows.</summary>
    /// <remarks>Its <see cref="MulticlassConfusionMatrix.Accuracy"/> is the accuracy across all held-out rows.</remarks>
    public MulticlassConfusionMatrix PooledDecisions { get; }
}
