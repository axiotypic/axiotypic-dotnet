// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class CompositeJoinTests
{
    private static ColumnRef<int> Id => Col.Named<int>("id");
    private static ColumnRef<int> Visit => Col.Named<int>("visit");
    private static ColumnRef<string> Site => Col.Named<string>("site");
    private static (ColumnRef Left, ColumnRef Right)[] Keys => [(Id, Id), (Visit, Visit)];

    private static ReadOnlyDataFrame Visits(int[] ids, int[] visits) =>
        [ReadOnlySeries.Create(ids, "id"), ReadOnlySeries.Create(visits, "visit")];

    [Fact]
    public void BothParticipantAndVisitMustMatch()
    {
        var left = Visits([1, 1, 2], [1, 2, 1]);
        var right = Visits([1, 2, 1], [2, 1, 3]).WithColumn(ReadOnlySeries.Create([20d, 30, 40], "score"));
        var joined = left.JoinWithPositions(right, Keys, JoinKind.Left, JoinRelationship.ManyToOne, 3);
        Assert.Equal(["id", "visit", "score"], joined.Frame.Select(column => column.Name));
        Assert.Equal([0, 1, 2], joined.LeftRows);
        Assert.Equal([-1, 0, 1], joined.RightRows);
        Assert.Equal([double.NaN, 20, 30], joined.Frame.Column<double>("score").ToArray());
        var inner = left.Join(right, Keys, JoinKind.Inner, JoinRelationship.OneToOne, 2);
        Assert.Equal([20d, 30], inner.Column<double>("score").ToArray());
        Assert.Equal([2, 1], inner.Column(Visit).ToArray());
    }

    [Theory]
    [InlineData(JoinRelationship.ManyToOne, false)]
    [InlineData(JoinRelationship.OneToMany, true)]
    [InlineData(JoinRelationship.OneToOne, false)]
    [InlineData(JoinRelationship.OneToOne, true)]
    public void UnmatchedRepeatedPairsReportBothRows(JoinRelationship relationship, bool repeatLeft)
    {
        var distinct = Visits([2, 2], [1, 2]);
        var repeated = Visits([1, 1, 1], [2, 3, 2]);
        var left = repeatLeft ? repeated : distinct;
        var right = repeatLeft ? distinct : repeated;
        var error = Assert.Throws<ArgumentException>(repeatLeft ? "left" : "right",
            () => left.Join(right, Keys, JoinKind.Inner, relationship, 0));
        Assert.Contains("rows 0 and 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TextPartsKeepTheirBoundariesAndIncompleteKeysNeverMatch()
    {
        var part = Col.Named<NaValue<string>>("part");
        var na = NaValue<string>.Na;
        ReadOnlyDataFrame left =
        [
            ReadOnlySeries.Create(["a", "ab", "a", "a", "a"], "site"),
            ReadOnlySeries.Create<NaValue<string>>(["bc", "c", na, na, "b"], "part"),
        ];
        ReadOnlyDataFrame right =
        [
            ReadOnlySeries.Create(["ab", "a", "a", "a"], "site"),
            ReadOnlySeries.Create<NaValue<string>>(["c", na, na, "b"], "part"),
        ];
        var result = left.JoinWithPositions(right, [(Site, Site), (part, part)], JoinKind.Left, JoinRelationship.OneToOne, 5);
        Assert.Equal([-1, 0, -1, -1, 3], result.RightRows);
        var reversed = left.JoinWithPositions(right, [(part, part), (Site, Site)], JoinKind.Left, JoinRelationship.OneToOne, 5);
        Assert.Equal(result.RightRows, reversed.RightRows);
    }

    [Fact]
    public void ThreePartsUseTheirOwnComparersAndKeepBothSourceOrders()
    {
        var names = CategorySet.Create(new HashSet<string>(["A", "B"], StringComparer.OrdinalIgnoreCase));
        var codes = CategorySet.Create(new SortedSet<string>(["A", "C"], StringComparer.OrdinalIgnoreCase));
        var left = DataFrame.Create(Series.Create([1, 1, 1], "id"), Series.Create(["a", "B", "A"], "site", names),
            Series.Create([2, 2, 2], "visit"));
        var right = DataFrame.Create(Series.Create([2, 1, 2, 2], "visit"), Series.Create([7, 8, 9, 10], "count"),
            Series.Create(["A", "A", "C", "a"], "code", codes), Series.Create([1, 1, 1, 1], "id"));
        var code = Col.Named<string>("code");
        (ColumnRef, ColumnRef)[] keys = [(Id, Id), (Site, code), (Visit, Visit)];
        var result = left.JoinWithPositions(right, keys, JoinKind.Inner, JoinRelationship.ManyToMany, 4);
        Assert.Equal([0, 0, 2, 2], result.LeftRows);
        Assert.Equal([0, 3, 0, 3], result.RightRows);
        Assert.Equal(["id", "site", "visit", "count"], result.Frame.Select(column => column.Name));
        Assert.Equal([7, 10, 7, 10], result.Frame.Column<int>("count").ToArray());
        Assert.Throws<InvalidOperationException>(() => left.Join(right, keys, JoinKind.Inner, JoinRelationship.ManyToMany, 3));
        Assert.Throws<ArgumentException>("right", () => left.Join(right, keys, JoinKind.Left, JoinRelationship.ManyToMany, 5));
    }

    [Fact]
    public void EmptyInputsStillRequireValidPairsAndDistinctColumns()
    {
        var empty = Visits([], []);
        ReadOnlyDataFrame Join((ColumnRef, ColumnRef)[] keys) =>
            empty.Join(empty, keys, JoinKind.Left, JoinRelationship.OneToOne, 0);
        Assert.Throws<ArgumentNullException>("keys", () => Join(null!));
        Assert.Throws<ArgumentNullException>("keys", () => Join([(Id, null!)]));
        Assert.Throws<ArgumentException>("keys", () => Join([]));
        Assert.Throws<ArgumentException>("keys", () => Join([(Id, Id), (Visit, Id)]));
        Assert.Throws<ArgumentException>("keys", () => Join([(Id, Id), (Id, Visit)]));
        Assert.Throws<ArgumentException>("right", () => Join([(Id, Id)]));
        Assert.Equal(0, Join(Keys).RowCount);
        var ids = empty.SelectColumns(Id);
        Assert.Equal(0, empty.Join(ids, [(Id, Id)], JoinKind.Left, JoinRelationship.OneToOne, 0).RowCount);
    }
}
