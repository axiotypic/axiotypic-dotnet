// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Learning;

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
