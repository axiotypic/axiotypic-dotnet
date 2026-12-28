// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableProjectionTests
{
    [Fact]
    public void UnequalAxisLengthsPreserveTheOriginalStrideAndProjectedTotals()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1, 2]);
        var c = TableAxis.Create<int>("c", [0, 1, 2, 3]);
        var table = CountTable.Create([a, b, c], Enumerable.Range(1, 24).Select(i => (long)i).ToArray());
        var moved = table.Reorder(c, a, b);
        for (var i = 0; i < 24; i++)
        {
            var destination = i % 4 * 6 + i / 12 * 3 + i / 4 % 3;
            Assert.Equal(destination, moved.OriginalCellMap[i]);
            Assert.Equal(i + 1, moved.Counts[destination]);
        }

        long[] expected = [15, 51, 18, 54, 21, 57, 24, 60];
        Assert.Equal(expected, moved.Margin(c, a));
        Assert.Equal(expected, table.Project(c, a).Counts.ToArray());
        Assert.Equal(expected, SamplingPlan.FixedBy(a, c).Apply(moved).FixedTotals.ToArray());
    }

    [Fact]
    public void C01IndependentFrequenciesGiveTheSameConditionalAndMarginalProportions()
    {
        var a = TableAxis.Create<int>("a", [1, 2, 3]);
        var b = TableAxis.Create<int>("b", [1, 2, 3]);
        var table = CountTable.Create([a, b], [6, 2, 12, 15, 5, 30, 9, 3, 18]);
        Assert.Equal([100L], table.Margin());
        Assert.Equal([20L, 50L, 30L], table.Margin(a));
        Assert.Equal([30L, 10L, 60L], table.Margin(b));
        for (var i = 0; i < 9; i++)
            Assert.Equal(table.Counts[i] * table.Total, table.Margin(a)[i / 3] * table.Margin(b)[i % 3]);
    }

    [Fact]
    public void C08CollapsingTheStrataReversesBothComparisons()
    {
        var stratum = TableAxis.Create<int>("stratum", [1, 2]);
        var group = TableAxis.Create<string>("group", ["a", "b"]);
        var outcome = TableAxis.Create<string>("outcome", ["no", "yes"]);
        var table = CountTable.Create([stratum, group, outcome], [2, 8, 9, 21, 18, 12, 7, 3]);
        var totals = table.Margin(stratum, group);
        Assert.Equal([10L, 30L, 30L, 10L], totals);
        for (var i = 0; i < 4; i += 2)
            Assert.True(table.Counts[2 * i + 1] * totals[i + 1] > table.Counts[2 * i + 3] * totals[i]);

        var collapsed = table.Project(group, outcome);
        Assert.Equal([20L, 20L, 16L, 24L], collapsed.Counts.ToArray());
        Assert.Equal([40L, 40L], collapsed.Margin(group));
        Assert.True(collapsed.Counts[1] < collapsed.Counts[3]);
    }

    [Fact]
    public void C09EveryPermutationRetainsAllCellsAndProjectsInTheRequestedOrder()
    {
        var a = TableAxis.Create<string>("rollover", ["no", "yes"]);
        var b = TableAxis.Create<string>("ejection", ["no", "yes"]);
        var c = TableAxis.Create<string>("severity", ["less severe", "severe"]);
        var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);

        // The pair margins alone cannot detect changes with alternating signs. Read the synthetic profiles by key.
        (string Rollover, string Ejection, int Severe, int Trials)[] profiles =
        [
            ("yes", "no", 19, 51), ("no", "yes", 29, 63), ("yes", "yes", 37, 65), ("no", "no", 9, 55),
        ];
        string[] severity = ["severe", "less severe"];
        var frame = ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create(profiles.SelectMany(p => new[] { p.Rollover, p.Rollover }).ToArray(), "rollover"),
            ReadOnlySeries.Create(profiles.SelectMany(p => new[] { p.Ejection, p.Ejection }).ToArray(), "ejection"),
            ReadOnlySeries.Create(profiles.SelectMany(_ => severity).ToArray(), "severity"),
            ReadOnlySeries.Create(profiles.SelectMany(p => new[] { p.Severe, p.Trials - p.Severe }).ToArray(), "n"));
        var keyed = CountTable.FromCells(frame, [a, b, c], "n");
        Assert.Equal(table.Counts.ToArray(), keyed.Counts.ToArray());
        Assert.Equal([5, 4, 3, 2, 7, 6, 1, 0], keyed.SourceRowMap.ToArray());

        TableAxis[][] orders = [[a, b, c], [a, c, b], [b, a, c], [b, c, a], [c, a, b], [c, b, a]];
        foreach (var order in orders)
        {
            var moved = keyed.Reorder(order);
            Assert.Equal(order, moved.Axes);
            Assert.Equal([55L, 51L, 63L, 65L], moved.Margin(b, a));
            Assert.Equal([80L, 60L, 38L, 56L], moved.Project(c, a).Counts.ToArray());
            Assert.Equal([78L, 28L, 62L, 66L], moved.Margin(b, c));
            Assert.Equal(table.Counts.ToArray(), moved.Reorder(a, b, c).Counts.ToArray());
            var projected = moved.Project(c, a).Reorder(a, c);
            Assert.Equal(table.Axes, projected.OriginalAxes);
            Assert.Equal([3, 2, 1, 0, 3, 2, 1, 0], projected.SourceRowMap.ToArray());
            for (var i = 0; i < 8; i++)
            {
                Assert.Equal(table.Counts[i], moved.Counts[moved.OriginalCellMap[i]]);
                Assert.Equal(2 * (i / 4) + i % 2, projected.OriginalCellMap[i]);
            }
        }
    }

    [Fact]
    public void SelectingAnAxisByItsKeysPreservesTheOriginalAxisAndLabel()
    {
        var a = TableAxis.Create<int>("a", [1, 2], label: "Original");
        var b = TableAxis.Create<int>("b", [1, 2]);
        var table = CountTable.Create([a, b], [1, 2, 3, 4]);
        var selector = TableAxis.Create<int>("a", [1, 2], label: "Other");
        Assert.Same(a, table.Project(selector).Axes[0]);
        Assert.Same(a, table.Reorder(b, selector).Axes[1]);
    }

    [Fact]
    public void C29ProjectionKeepsOnlyExclusionsSharedByEveryContributor()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var c = TableAxis.Create<int>("c", [0, 1]);
        var d = TableAxis.Create<int>("d", [0, 1]);
        var mask = CellMask.Create(Enumerable.Range(0, 16).Select(i => i != 3 && i != 11).ToArray());
        var table = CountTable.Create([a, b, c, d], new long[16], mask);
        var moved = table.Reorder(d, b, a, c);
        for (var i = 0; i < 16; i++)
            Assert.Equal(mask[i], moved.Support[moved.OriginalCellMap[i]]);
        var projected = moved.Project(b, c, d);
        Assert.Equal([0, 1, 2, 4, 5, 6, 7], SamplingPlan.Poisson.Apply(projected).ActiveCells.ToArray());
        var merged = projected.Project(c, d);
        Assert.True(merged.Support[3]);
        Assert.Equal(0, merged.Counts[3]);
    }

    [Fact]
    public void ReorderCannotLoseAxesAndProjectCannotInventOrRepeatThem()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var b = TableAxis.Create<int>("b", [1, 2]);
        var table = CountTable.Create([a, b], [1, 2, 3, 4]);
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Reorder(b));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Project());
        Assert.Throws<ArgumentException>(() => table.Margin(a, a));
        Assert.Throws<ArgumentException>(() => table.Project(TableAxis.Create<int>("c", [1, 2])));
        Assert.Throws<ArgumentException>(() => table.Reorder(b, TableAxis.Create<int>("a", [2, 1])));
    }
}
