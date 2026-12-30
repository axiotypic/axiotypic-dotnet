// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class RightJoinTests
{
    private static ColumnRef<string> Site => Col.Named<string>("site");
    private static ColumnRef<string> Code => Col.Named<string>("code");
    private static ColumnRef<int> Id => Col.Named<int>("id");

    [Fact]
    public void EveryFeeKeepsItsPositionEvenWhenItsAmountOrVisitIsMissing()
    {
        ReadOnlyDataFrame visits = [ReadOnlySeries.Create(["A", "B"], "site")];
        ReadOnlyDataFrame fees = [ReadOnlySeries.Create(["B", "C"], "code"), ReadOnlySeries.Create([double.NaN, 5], "amount")];
        var result = visits.JoinWithPositions(fees, Site, Code, JoinKind.Right, JoinRelationship.ManyToOne, 2);
        var joined = visits.Join(fees, Site, Code, JoinKind.Right, JoinRelationship.ManyToOne, 2);

        Assert.Equal([1, -1], result.LeftRows);
        Assert.Equal([0, 1], result.RightRows);
        foreach (var frame in new[] { result.Frame, joined })
        {
            Assert.Equal(["site", "amount"], frame.Select(column => column.Name));
            Assert.Equal(["B", "C"], frame.Column(Site).ToArray());
            Assert.Equal([double.NaN, 5], frame.Column<double>("amount").ToArray());
        }
    }

    [Fact]
    public void EachRightRowGetsItsLeftMatchesInOrderOrOneGap()
    {
        ReadOnlyDataFrame left = [ReadOnlySeries.Create(["B", "A", "B"], "site")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create(["B", "B", "C"], "code")];
        var result = left.JoinWithPositions(right, Site, Code, JoinKind.Right, JoinRelationship.ManyToMany, 5);

        Assert.Equal([0, 2, 0, 2, -1], result.LeftRows);
        Assert.Equal([0, 0, 1, 1, 2], result.RightRows);
        var error = Assert.Throws<InvalidOperationException>(() =>
            left.Join(right, Site, Code, JoinKind.Right, JoinRelationship.ManyToMany, 4));
        Assert.Contains("right row 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLimitStopsAtTheFirstExcessRightRowBeforeALaterDuplicate()
    {
        ReadOnlyDataFrame left = [ReadOnlySeries.Create(["A", "A"], "site")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create(["B", "A", "B"], "code")];
        var error = Assert.Throws<InvalidOperationException>(() =>
            left.Join(right, Site, Code, JoinKind.Right, JoinRelationship.ManyToOne, 2));

        Assert.Contains("right row 1", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(JoinRelationship.OneToMany, true)]
    [InlineData(JoinRelationship.ManyToOne, false)]
    [InlineData(JoinRelationship.OneToOne, true)]
    [InlineData(JoinRelationship.OneToOne, false)]
    public void AnUnmatchedDuplicateNamesItsOriginalColumnAndRows(JoinRelationship relationship, bool repeatLeft)
    {
        string[] repeated = ["A", "B", "A"];
        string[] one = ["C"];
        ReadOnlyDataFrame left = [ReadOnlySeries.Create(repeatLeft ? repeated : one, "site")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create(repeatLeft ? one : repeated, "code")];
        var error = Assert.Throws<ArgumentException>(repeatLeft ? "left" : "right",
            () => left.Join(right, Site, Code, JoinKind.Right, relationship, 3));

        Assert.Contains(repeatLeft ? "'site'" : "'code'", error.Message, StringComparison.Ordinal);
        Assert.Contains("rows 0 and 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CompositeKeysKeepLeftSpellingAndRightOnlyPartsInPlace()
    {
        var levels = CategorySet.Create(new HashSet<string>(["A", "B", "C"], StringComparer.OrdinalIgnoreCase));
        var names = Series.Create(["a", "B", "A"], "participant", levels);
        var codes = Series.Create(["A", "B", "C", "a"], "code", levels);
        var left = new DataFrame("visits")
        {
            Series.Create([1d, double.NaN, 1], "visit"),
            Series.Create([4d, 5, 6], "score"),
            names,
        };
        var right = DataFrame.Create(codes, Series.Create([8, 9, 10, 11], "fee"),
            Series.Create([1d, double.NaN, 2, 3], "number"));
        var participant = Col.Named<string>("participant");
        var visit = Col.Named<double>("visit");
        (ColumnRef, ColumnRef)[] keys = [(participant, Code), (visit, Col.Named<double>("number"))];
        var result = left.JoinWithPositions(right, keys, JoinKind.Right, JoinRelationship.ManyToOne, 5);

        names[0] = "C";
        codes[2] = "A";
        Assert.Equal("visits", result.Frame.Name);
        Assert.Equal(["visit", "score", "participant", "fee"], result.Frame.Select(column => column.Name));
        Assert.Equal([0, 2, -1, -1, -1], result.LeftRows);
        Assert.Equal([0, 0, 1, 2, 3], result.RightRows);
        Assert.Equal(["a", "A", "B", "C", "a"], result.Frame.Column(participant).ToArray());
        Assert.Equal([1d, 1, double.NaN, 2, 3], result.Frame.Column(visit).ToArray());
        Assert.Equal([4d, 6, double.NaN, double.NaN, double.NaN], result.Frame.Column<double>("score").ToArray());
        Assert.Equal([8, 8, 9, 10, 11], result.Frame.Column<int>("fee").ToArray());
        Assert.True(Assert.IsType<ReadOnlySeries<string>>(result.Frame[2]).Categories.Contains("c"));
    }

    [Fact]
    public void OnlyCopyingRightKeysRequiresMatchingLevelsAndLabels()
    {
        var site = Series.Create(["A"], "site", CategorySet.CreateOrdered("B", "A", "C"));
        var code = Series.Create(["A", "B"], "code", CategorySet.CreateOrdered("B", "A"));
        site.ValueLabels.Add("A", "first");
        var visits = DataFrame.Create(site);
        var fees = DataFrame.Create(code);
        ReadOnlyDataFrame Join(IReadOnlyDataFrame right) =>
            visits.Join(right, Site, Code, JoinKind.Right, JoinRelationship.OneToMany, 2);

        Assert.Equal(["A"], Join(fees.SliceRows(0, 1)).Column(Site).ToArray());
        var levels = Assert.Throws<ArgumentException>("right", () => Join(fees));
        Assert.Contains("Key pair 0 ('site', 'code')", levels.Message, StringComparison.Ordinal);
        Assert.Contains("categories", levels.Message, StringComparison.Ordinal);
        code.Categories.Add("C");
        var labels = Assert.Throws<ArgumentException>("right", () => Join(fees));
        Assert.Contains("value labels", labels.Message, StringComparison.Ordinal);
        code.ValueLabels.Add("A", "first");
        var result = Assert.IsType<ReadOnlySeries<string>>(Join(fees)[0]);
        site.ValueLabels.Clear();
        site.Categories.Add("D");
        Assert.Equal(["B", "A", "C"], result.Categories);
        Assert.Equal("first", result.ValueLabels["A"]);
    }

    [Fact]
    public void OnlyLeftNonKeyColumnsCanNeedAGap()
    {
        var count = Col.Named<int>("count");
        ReadOnlyDataFrame visits = [ReadOnlySeries.Create([1, 2], "id"), ReadOnlySeries.Create([7, 8], "count")];
        ReadOnlyDataFrame fees = [ReadOnlySeries.Create([3, 2, 2], "id"), ReadOnlySeries.Create([1, 2, 3], "count")];
        Assert.Throws<ArgumentException>("right",
            () => visits.Join(fees, Id, Id, JoinKind.Right, JoinRelationship.OneToMany, 3));
        var renamed = fees.RenameColumn(count, "fee");
        ReadOnlyDataFrame Join(IReadOnlyDataFrame left, IReadOnlyDataFrame right) =>
            left.Join(right, Id, Id, JoinKind.Right, JoinRelationship.OneToMany, 3);

        Assert.Equal([8, 8], Join(visits, renamed.SliceRows(1, 2)).Column(count).ToArray());
        var error = Assert.Throws<ArgumentException>("left", () => Join(visits, renamed));
        Assert.Contains("count", error.Message, StringComparison.Ordinal);
        Assert.Contains("AllowMissing()", error.Message, StringComparison.Ordinal);
        var joined = Join(visits.WithColumn(count.AllowMissing()), renamed);
        Assert.Equal<NaInt<int>>([NaInt<int>.Na, 8, 8], joined.Column<NaInt<int>>("count"));
        Assert.Equal([1, 2, 3], joined.Column<int>("fee").ToArray());
    }

    [Fact]
    public void AProductAboveTheArrayLimitFailsBeforeExpansion()
    {
        ReadOnlyDataFrame repeated = [ReadOnlySeries.Create(new int[46_341], "id")];
        var error = Assert.Throws<InvalidOperationException>(() =>
            repeated.Join(repeated, Id, Id, JoinKind.Right, JoinRelationship.ManyToMany, int.MaxValue));
        Assert.Contains("right row", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1_048_576)]
    [InlineData(1_048_577)]
    public void LimitsAndUnsupportedGapsFailBeforeAllocatingPairs(int limit)
    {
        ReadOnlyDataFrame left = [ReadOnlySeries.Create(new int[1024], "id"), ReadOnlySeries.Create(new int[1024], "count")];
        var keys = new int[1025];
        keys[^1] = 1;
        ReadOnlyDataFrame right = [ReadOnlySeries.Create(keys, "id")];

        long before = AllocationCounter.Start();
        var error = Record.Exception(() => left.Join(right, Id, Id, JoinKind.Right, JoinRelationship.ManyToMany, limit));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        if (limit == 1_048_576)
        {
            Assert.IsType<InvalidOperationException>(error);
        }
        else
        {
            Assert.Equal("left", Assert.IsType<ArgumentException>(error).ParamName);
        }

        // The two position arrays alone would need 8 MiB.
        Assert.InRange(allocated, 0, 1 << 20);
    }
}
