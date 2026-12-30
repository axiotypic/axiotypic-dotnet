// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class FullJoinTests
{
    private static ColumnRef<string> Site => Col.Named<string>("site");
    private static ColumnRef<string> Code => Col.Named<string>("code");
    private static ColumnRef<int> Id => Col.Named<int>("id");

    [Fact]
    public void ABlankFeeStillHasARightPosition()
    {
        ReadOnlyDataFrame visits = [ReadOnlySeries.Create(["A", "B"], "site")];
        ReadOnlyDataFrame fees = [ReadOnlySeries.Create(["B", "C"], "code"), ReadOnlySeries.Create([double.NaN, 5], "amount")];
        var result = visits.JoinWithPositions(fees, Site, Code, JoinKind.Full, JoinRelationship.OneToOne, 3);
        var joined = visits.Join(fees, Site, Code, JoinKind.Full, JoinRelationship.OneToOne, 3);

        Assert.Equal([0, 1, -1], result.LeftRows);
        Assert.Equal([-1, 0, 1], result.RightRows);
        foreach (var frame in new[] { result.Frame, joined })
        {
            Assert.Equal(["site", "amount"], frame.Select(column => column.Name));
            Assert.Equal(["A", "B", "C"], frame.Column(Site).ToArray());
            Assert.Equal([double.NaN, double.NaN, 5], frame.Column<double>("amount").ToArray());
        }
    }

    [Fact]
    public void RightOnlyRowsFollowAllLeftRowsAndCountAgainstTheLimit()
    {
        ReadOnlyDataFrame left = [ReadOnlySeries.Create(["B", "A", "B"], "site")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create(["B", "B", "C"], "code")];
        var result = left.JoinWithPositions(right, Site, Code, JoinKind.Full, JoinRelationship.ManyToMany, 6);
        Assert.Equal([0, 0, 1, 2, 2, -1], result.LeftRows);
        Assert.Equal([0, 1, -1, 0, 1, 2], result.RightRows);
        Assert.Equal(["B", "B", "A", "B", "B", "C"], result.Frame.Column(Site).ToArray());
        Assert.Throws<InvalidOperationException>(() =>
            left.Join(right, Site, Code, JoinKind.Full, JoinRelationship.ManyToMany, 5));
    }

    [Theory]
    [InlineData(JoinRelationship.OneToMany, true)]
    [InlineData(JoinRelationship.ManyToOne, false)]
    public void AnUnmatchedDuplicateReportsTheInputAndBothRows(JoinRelationship relationship, bool repeatLeft)
    {
        ReadOnlyDataFrame one = [ReadOnlySeries.Create([1], "id")];
        ReadOnlyDataFrame repeated = [ReadOnlySeries.Create([2, 3, 2], "id")];
        var left = repeatLeft ? repeated : one;
        var right = repeatLeft ? one : repeated;
        var error = Assert.Throws<ArgumentException>(repeatLeft ? "left" : "right",
            () => left.Join(right, Id, Id, JoinKind.Full, relationship, 4));
        Assert.Contains("rows 0 and 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EachIncompleteKeyKeepsItsOwnPartsAndAMatchKeepsTheLeftSpelling()
    {
        var names = CategorySet.Create(new HashSet<string>(["A", "B", "C"], StringComparer.OrdinalIgnoreCase));
        var left = DataFrame.Create(Series.Create([1d, double.NaN], "visit"), Series.Create(["a", "B"], "participant", names));
        var right = DataFrame.Create(Series.Create(["B", "A", "C"], "code", names),
            Series.Create([double.NaN, 1, 2], "number"));
        var participant = Col.Named<string>("participant");
        var visit = Col.Named<double>("visit");
        (ColumnRef, ColumnRef)[] keys = [(participant, Code), (visit, Col.Named<double>("number"))];
        var result = left.JoinWithPositions(right, keys, JoinKind.Full, JoinRelationship.OneToOne, 4);

        Assert.Equal([0, 1, -1, -1], result.LeftRows);
        Assert.Equal([1, -1, 0, 2], result.RightRows);
        Assert.Equal(["visit", "participant"], result.Frame.Select(column => column.Name));
        Assert.Equal(["a", "B", "B", "C"], result.Frame.Column(participant).ToArray());
        Assert.Equal([1d, double.NaN, double.NaN, 2], result.Frame.Column(visit).ToArray());
        Assert.True(Assert.IsType<ReadOnlySeries<string>>(result.Frame[1]).Categories.Contains("c"));
    }

    [Theory]
    [InlineData("unused")]
    [InlineData("order")]
    [InlineData("labels")]
    public void TheAppendChecksApplyOnlyWhenCopyingRightKeys(string difference)
    {
        var site = Series.Create(["A"], "site", CategorySet.CreateOrdered("A", "B", "C"));
        site.ValueLabels.Add("B", "second");
        var left = DataFrame.Create(site, Series.Create([1], "id"));
        var levels = difference switch
        {
            "unused" => CategorySet.CreateOrdered("A", "B"),
            "order" => CategorySet.CreateOrdered("B", "A", "C"),
            _ => CategorySet.CreateOrdered("A", "B", "C"),
        };
        var code = Series.Create(["A", "B"], "code", levels);
        code.ValueLabels.Add("B", difference == "labels" ? "other" : "second");
        var right = DataFrame.Create(code, Series.Create([1, 1], "id"));
        (ColumnRef, ColumnRef)[] keys = [(Id, Id), (Site, Code)];

        var matched = left.Join(right.SliceRows(0, 1), keys, JoinKind.Full, JoinRelationship.OneToOne, 1);
        Assert.Equal(["A"], matched.Column(Site).ToArray());
        var error = Assert.Throws<ArgumentException>("right",
            () => left.Join(right, keys, JoinKind.Full, JoinRelationship.OneToOne, 2));
        Assert.Contains("Key pair 1 ('site', 'code')", error.Message, StringComparison.Ordinal);
        Assert.Contains(difference == "labels" ? "value labels" : "categories", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolvingANameCollisionGivesAnOwnedCopyWithTheLeftNameAndColumnOrder()
    {
        var site = Series.Create(["A"], "site", CategorySet.CreateOrdered("C", "B", "A"));
        var code = Series.Create(["B"], "code", CategorySet.CreateOrdered("C", "B", "A"));
        site.ValueLabels.Add("C", "unused");
        code.ValueLabels.Add("C", "unused");
        var before = Series.Create([1d], "score", CategorySet.CreateOrdered(2d, 1d));
        before.ValueLabels.Add(1, "low");
        var after = Series.Create([4d], "score");
        var left = new DataFrame("visits") { before, site };
        var right = DataFrame.Create(code, after);
        Assert.Throws<ArgumentException>("right",
            () => left.Join(right, Site, Code, JoinKind.Full, JoinRelationship.OneToOne, 2));
        var renamed = right.RenameColumn(Col.Named<double>("score"), "later");
        var result = left.JoinWithPositions(renamed, Site, Code, JoinKind.Full, JoinRelationship.OneToOne, 2);

        site[0] = "B";
        code[0] = "A";
        before[0] = 2;
        after[0] = 7;
        before.ValueLabels.Clear();
        site.ValueLabels.Clear();
        site.Categories.Add("D");
        Assert.Equal("visits", result.Frame.Name);
        Assert.Equal(["score", "site", "later"], result.Frame.Select(column => column.Name));
        Assert.Equal([0, -1], result.LeftRows);
        Assert.Equal([-1, 0], result.RightRows);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)result.LeftRows)[1] = 0);
        Assert.Equal(["A", "B"], result.Frame.Column(Site).ToArray());
        var keys = Assert.IsType<ReadOnlySeries<string>>(result.Frame[1]);
        Assert.Equal(["C", "B", "A"], keys.Categories);
        Assert.Equal("unused", keys.ValueLabels["C"]);
        var scores = Assert.IsType<ReadOnlySeries<double>>(result.Frame[0]);
        Assert.Equal([1d, double.NaN], scores.ToArray());
        Assert.Equal([2d, 1], scores.Categories);
        Assert.Equal("low", scores.ValueLabels[1]);
        Assert.Equal([double.NaN, 4], result.Frame.Column<double>("later").ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyAColumnThatReceivesAGapNeedsAMissingValue(bool gapOnLeft)
    {
        var count = Col.Named<int>("count");
        ReadOnlyDataFrame counts = [ReadOnlySeries.Create([1], "id"), ReadOnlySeries.Create([7], "count")];
        ReadOnlyDataFrame ids = [ReadOnlySeries.Create([1, 2], "id")];
        ReadOnlyDataFrame Join(ReadOnlyDataFrame data, ReadOnlyDataFrame keys) =>
            gapOnLeft ? data.Join(keys, Id, Id, JoinKind.Full, JoinRelationship.OneToOne, 2)
                : keys.Join(data, Id, Id, JoinKind.Full, JoinRelationship.OneToOne, 2);

        Assert.Equal(7, Join(counts, ids.SliceRows(0, 1)).Column(count)[0]);
        var error = Assert.Throws<ArgumentException>(gapOnLeft ? "left" : "right", () => Join(counts, ids));
        Assert.Contains("count", error.Message, StringComparison.Ordinal);
        Assert.Contains("AllowMissing()", error.Message, StringComparison.Ordinal);
        var joined = Join(counts.WithColumn(count.AllowMissing()), ids);
        Assert.Equal<NaInt<int>>([7, NaInt<int>.Na], joined.Column<NaInt<int>>("count"));
        Assert.Equal([1, 2], joined.Column(Id).ToArray());
    }

    [Theory]
    [InlineData(true, 1_048_577)]
    [InlineData(false, 1_048_577)]
    [InlineData(true, 1_048_576)]
    public void LimitsAndGapsFailBeforeAllocatingThePairs(bool gapOnLeft, int limit)
    {
        var keys = new int[1025];
        keys[^1] = 1;
        ReadOnlyDataFrame longer = [ReadOnlySeries.Create(keys, "id")];
        ReadOnlyDataFrame shorter = [ReadOnlySeries.Create(new int[1024], "id"), ReadOnlySeries.Create(new int[1024], "count")];
        var left = gapOnLeft ? shorter : longer;
        var right = gapOnLeft ? longer : shorter;

        long before = AllocationCounter.Start();
        var error = Record.Exception(() => left.Join(right, Id, Id, JoinKind.Full, JoinRelationship.ManyToMany, limit));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        if (limit == 1_048_576)
        {
            Assert.IsType<InvalidOperationException>(error);
        }
        else
        {
            Assert.Equal(gapOnLeft ? "left" : "right", Assert.IsType<ArgumentException>(error).ParamName);
        }

        // The two position arrays alone would need 8 MiB.
        Assert.InRange(allocated, 0, 1 << 20);
    }

    [Fact]
    public void AnImpossibleLimitFailsBeforeIndexingTheRightRows()
    {
        ReadOnlyDataFrame left = [ReadOnlySeries.Create(Array.Empty<int>(), "id")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create(Enumerable.Range(0, 1_000_000).ToArray(), "id")];

        long before = AllocationCounter.Start();
        var error = Record.Exception(() => left.Join(right, Id, Id, JoinKind.Full, JoinRelationship.ManyToMany, maxRows: 1));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsType<InvalidOperationException>(error);
        // Even the bitmap of matched right rows would need one million bytes.
        Assert.InRange(allocated, 0, 1 << 19);
    }

    [Theory]
    [InlineData(JoinRelationship.OneToOne, "right")]
    [InlineData(JoinRelationship.ManyToOne, "right")]
    [InlineData(JoinRelationship.OneToMany, "left")]
    public void AnImpossibleRightRowLimitStillReportsDuplicateKeys(JoinRelationship relationship, string side)
    {
        ReadOnlyDataFrame left = [ReadOnlySeries.Create([1, 1], "id")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create([2, 3, 2], "id")];
        Assert.Throws<ArgumentException>(side, () => left.Join(right, Id, Id, JoinKind.Full, relationship, maxRows: 2));
    }

    [Fact]
    public void AProductAboveTheArrayLimitFailsBeforeExpansion()
    {
        ReadOnlyDataFrame repeated = [ReadOnlySeries.Create(new int[46_341], "id")];
        Assert.Throws<InvalidOperationException>(() =>
            repeated.Join(repeated, Id, Id, JoinKind.Full, JoinRelationship.ManyToMany, int.MaxValue));
    }
}
