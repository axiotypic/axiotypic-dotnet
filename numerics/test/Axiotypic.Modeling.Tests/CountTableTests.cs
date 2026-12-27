// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

public sealed class CountTableTests
{
    [Fact]
    public void SeriesAndArraysGiveTheSameTableAndKeepTheirOwnCopies()
    {
        var sign = Series.Create([1, 0, 3], name: "sign");
        var speech = Series.Create([2, 0, 0], name: "speech");
        var both = Series.Create([5, 0, 7], name: "both");
        string[] names = ["sign", "speech", "both"];
        int[][] columns = [[1, 0, 3], [2, 0, 0], [5, 0, 7]];
        CountTable[] tables = [CountTable.FromColumns(sign, speech, both), CountTable.FromColumns(names, columns)];
        sign[0] = 9;
        names[0] = "changed";
        columns[0][0] = 9;
        columns[1] = [9, 9, 9];
        foreach (var table in tables)
        {
            Assert.Equal(3, table.RowCount);
            Assert.Equal(["sign", "speech", "both"], table.Categories);
            Assert.Equal([1, 0, 3], table.Column(0).ToArray());
            Assert.Equal([2, 0, 0], table.Column(1).ToArray());
            Assert.Equal([5, 0, 7], table.Column(2).ToArray());
            Assert.Equal([8, 0, 10], table.Totals.ToArray());
            Assert.Throws<ArgumentOutOfRangeException>("category", () => table.Column(3).Length);
            Assert.Throws<ArgumentOutOfRangeException>("category", () => table.Column(-1).Length);
            Assert.Throws<NotSupportedException>(() => ((IList<string>)table.Categories)[0] = "changed");
        }
    }

    [Fact]
    public void AnyNumberTypeCanHoldWholeCounts()
    {
        var table = CountTable.FromColumns(Series.Create([1d, -0d], name: "a"), Series.Create([2d, 3], name: "b"));
        Assert.Equal([1, 0], table.Column(0).ToArray());
        Assert.Equal([3, 3], table.Totals.ToArray());
        var complete = CountTable.FromColumns(Series.Create<NaInt<int>>([4, 5], name: "a"),
            Series.Create<NaInt<int>>([0, 1], name: "b"));
        Assert.Equal([4, 6], complete.Totals.ToArray());
    }

    [Fact]
    public void ARowCanAddUpToTheLargestIntegerButNotToMore()
    {
        Assert.Equal(int.MaxValue, CountTable.FromColumns(["a", "b"], [int.MaxValue - 1], [1]).Totals[0]);
        Refused("at row 1 add up", "columns", () => CountTable.FromColumns(["a", "b"], [0, int.MaxValue], [0, 1]));
        // Four of these wrap around to a small positive number in 32 bits.
        const int half = 1 << 30;
        Refused("at row 0 add up", "columns",
            () => CountTable.FromColumns(["a", "b", "c", "d", "e"], [half], [half], [half], [half], [1]));
    }

    [Fact]
    public void ACountThatIsMissingOrNotAWholeNumberNamesItsCategoryAndRow()
    {
        var a = Series.Create([1d, 2], name: "a");
        Refused("Missing count for 'b' at row 1", "columns",
            () => CountTable.FromColumns(a, Series.Create([1, double.NaN], name: "b")));
        Refused("Missing count for 'n' at row 0", "columns",
            () => CountTable.FromColumns(Series.Create<NaInt<int>>([1], name: "m"), Series.Create<NaInt<int>>([NaInt<int>.Na], name: "n")));
        Refused("count for 'b' at row 1", "columns", () => CountTable.FromColumns(a, Series.Create([1, 0.5], name: "b")));
        Refused("count for 'b' at row 0", "columns", () => CountTable.FromColumns(a, Series.Create([-1d, 1], name: "b")));
        Refused("count for 'b' at row 0", "columns", () => CountTable.FromColumns(a, Series.Create([3e9, 1], name: "b")));
        Refused("count for 'b' at row 1", "columns", () => CountTable.FromColumns(["a", "b"], [1, 2], [0, -2]));
    }

    [Fact]
    public void ATableNeedsTwoOrMoreNamedCategoriesOfEqualLength()
    {
        var a = Series.Create([1, 2], name: "a");
        Refused("two or more", "columns", () => CountTable.FromColumns(a));
        Refused("two or more", "columns", () => CountTable.FromColumns<int>());
        Refused("two or more", "columns", () => CountTable.FromColumns(["a"], [1, 2]));
        Refused("two or more", "columns", () => CountTable.FromColumns([]));
        Refused("Expected 2 counts for 'b'", "columns", () => CountTable.FromColumns(a, Series.Create([1], name: "b")));
        Refused("Expected 2 columns", "columns", () => CountTable.FromColumns(["a", "b"], [1]));
        Refused("position 1 has no name", "columns", () => CountTable.FromColumns(a, Series.Create([1, 2])));
        Refused("position 0 has no name", "categories", () => CountTable.FromColumns([" ", "b"], [1], [2]));
        Refused("'a' is repeated", "columns", () => CountTable.FromColumns(a, a));
        Refused("'a' is repeated", "categories", () => CountTable.FromColumns(["a", "a"], [1], [2]));
        Assert.ThrowsAny<ArgumentException>(() => CountTable.FromColumns(["a", "b"], [], []));
        Assert.Throws<ArgumentNullException>("categories", () => CountTable.FromColumns((string[])null!, [1], [2]));
        Assert.Throws<ArgumentNullException>("columns", () => CountTable.FromColumns(["a", "b"], null!));
        Assert.Throws<ArgumentNullException>("columns", () => CountTable.FromColumns(["a", "b"], [1], null!));
        Assert.Throws<ArgumentNullException>("columns", () => CountTable.FromColumns<int>(null!));
        Assert.Throws<ArgumentNullException>("columns", () => CountTable.FromColumns(a, null!));
        // The category names differ in case alone, so they are two names.
        Assert.Equal(["a", "A"], CountTable.FromColumns(["a", "A"], [1], [2]).Categories);
    }

    private static void Refused(string reason, string parameter, Action create)
    {
        var error = Assert.Throws<ArgumentException>(parameter, create);
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }
}
