// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>One draw of the splits and the scores from fitting a plan on each of them.</summary>
/// <typeparam name="TModel">The fitted model type.</typeparam>
public sealed class ValidationRepetition<TModel>
{
    internal ValidationRepetition(ulong seed, IReadOnlyList<RowSplit> splits, MetricScores[] metrics,
        TModel[] models, FoldTiming[] timings)
    {
        Seed = seed;
        Splits = splits;
        Metrics = ImmutableCollectionsMarshal.AsImmutableArray(metrics);
        FoldModels = ImmutableCollectionsMarshal.AsImmutableArray(models);
        Timings = ImmutableCollectionsMarshal.AsImmutableArray(timings);
    }

    /// <summary>Gets the seed used for the draw and for every fit in this repetition.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the rows of each split. Their counts include rows with weight zero.</summary>
    /// <remarks>For an adapted rule or forward sequence, indexing builds that split's two arrays in source order.</remarks>
    public IReadOnlyList<RowSplit> Splits { get; }

    /// <summary>Gets every measure, primary first, with its split scores and pooled score.</summary>
    public IReadOnlyList<MetricScores> Metrics { get; }

    /// <summary>Gets the primary score on one prediction per tested row in source order.</summary>
    /// <remarks>If several splits test the same row, this score uses the mean of its predictions.</remarks>
    public double PooledScore => Metrics[0].PooledScore.Value;

    /// <summary>Gets the unweighted mean of the primary scores of the splits.</summary>
    public double MeanFoldScore => Metrics[0].MeanFoldScore;

    /// <summary>Gets the fitted models in split order, or an empty list unless requested.</summary>
    public IReadOnlyList<TModel> FoldModels { get; }

    /// <summary>Gets the timings in split order, or an empty list unless requested.</summary>
    public IReadOnlyList<FoldTiming> Timings { get; }
}
