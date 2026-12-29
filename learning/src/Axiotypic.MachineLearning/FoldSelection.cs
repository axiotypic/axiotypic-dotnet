// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>The choice made using only the training rows of one outer fold.</summary>
public sealed class FoldSelection
{
    internal FoldSelection(int[] testRows, ulong seed, int bestIndex, PlanScores[] scores)
    {
        TestRows = ImmutableCollectionsMarshal.AsImmutableArray(testRows);
        Seed = seed;
        BestIndex = bestIndex;
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(scores);
    }

    /// <summary>Gets the zero-based source indices held out of this search, in input order.</summary>
    public IReadOnlyList<int> TestRows { get; }

    /// <summary>Gets the seed used for this inner split, the candidate fits and the refit.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the zero-based position of the winning plan in the supplied list.</summary>
    public int BestIndex { get; }

    /// <summary>Gets this fold's chosen rule, or null when the search did not tune a threshold.</summary>
    public LabelRule? LabelRule => Scores[BestIndex].Thresholds?.LabelRule;

    /// <summary>Gets the inner scores in candidate order. These scores helped choose the plan.</summary>
    public IReadOnlyList<PlanScores> Scores { get; }
}
