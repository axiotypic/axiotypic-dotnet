// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>The choice made using only the training rows of one outer split.</summary>
public sealed class RepeatedFoldSelection
{
    internal RepeatedFoldSelection(int repetition, int split, ulong seed, int bestIndex, RepeatedPlanScores[] scores)
    {
        Repetition = repetition;
        Split = split;
        Seed = seed;
        BestIndex = bestIndex;
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(scores);
    }

    /// <summary>Gets the zero-based outer repetition.</summary>
    public int Repetition { get; }

    /// <summary>Gets the zero-based split within that repetition. Its rows are in <c>Outer.Repetitions[Repetition].Splits[Split]</c>.</summary>
    public int Split { get; }

    /// <summary>Gets the root seed for the inner repetitions and the seed of the outer refit.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the zero-based index of the plan selected for this split.</summary>
    public int BestIndex { get; }

    /// <summary>Gets inner scores in candidate order. Inner predictions and models are discarded.</summary>
    public IReadOnlyList<RepeatedPlanScores> Scores { get; }
}
