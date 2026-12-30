// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Counts observations containing category codes absent from the model's training rows.</summary>
/// <remarks>New codes follow the missing direction. Neither NaN nor a known code pooled with missing
/// values counts as new. These counts describe rows, regardless of their weights.</remarks>
public sealed class NewCategoryCounts
{
    internal NewCategoryCounts(int rowCount, int[] byColumn)
    {
        RowCount = rowCount;
        ByColumn = ImmutableCollectionsMarshal.AsImmutableArray(byColumn);
    }

    /// <summary>Gets the number of rows with at least one new code. Each affected row counts once.</summary>
    public int RowCount { get; }

    /// <summary>Gets one count per original feature column, including zero for each numeric column.</summary>
    /// <remarks>A row with new codes in two columns contributes to both counts. Their sum can exceed
    /// <see cref="RowCount"/>.</remarks>
    public IReadOnlyList<int> ByColumn { get; }
}
