// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Holds the features of many rows in one byte per value, ready to fit boosted trees.</summary>
/// <remarks>
/// Create a table with <see cref="BinnedTableBuilder"/>. It replaces each number by one of up to 254 ranges and each
/// category by a position in a list, and keeps no original values. Every fit and every validation fold reads the same
/// table, so the features need about <c>RowCount × ColumnCount</c> bytes once.
/// <para>The table cannot change, and several threads can use it at the same time.</para>
/// </remarks>
public sealed class BinnedTable
{
    internal BinnedTable(int rowCount, BinnedColumn[] columns)
    {
        RowCount = rowCount;
        Columns = columns;
        CategoryPositions = Enumerable.Range(0, columns.Length).Where(column => columns[column].Categories is not null)
            .ToImmutableArray();
    }

    /// <summary>Gets the number of rows in every column.</summary>
    public int RowCount { get; }

    /// <summary>Gets the number of columns. A fitted model needs this many features per row.</summary>
    public int ColumnCount => Columns.Length;

    /// <summary>Gets the zero-based positions of the columns that hold categories, in increasing order.</summary>
    public IReadOnlyList<int> CategoryPositions { get; }

    internal BinnedColumn[] Columns { get; }

    // Checks that a plan and its data suit the table.
    internal static void Check(BinnedTable table, RegressionTreeRegressor tree, double[] targets, double[]? weights)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(targets);
        var marked = tree.Categories?.Columns ?? [];
        if (!marked.SequenceEqual(table.CategoryPositions))
        {
            throw new ArgumentException($"The plan marks the category columns [{string.Join(", ", marked)}], but the table has "
                + $"[{string.Join(", ", table.CategoryPositions)}].", nameof(table));
        }

        if (targets.Length != table.RowCount)
        {
            throw new ArgumentException($"Supply one target per row. The table has {table.RowCount} rows, but there are "
                + $"{targets.Length} targets.", nameof(targets));
        }

        if (weights is not null)
        {
            RowWeights.Check(weights, table.RowCount);
        }
    }
}
