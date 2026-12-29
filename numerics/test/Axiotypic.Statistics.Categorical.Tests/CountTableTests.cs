// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class CountTableTests
{
    [Fact]
    public void AxesCannotBeReplacedThroughTheCollection()
    {
        var axis = TableAxis.Create<int>("a", [0, 1]);
        var table = CountTable.Create([axis], [1, 2]);
        if (table.Axes is System.Collections.ICollection collection)
            Assert.Throws<NotSupportedException>(() => collection.SyncRoot);
        if (table.Axes is IList<TableAxis> list)
            Assert.Throws<NotSupportedException>(() => list[0] = TableAxis.Create<int>("b", [0]));
    }

    [Fact]
    public void ATableOwnsItsLevelsCountsAndSupport()
    {
        string[] levels = ["yes", "no"];
        var a = TableAxis.Create("a", levels, label: "Question");
        var b = TableAxis.Create<int>("b", [3, 1, 2], label: "Question");
        TableAxis[] axes = [a, b];
        long[] counts = [4, 0, 0, 7, 8, (long)int.MaxValue + 1];
        bool[] allowed = [true, false, true, true, true, true];
        var table = CountTable.Create(axes, counts, support: CellMask.Create(allowed));

        levels[0] = "changed";
        axes[0] = b;
        counts[0] = 15;
        allowed[1] = true;
        Assert.Same(a, table.Axes[0]);
        Assert.Equal("Question", a.Label);
        Assert.Equal("yes", a.Levels<string>().Keys[0]);
        Assert.Equal(1, b.Levels<int>().IndexOf(1));
        Assert.Throws<ArgumentException>(() => a.Levels<int>());
        Assert.Equal((long)int.MaxValue + 20, table.Total);
        Assert.Equal(4, table.Counts[0]);
        Assert.False(table.Support[1]);
        Assert.True(table.Support[2]);
        for (var cell = 0; cell < 6; cell++)
        {
            Assert.Equal(new[] { cell / 3, cell % 3 }, table.GetCoordinates(cell));
            Assert.Equal(cell, table.GetIndex(table.GetCoordinates(cell)));
        }
    }

    [Fact]
    public void NamesAndKeysUseOrdinalEquality()
    {
        var a = TableAxis.Create<string>("a", ["x", "X"]);
        var other = TableAxis.Create<int>("a", [1]);
        var upper = TableAxis.Create<int>("A", [1]);
        Assert.Equal(1, a.Levels<string>().IndexOf("X"));
        Assert.Equal(2, CountTable.Create([a, upper], [1, 1]).Total);
        Assert.Throws<ArgumentException>(() => CountTable.Create([a, other], [1, 1]));
        Assert.Throws<ArgumentException>(() => CountTable.Create([a, null!], [1, 1]));
        Assert.Throws<ArgumentException>(() => TableAxis.Create<int>(" ", [1]));
        Assert.Throws<ArgumentException>("levels", () => TableAxis.Create<string>("a", ["x", "x"]));
        Assert.Throws<ArgumentException>("levels", () => TableAxis.Create<string>("a", ["x", null!]));
        Assert.Throws<ArgumentException>("levels", () => TableAxis.Create<double>("a", [double.NaN]));
        Assert.Throws<ArgumentOutOfRangeException>(() => TableAxis.Create<int>("a", []));
    }

    [Fact]
    public void CountsSupportAndCoordinatesAreChecked()
    {
        var a = TableAxis.Create<int>("a", [1, 2]);
        var table = CountTable.Create([a], [0, 0]);
        Assert.True(table.Support[1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => CountTable.Create([], [1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => CountTable.Create([a], [1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => CountTable.Create([a], [1, 2], CellMask.Create([true])));
        Assert.Throws<ArgumentException>(() => CountTable.Create([a], [-1, 1]));
        Assert.Throws<ArgumentException>(() => CountTable.Create([a], [1, 1], CellMask.Create([true, false])));
        Assert.Throws<OverflowException>(() => CountTable.Create([a], [long.MaxValue, 1]));
        Assert.Equal(long.MaxValue, CountTable.Create([a], [long.MaxValue, 0]).Total);
        Assert.Throws<ArgumentOutOfRangeException>(() => table.GetIndex(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.GetIndex(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.GetIndex(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.GetCoordinates(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Support[2]);
    }

    [Fact]
    public void FullShapeIsBoundedBeforeReadingCountsOrAllocatingDenseStorage()
    {
        var axes = Enumerable.Range(0, 63).Select(i => TableAxis.Create<int>($"x{i}", [0, 1])).ToArray();
        Assert.Equal(1_048_576, CountTable.DefaultMaxCells);
        Assert.Equal(4, CountTable.Create(axes[..2], [0, 0, 0, 0], maxCells: 4).Counts.Length);
        Assert.Equal(4, CountTable.Create(axes[..2], [0, 0, 0, 0], maxCells: 5).Counts.Length);
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () => CountTable.Create(axes[..2], [], maxCells: 3));
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () => CellMask.Create([true, false], maxCells: 1));
        Assert.Throws<ArgumentOutOfRangeException>("counts", () => CountTable.Create(axes[..20], []));
        var error = Assert.Throws<ArgumentOutOfRangeException>("maxCells",
            () => CountTable.Create(axes[..21], [], CellMask.Create([false])));
        Assert.Contains("2097152", error.Message, StringComparison.Ordinal);
        Assert.Contains("1048576", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>("maxCells",
            () => CountTable.Create(axes[..32], [], maxCells: int.MaxValue));
        Assert.Throws<OverflowException>(() => CountTable.Create(axes, []));
    }
}
