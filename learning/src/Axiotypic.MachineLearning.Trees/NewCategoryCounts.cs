// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Counts the rows with a category that a model did not see in its training rows.</summary>
/// <remarks>The model treats such a category as a missing value. A value that is missing is not a new category.</remarks>
public sealed class NewCategoryCounts
{
    internal NewCategoryCounts(int rowCount, int[] byColumn)
    {
        RowCount = rowCount;
        ByColumn = ImmutableCollectionsMarshal.AsImmutableArray(byColumn);
    }

    /// <summary>Gets the number of rows with a new category in at least one column.</summary>
    public int RowCount { get; }

    /// <summary>Gets the number of rows with a new category in each column, in column order. It is 0 for a column that holds
    /// numbers.</summary>
    public IReadOnlyList<int> ByColumn { get; }
}
