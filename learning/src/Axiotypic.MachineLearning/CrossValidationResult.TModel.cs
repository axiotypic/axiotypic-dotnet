// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>The predictions, scores and fitted models from a complete validation run.</summary>
/// <typeparam name="TModel">The type of model fitted by the plan, including any fitted transforms.</typeparam>
public sealed class CrossValidationResult<TModel> : CrossValidationResult
{
    internal CrossValidationResult(ulong seed, int[] assignments, double[] predictions, double[] foldScores,
        double pooledScore, TModel[] foldModels, MetricScores[]? metrics = null, FoldTiming[]? timings = null)
        : base(seed, assignments, predictions, foldScores, pooledScore, metrics, timings)
    {
        FoldModels = ImmutableCollectionsMarshal.AsImmutableArray(foldModels);
    }

    /// <summary>Gets the models used for prediction, in the same order as <see cref="CrossValidationResult.FoldScores"/>.</summary>
    /// <remarks>For a held-out row, its entry in <see cref="CrossValidationResult.FoldAssignments"/> indexes this list.
    /// The list is empty unless model retention was requested. It is read-only. It holds the fitted models themselves, without copying them.</remarks>
    public IReadOnlyList<TModel> FoldModels { get; }
}
