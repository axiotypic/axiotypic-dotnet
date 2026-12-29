// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>One member of a hierarchical model, identified by positions in its table.</summary>
public sealed class TableTerm
{
    internal TableTerm(CountTable table, int[] positions, int width, HashSet<int> fixedAxes)
    {
        AxisIndices = positions.ToImmutableArray();
        Axes = positions.Select(i => table.Axes[i]).ToImmutableArray();
        ColumnCount = width;
        IsProtected = positions.All(fixedAxes.Contains);
    }

    /// <summary>Gets the original axes of the table in storage order. Empty for the intercept.</summary>
    public IReadOnlyList<TableAxis> Axes { get; }

    /// <summary>Gets the zero-based positions of the axes in the current table.</summary>
    public IReadOnlyList<int> AxisIndices { get; }

    /// <summary>Gets whether this is the constant term.</summary>
    public bool IsIntercept => AxisIndices.Count == 0;

    /// <summary>Gets whether this is the required intercept or part of the fixed margin.</summary>
    public bool IsProtected { get; }

    /// <summary>Gets the number of candidate columns before numerical rank selection.</summary>
    public int ColumnCount { get; }
}
