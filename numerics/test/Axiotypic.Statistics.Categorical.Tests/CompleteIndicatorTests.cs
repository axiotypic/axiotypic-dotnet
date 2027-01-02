// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Categorical.Tests.TableReference;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class CompleteIndicatorTests
{
    // Sixteen observations of two factors. The totals are 6, 6, 4 and 3, 5, 4, 4.
    internal static readonly CountTable Pairs = CountTable.Create(Axes(3, 4), [2, 1, 2, 1, 1, 3, 0, 2, 0, 1, 2, 1]);

    [Fact]
    public void C50EachFactorHasOneOneInEveryRow()
    {
        var indicator = Expand(Pairs);
        Assert.Equal((16, 7, 16), (indicator.RowCount, indicator.ColumnCount, indicator.Total));
        Assert.Equal([6, 6, 4, 3, 5, 4, 4], indicator.ColumnTotals.ToArray());
        Assert.Equal([0, 0, 0, 1, 1, 1, 1], indicator.AxisByColumn.ToArray());
        Assert.Equal([0, 1, 2, 0, 1, 2, 3], indicator.LevelByColumn.ToArray());
        Assert.Equal(Pairs.Axes, indicator.Axes);
        for (var column = 0; column < 7; column++)
            Assert.Equal(column, indicator.GetColumn(indicator.AxisByColumn[column], indicator.LevelByColumn[column]));

        var matrix = indicator.ToMatrix();
        Assert.Equal((16, 7), (matrix.RowCount, matrix.ColumnCount));
        for (var row = 0; row < 16; row++)
        {
            Assert.Equal((1, 1), (Enumerable.Range(0, 3).Sum(j => matrix[row, j]), Enumerable.Range(3, 4).Sum(j => matrix[row, j])));
            Assert.All(Enumerable.Range(0, 7), j => Assert.True(matrix[row, j] is 0 or 1));
            foreach (var column in indicator.Columns(row))
                Assert.Equal(1, matrix[row, column]);
        }

        // Each block of the cross-products is a two-way table, or the totals of one factor on a diagonal.
        var products = indicator.CrossProducts();
        long[] expected =
        [
            6, 0, 0, 2, 1, 2, 1,
            0, 6, 0, 1, 3, 0, 2,
            0, 0, 4, 0, 1, 2, 1,
            2, 1, 0, 3, 0, 0, 0,
            1, 3, 1, 0, 5, 0, 0,
            2, 0, 2, 0, 0, 4, 0,
            1, 2, 1, 0, 0, 0, 4,
        ];
        for (var j = 0; j < 7; j++)
        {
            for (var k = 0; k < 7; k++)
            {
                Assert.Equal(expected[7 * j + k], products[j, k]);
                Assert.Equal(expected[7 * j + k], Enumerable.Range(0, 16).Sum(row => matrix[row, j] * matrix[row, k]));
            }
        }
    }

    [Fact]
    public void TheAxesCannotBeReplacedThroughTheCollection()
    {
        var indicator = CompleteIndicator.FromTable(Pairs);
        if (indicator.Axes is System.Collections.ICollection collection)
            Assert.Throws<NotSupportedException>(() => collection.SyncRoot);
        if (indicator.Axes is IList<TableAxis> list)
            Assert.Throws<NotSupportedException>(() => list[0] = Pairs.Axes[1]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1024)]
    public void FromTableAllocatesLittleBeyondTheIndicator(int step)
    {
        var counts = new long[64 * 64 * 8];
        for (var i = 0; i < counts.Length; i += step)
            counts[i] = i + 1;
        var table = CountTable.Create(Axes(64, 64, 8), counts);

        // One row index per cell, three columns and a frequency per occupied cell, plus the axis lookups.
        var bytes = counts.Length * sizeof(int) + counts.Length / step * (3 * sizeof(int) + sizeof(long));
        Assert.InRange(AllocationCounter.Allocated(() => CompleteIndicator.FromTable(table)), bytes, bytes + 8_192);
    }

    [Fact]
    public void AFrequencyStandsForRepeatedRows()
    {
        var expanded = Expand(Pairs);
        var table = CompleteIndicator.FromTable(Pairs);
        // Two of the twelve cells have no counts.
        Assert.Equal((10, 7, 16), (table.RowCount, table.ColumnCount, table.Total));
        Assert.Equal([2, 1, 2, 1, 1, 3, 2, 1, 2, 1], table.Frequencies.ToArray());
        Assert.Equal([0, 1, 2, 3, 4, 5, -1, 6, -1, 7, 8, 9], table.RowByInput.ToArray());

        var merged = expanded.Merge();
        Same(table, merged);
        // Rows 0 and 1 are the two observations in the first cell.
        Assert.Equal([0, 0, 1, 2, 2, 3, 4, 5, 5, 5, 6, 6, 7, 8, 8, 9], merged.RowByInput.ToArray());
        Same(merged, merged.Merge());

        // Rows keep the order in which they first appear, and frequencies in the data add up.
        var rows = CompleteIndicator.FromRows(Axes(2, 2), [1, 1, 0, 1, 1, 1, 0, 0], [5, 1, 2, 4]).Merge();
        Assert.Equal([7, 1, 4], rows.Frequencies.ToArray());
        Assert.Equal([0, 1, 0, 2], rows.RowByInput.ToArray());
        Assert.Equal([1, 3], rows.Columns(0).ToArray());
        Assert.Equal([5, 7, 4, 8], rows.ColumnTotals.ToArray());

        static void Same(CompleteIndicator first, CompleteIndicator second)
        {
            Assert.Equal(first.Frequencies.ToArray(), second.Frequencies.ToArray());
            Assert.Equal(first.ColumnTotals.ToArray(), second.ColumnTotals.ToArray());
            for (var row = 0; row < first.RowCount; row++)
                Assert.Equal(first.Columns(row).ToArray(), second.Columns(row).ToArray());
            var (one, two) = (first.CrossProducts(), second.CrossProducts());
            for (var j = 0; j < first.ColumnCount; j++)
            {
                for (var k = 0; k < first.ColumnCount; k++)
                    Assert.Equal(one[j, k], two[j, k]);
            }
        }
    }

    [Fact]
    public void ARowWithAMissingLevelFollowsTheChoice()
    {
        // Three factors with two levels each. The second row lacks B, and the fourth lacks B and C.
        var axes = Axes(2, 2, 2);
        int[] levels = [0, 1, 1, 1, -1, 0, 1, 0, 0, 0, -1, -1];
        long[] frequencies = [3, 1, 2, 5];
        var error = Assert.Throws<ArgumentException>("levels", () => CompleteIndicator.FromRows(axes, levels, frequencies));
        Assert.StartsWith("Row 1 lacks a level for axis 1.", error.Message, StringComparison.Ordinal);

        var omitted = CompleteIndicator.FromRows(axes, levels, frequencies, MissingLevelHandling.OmitRow);
        Assert.Equal((2, 6, 5), (omitted.RowCount, omitted.ColumnCount, omitted.Total));
        Assert.Equal([0, -1, 1, -1], omitted.RowByInput.ToArray());
        Assert.Equal([3, 2], omitted.Frequencies.ToArray());
        Assert.Equal([1, 2, 4], omitted.Columns(1).ToArray());

        // A has every level known, so only B and C get a category.
        var added = CompleteIndicator.FromRows(axes, levels, frequencies, MissingLevelHandling.AddCategory);
        Assert.Equal((4, 8, 11), (added.RowCount, added.ColumnCount, added.Total));
        Assert.Equal([0, 0, 1, 1, 1, 2, 2, 2], added.AxisByColumn.ToArray());
        Assert.Equal([0, 1, 0, 1, -1, 0, 1, -1], added.LevelByColumn.ToArray());
        Assert.Equal([0, 4, 7], added.Columns(3).ToArray());
        Assert.Equal([8, 3, 2, 3, 6, 3, 3, 5], added.ColumnTotals.ToArray());
        Assert.Equal((4, 7), (added.GetColumn(1, -1), added.GetColumn(2, -1)));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => added.GetColumn(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => added.GetColumn(1, 2));
        Assert.Equal([0, 1, 2, 3], added.Merge().RowByInput.ToArray());

        // The choice has no effect if nothing is missing.
        var full = CompleteIndicator.FromRows(axes, levels.AsSpan(0, 3), missing: MissingLevelHandling.AddCategory);
        Assert.Equal((1, 6, 1), (full.RowCount, full.ColumnCount, full.Total));
        Assert.Throws<ArgumentException>("levels",
            () => CompleteIndicator.FromRows(axes, levels.AsSpan(3, 3), missing: MissingLevelHandling.OmitRow));
    }

    [Fact]
    public void InvalidDataAreRefused()
    {
        var axes = Axes(2, 3);
        Assert.Throws<ArgumentNullException>("table", () => CompleteIndicator.FromTable(null!));
        Assert.Throws<ArgumentException>("table", () => CompleteIndicator.FromTable(CountTable.Create(axes, new long[6])));
        Assert.Throws<ArgumentNullException>("axes", () => CompleteIndicator.FromRows(null!, [0, 0]));
        Assert.Throws<ArgumentException>("axes", () => CompleteIndicator.FromRows([], [0, 0]));
        Assert.Throws<ArgumentException>("axes", () => CompleteIndicator.FromRows([axes[0], null!], [0, 0]));
        Assert.Throws<ArgumentException>("axes", () => CompleteIndicator.FromRows([axes[0], axes[0]], [0, 0]));
        Assert.Throws<ArgumentException>("levels", () => CompleteIndicator.FromRows(axes, []));
        Assert.Throws<ArgumentException>("levels", () => CompleteIndicator.FromRows(axes, [0, 0, 1]));
        Assert.Throws<ArgumentException>("frequencies", () => CompleteIndicator.FromRows(axes, [0, 0, 1, 1], [1]));
        Assert.Throws<ArgumentOutOfRangeException>("missing", () => CompleteIndicator.FromRows(axes, [0, 0], missing: (MissingLevelHandling)3));
        foreach (var level in new[] { -2, 3 })
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>("levels", () => CompleteIndicator.FromRows(axes, [0, 0, 1, level]));
            Assert.StartsWith("Row 1 has no such level for axis 1", error.Message, StringComparison.Ordinal);
        }

        foreach (var frequency in new long[] { 0, -1 })
            Assert.Throws<ArgumentOutOfRangeException>("frequencies", () => CompleteIndicator.FromRows(axes, [0, 0, 1, 1], [1, frequency]));
        Assert.Throws<OverflowException>(() => CompleteIndicator.FromRows(axes, [0, 0, 1, 1], [long.MaxValue, 1]));

        var indicator = CompleteIndicator.FromRows(axes, [0, 0, 1, 1]);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => indicator.Columns(2));
        Assert.Throws<ArgumentOutOfRangeException>("row", () => indicator.Columns(-1));
        Assert.Throws<ArgumentOutOfRangeException>("axis", () => indicator.GetColumn(2, 0));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => indicator.GetColumn(0, 2));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => indicator.GetColumn(0, int.MinValue));

        // The caller's arrays are copied.
        var name = axes[0];
        (axes[0], axes[1]) = (axes[1], axes[0]);
        Assert.Same(name, indicator.Axes[0]);
    }

    // One row for each observation, in the order of the cells.
    internal static CompleteIndicator Expand(CountTable table)
    {
        var levels = new List<int>();
        for (var cell = 0; cell < table.Counts.Length; cell++)
        {
            for (var i = 0; i < table.Counts[cell]; i++)
                levels.AddRange(table.GetCoordinates(cell));
        }

        return CompleteIndicator.FromRows([.. table.Axes], [.. levels]);
    }
}
