// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;
using Axiotypic.Content;

namespace Axiotypic.MachineLearning;

/// <summary>All test predictions and scores from one or more repetitions of a validation rule.</summary>
/// <typeparam name="TModel">The fitted model type.</typeparam>
/// <remarks>Each repetition has equal weight. Undefined scores propagate. Repeated predictions of the
/// same row are dependent, so these averages do not supply independent observations for inference.</remarks>
public sealed class RepeatedValidationResult<TModel> : IContentSource
{
    internal RepeatedValidationResult(ulong seed, ValidationRepetition<TModel>[] repetitions,
        List<TestPrediction> predictions, int[] testCounts, LabelRule? labels)
    {
        Labels = labels;
        Seed = seed;
        Repetitions = ImmutableCollectionsMarshal.AsImmutableArray(repetitions);
        Predictions = ReadOnlyListCollection.CreateUnsafe(predictions);
        TestCounts = ImmutableCollectionsMarshal.AsImmutableArray(testCounts);
        MeanPooledScore = CrossValidationResult.Mean(Array.ConvertAll(repetitions, run => run.PooledScore));
        MeanFoldScore = CrossValidationResult.Mean(Array.ConvertAll(repetitions, run => run.MeanFoldScore));
    }

    // Plans and splits share these two labels. They can differ in the threshold, so only the labels are public.
    internal LabelRule? Labels { get; }

    /// <summary>Gets the label that the probabilities are about, or null unless the plan is a classifier for two
    /// labels.</summary>
    /// <remarks>Scores count this label as 1 and the other as 0. Plans chosen for different splits can have different
    /// thresholds.</remarks>
    public double? PositiveLabel => Labels?.PositiveLabel;

    /// <summary>Gets the other label, or null unless the plan is a classifier for two labels.</summary>
    public double? NegativeLabel => Labels?.NegativeLabel;

    /// <summary>Gets the seed of the whole run, including when generated automatically.</summary>
    public ulong Seed { get; }

    /// <summary>Gets each repetition in draw order, including its splits, seed and scores.</summary>
    public IReadOnlyList<ValidationRepetition<TModel>> Repetitions { get; }

    /// <summary>Gets every test prediction in repetition, split and test row order.</summary>
    public IReadOnlyList<TestPrediction> Predictions { get; }

    /// <summary>Gets the number of test predictions per source row, including zero for never-tested rows.</summary>
    public IReadOnlyList<int> TestCounts { get; }

    /// <summary>Gets the mean of the primary pooled scores, one per repetition.</summary>
    public double MeanPooledScore { get; }

    /// <summary>Gets the mean of the repetitions' mean primary split scores.</summary>
    public double MeanFoldScore { get; }

    /// <summary>Shows pooled and mean fold scores by repetition, then means over all repetitions.</summary>
    public RichContent ToContent(ContentOptions options) => SelectionContent.Repetitions(options, Repetitions, null, Labels);

    /// <summary>Writes the scores as plain text with the invariant culture and default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
