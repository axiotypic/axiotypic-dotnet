// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>The scores on held-out rows that decided how many trees a classifier keeps, and which one ended the fit.</summary>
public sealed class EarlyStoppingClassificationReport
{
    internal EarlyStoppingClassificationReport(int[] heldOutRows, ValidationScore[] watched, List<double>[] scores,
        int[] bestTreeCounts, ValidationScore? endedBy, NewCategoryCounts newCategories)
    {
        NewCategories = newCategories;
        HeldOutRows = ImmutableCollectionsMarshal.AsImmutableArray(heldOutRows);
        Watched = ImmutableCollectionsMarshal.AsImmutableArray(watched);
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(Array.ConvertAll(scores,
            IReadOnlyList<double> (values) => ReadOnlyListCollection.CreateUnsafe(values)));
        BestTreeCounts = ImmutableCollectionsMarshal.AsImmutableArray(bestTreeCounts);
        EndedBy = endedBy;
    }

    /// <summary>Gets the positions of the held-out rows, in increasing order. No tree used them.</summary>
    public IReadOnlyList<int> HeldOutRows { get; }

    /// <summary>Gets the scores that the fit watched, in the order in which the plan has them.</summary>
    public IReadOnlyList<ValidationScore> Watched { get; }

    /// <summary>Gets a list of values for each score in <see cref="Watched"/>.</summary>
    /// <remarks>In each list, the item at position n is the value with n trees. The first item is the value of the starting
    /// probability alone. The values go on past the best number of trees, up to the last tree that was fitted.</remarks>
    public IReadOnlyList<IReadOnlyList<double>> Scores { get; }

    /// <summary>Gets the number of trees that was best for each score in <see cref="Watched"/>, up to the end of the fit.</summary>
    /// <remarks>The model keeps the number that belongs to <see cref="EndedBy"/>, or the first one if that is null.</remarks>
    public IReadOnlyList<int> BestTreeCounts { get; }

    /// <summary>Gets the score that ended the fit, because it ran out of patience first. It is null if the fit reached the
    /// largest number of trees.</summary>
    public ValidationScore? EndedBy { get; }

    /// <summary>Counts the held-out rows with a category that no training row had. Their scores treat it as missing.</summary>
    public NewCategoryCounts NewCategories { get; }
}
