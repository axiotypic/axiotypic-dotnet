// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>The scores on held-out rows that decided how many trees a model keeps.</summary>
public sealed class EarlyStoppingReport
{
    internal EarlyStoppingReport(int[] heldOutRows, List<double>[] scores, NewCategoryCounts newCategories)
    {
        NewCategories = newCategories;
        HeldOutRows = ImmutableCollectionsMarshal.AsImmutableArray(heldOutRows);
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(Array.ConvertAll(scores,
            IReadOnlyList<double> (values) => ReadOnlyListCollection.CreateUnsafe(values)));
    }

    /// <summary>Gets the positions of the held-out rows, in increasing order. No tree used them.</summary>
    public IReadOnlyList<int> HeldOutRows { get; }

    /// <summary>Gets a list of scores for each metric, in the order in which the plan has them.</summary>
    /// <remarks>In each list, the item at position n is the score with n trees. The first item is the score of the starting
    /// value alone. The scores go on past the best number of trees, up to the last tree that was fitted.</remarks>
    public IReadOnlyList<IReadOnlyList<double>> Scores { get; }

    /// <summary>Counts the held-out rows with a category that no training row had. Their scores treat it as missing.</summary>
    public NewCategoryCounts NewCategories { get; }
}
