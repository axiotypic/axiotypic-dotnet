// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Records the held-out scores and the rule that selected the classifier's tree count.</summary>
/// <remarks>Each score tracks its own best round. Only the first score selects the model
/// unless <see cref="EarlyStoppingClassifier.StopOnAnyScore"/> is true.</remarks>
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

    /// <summary>Gets the zero-based indices of the held-out rows in increasing order within the data passed to this fit.</summary>
    public IReadOnlyList<int> HeldOutRows { get; }

    /// <summary>Gets the measures in the order used to resolve ties when several run out of patience together.</summary>
    public IReadOnlyList<ValidationScore> Watched { get; }

    /// <summary>Gets a score history for each measure in <see cref="Watched"/>.</summary>
    /// <remarks><c>Scores[m][n]</c> gives measure <c>m</c> after <c>n</c> trees. Entry zero scores
    /// the starting probability. Later entries include all completed rounds, even those discarded.</remarks>
    public IReadOnlyList<IReadOnlyList<double>> Scores { get; }

    /// <summary>Gets the earliest round with the best value of each measure, in <see cref="Watched"/> order.</summary>
    /// <remarks>The model keeps the count for <see cref="EndedBy"/>, or the first count when that property is null.
    /// A count of zero means the starting probability was best.</remarks>
    public IReadOnlyList<int> BestTreeCounts { get; }

    /// <summary>Gets the measure that stopped training, or null if training reached
    /// the tree limit without meeting the stopping condition.</summary>
    public ValidationScore? EndedBy { get; }

    /// <summary>Gets the counts of held-out rows with codes absent from the training rows.
    /// These codes follow the missing direction during scoring.</summary>
    public NewCategoryCounts NewCategories { get; }
}
