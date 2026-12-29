// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Collections.Generic;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Records the held-out scores used to choose how many regression trees to keep.</summary>
/// <remarks>Only the first metric selects the model. The earliest round with the best score wins.
/// Use other rows for a separate estimate of prediction error.</remarks>
public sealed class EarlyStoppingReport
{
    internal EarlyStoppingReport(int[] heldOutRows, List<double>[] scores, NewCategoryCounts newCategories)
    {
        NewCategories = newCategories;
        HeldOutRows = ImmutableCollectionsMarshal.AsImmutableArray(heldOutRows);
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(Array.ConvertAll(scores,
            IReadOnlyList<double> (values) => ReadOnlyListCollection.CreateUnsafe(values)));
    }

    /// <summary>Gets the zero-based indices of the held-out rows in increasing order within the data passed to this fit.</summary>
    public IReadOnlyList<int> HeldOutRows { get; }

    /// <summary>Gets the score history of each metric in the order supplied to the plan.</summary>
    /// <remarks><c>Scores[m][n]</c> is metric <c>m</c> after <c>n</c> trees. Entry zero scores the
    /// starting value. Later entries include rounds discarded by early stopping. For a fitted
    /// <c>model</c>, <c>Scores[0][model.TreeCount]</c> is the selected score.</remarks>
    public IReadOnlyList<IReadOnlyList<double>> Scores { get; }

    /// <summary>Gets the counts of held-out rows with codes absent from the training rows.
    /// These codes follow the missing direction during scoring.</summary>
    public NewCategoryCounts NewCategories { get; }
}
