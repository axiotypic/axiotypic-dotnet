// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class FrameJoinTests
{
    private static ColumnRef<int> Id => Col.Named<int>("id");
    private static ColumnRef<string> Site => Col.Named<string>("site");
    private static ColumnRef<string> Code => Col.Named<string>("code");

    [Fact]
    public void RepeatedMatchesStayInSourceOrderAndPositionsDistinguishAnObservedNaNFromAGap()
    {
        string[] keys = ["B", "A", "C", "B"];
        double[] scores = [1, double.NaN, 3, 4];
        ReadOnlyDataFrame left = [ReadOnlySeries.Create(keys, "site"), ReadOnlySeries.Create([7, 3, 1, 2], "id")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create(scores, "score"), ReadOnlySeries.Create(["A", "B", "B", "D"], "code")];
        var joined = left.JoinWithPositions(right, Site, Code, JoinKind.Left, JoinRelationship.ManyToMany, 6);
        var inner = left.Join(right, Site, Code, JoinKind.Inner, JoinRelationship.ManyToMany, 5);
        Array.Clear(keys);
        Array.Clear(scores);

        Assert.Equal(["site", "id", "score"], joined.Frame.Select(c => c.Name));
        Assert.Equal([0, 0, 1, 2, 3, 3], joined.LeftRows);
        Assert.Equal([1, 2, 0, -1, 1, 2], joined.RightRows);
        Assert.Equal(["B", "B", "A", "C", "B", "B"], joined.Frame.Column(Site).ToArray());
        Assert.Equal([7, 7, 3, 1, 2, 2], joined.Frame.Column(Id).ToArray());
        Assert.Equal([double.NaN, 3, 1, double.NaN, double.NaN, 3], joined.Frame.Column<double>("score").ToArray());
        Assert.Equal([7, 7, 3, 2, 2], inner.Column(Id).ToArray());
        Assert.Equal([double.NaN, 3, 1, double.NaN, 3], inner.Column<double>("score").ToArray());
        Assert.Throws<NotSupportedException>(() => ((IList<int>)joined.RightRows)[0] = 4);
    }

    [Theory]
    [InlineData(JoinRelationship.ManyToOne, false)]
    [InlineData(JoinRelationship.OneToOne, false)]
    [InlineData(JoinRelationship.OneToMany, true)]
    [InlineData(JoinRelationship.OneToOne, true)]
    public void CheckUniquenessEvenForUnmatchedKeys(JoinRelationship relationship, bool duplicateLeft)
    {
        var one = Ids(1);
        var repeated = Ids(2, 3, 2);
        var left = duplicateLeft ? repeated : one;
        var right = duplicateLeft ? one : repeated;
        var error = Assert.Throws<ArgumentException>(duplicateLeft ? "left" : "right",
            () => left.Join(right, Id, Id, JoinKind.Inner, relationship, 5));
        Assert.Contains("rows 0 and 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARepeatedLookupEntryFailsBeforeDuplicatingTheVisits()
    {
        var visits = Ids(1, 1, 1);
        var lookup = Ids(1, 1);
        Assert.Throws<ArgumentException>("right", () => visits.Join(lookup, Id, Id, JoinKind.Left, JoinRelationship.ManyToOne, 6));
        Assert.Throws<InvalidOperationException>(() => visits.Join(lookup, Id, Id, JoinKind.Left, JoinRelationship.ManyToMany, 5));
        Assert.Equal(6, visits.Join(lookup, Id, Id, JoinKind.Left, JoinRelationship.ManyToMany, 6).RowCount);
        var rows = Ids(1).JoinWithPositions(lookup, Id, Id, JoinKind.Inner, JoinRelationship.OneToMany, 2);
        Assert.Equal([0, 1], rows.RightRows);
    }

    [Fact]
    public void AnUnrepresentableGapFailsBeforeAllocatingTheMatchingPairs()
    {
        var keys = new int[1025];
        keys[^1] = 1;
        var left = Ids(keys);
        var right = Ids(new int[1024]).WithColumn(ReadOnlySeries.Create(new int[1024], "count"));

        var before = AllocationCounter.Start();
        var error = Record.Exception(() => left.Join(right, Id, Id, JoinKind.Left, JoinRelationship.ManyToMany, 1_048_577));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal("right", Assert.IsType<ArgumentException>(error).ParamName);
        // The two position arrays alone would use 8 MiB. Only the input index is needed to find the gap.
        Assert.InRange(allocated, 0, 1 << 20);
    }

    [Fact]
    public void AProductAboveIntMaxValueFailsWithoutCreatingThePairs()
    {
        var repeated = Ids(new int[46341]);
        Assert.Throws<InvalidOperationException>(() =>
            repeated.Join(repeated, Id, Id, JoinKind.Inner, JoinRelationship.ManyToMany, int.MaxValue));
    }

    [Fact]
    public void MissingKeysNeverMatchOrViolateUniquenessButInfinitiesMatch()
    {
        var key = Col.Named<double>("key");
        ReadOnlyDataFrame left = [ReadOnlySeries.Create([double.NaN, double.PositiveInfinity, double.NaN, -0d], "key")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create([0d, double.NaN, double.NaN, double.PositiveInfinity], "key")];
        var match = left.JoinWithPositions(right, key, key, JoinKind.Left, JoinRelationship.OneToOne, 4);
        Assert.Equal([-1, 3, -1, 0], match.RightRows);
        Assert.Throws<InvalidOperationException>(() => left.Join(right, key, key, JoinKind.Left, JoinRelationship.OneToOne, 3));
        var optional = Col.Named<NaInt<int>>("id");
        ReadOnlyDataFrame ids = [ReadOnlySeries.Create<NaInt<int>>([NaInt<int>.Na, 0, NaInt<int>.Na], "id")];
        Assert.Equal([1], ids.JoinWithPositions(ids, optional, optional, JoinKind.Inner, JoinRelationship.OneToOne, 1).LeftRows);
    }

    [Fact]
    public void GapsUseTheElementTypesMissingRepresentationAndRetainRightMetadata()
    {
        var level = Series.Create<NaInt<int>>([3], "level", CategorySet.CreateOrdered<NaInt<int>>(3, 4));
        level.ValueLabels.Add(3, "third");
        var right = DataFrame.Create(Series.Create([1], "id"), level, Series.Create<NaValue<decimal>>([0m], "fee"),
            Series.Create<NaFloat<float>>([0f], "time"), Series.Create<NaValue<string>>([""], "note"),
            Series.Create<Half>([(Half)1], "rate"));
        var result = Ids(2, 1).Join(right, Id, Id, JoinKind.Left, JoinRelationship.ManyToOne, 2);
        level.ValueLabels.Clear();
        var values = Assert.IsType<ReadOnlySeries<NaInt<int>>>(result[1]);
        Assert.True(values[0].IsNa);
        Assert.Equal<NaInt<int>>([3, 4], values.Categories);
        Assert.Equal("third", values.ValueLabels[3]);
        Assert.True(result.Column<NaValue<decimal>>("fee")[0].IsNa);
        Assert.Equal(0m, result.Column<NaValue<decimal>>("fee")[1].Value);
        Assert.True(result.Column<NaFloat<float>>("time")[0].IsNa);
        Assert.True(result.Column<NaValue<string>>("note")[0].IsNa);
        Assert.Equal("", result.Column<NaValue<string>>("note")[1].Value);
        Assert.True(Half.IsNaN(result.Column<Half>("rate")[0]));
    }

    [Fact]
    public void PlainPayloadsWorkOnlyWhenNoMissingValueIsRequired()
    {
        var right = Ids(1).WithColumn(ReadOnlySeries.Create([0], "count"));
        Assert.Equal(0, Ids(1).Join(right, Id, Id, JoinKind.Left, JoinRelationship.OneToOne, 1).Column<int>("count")[0]);
        Assert.Throws<ArgumentException>("right", () => Ids(2).Join(right, Id, Id, JoinKind.Left, JoinRelationship.OneToOne, 1));
        var empty = Ids(2).Join(right, Id, Id, JoinKind.Inner, JoinRelationship.OneToOne, 0);
        Assert.Equal(0, empty.RowCount);
        Assert.Equal(2, empty.ColumnCount);
        Assert.Equal(0, Ids().Join(right, Id, Id, JoinKind.Left, JoinRelationship.OneToOne, 0).RowCount);
        var gaps = Ids(1).JoinWithPositions(Ids(), Id, Id, JoinKind.Left, JoinRelationship.OneToOne, 1);
        Assert.Equal([-1], gaps.RightRows);
    }

    [Fact]
    public void TheKeyComparerMustAgreeButTheTwoSetsCanHaveDifferentLevels()
    {
        var left = DataFrame.Create(Series.Create(["a", "B"], "site",
            CategorySet.Create(new HashSet<string>(["A", "B"], StringComparer.OrdinalIgnoreCase))));
        var right = DataFrame.Create(Series.Create(["A", "C"], "code",
            CategorySet.Create(new SortedSet<string>(["A", "C"], StringComparer.OrdinalIgnoreCase))));
        var joined = left.Join(right, Site, Code, JoinKind.Inner, JoinRelationship.ManyToOne, 1);
        Assert.Equal(["a"], joined.Column(Site).ToArray());
        var ordinal = DataFrame.Create(Series.Create(["A"], "code", CategorySet.Create(new HashSet<string>(["A"], StringComparer.Ordinal))));
        Assert.Throws<ArgumentException>("right", () => left.Join(ordinal, Site, Code, JoinKind.Inner, JoinRelationship.ManyToOne, 10));
        var duplicates = DataFrame.Create(Series.Create(["a", "A"], "code",
            CategorySet.Create(new HashSet<string>(["A"], StringComparer.OrdinalIgnoreCase))));
        Assert.Throws<ArgumentException>("right", () => left.Join(duplicates, Site, Code, JoinKind.Inner, JoinRelationship.ManyToOne, 10));
    }

    [Fact]
    public void ResolveEachNameCollisionBeforeJoining()
    {
        var frame = Ids(1).WithColumn(ReadOnlySeries.Create(["A"], "site")).WithColumn(ReadOnlySeries.Create([5], "score"));
        var renamed = frame.RenameColumn(Site, "other");
        Assert.Throws<ArgumentException>("right", () => frame.Join(frame, Id, Id, JoinKind.Inner, JoinRelationship.OneToOne, 1));
        Assert.Throws<ArgumentException>("right", () => frame.Join(renamed, Id, Id, JoinKind.Inner, JoinRelationship.OneToOne, 1));
        var right = renamed.DropColumns(Col.Named<int>("score"));
        var result = frame.Join(right, Id, Id, JoinKind.Inner, JoinRelationship.OneToOne, 1);
        Assert.Equal(["id", "site", "score", "other"], result.Select(c => c.Name));
    }

    [Fact]
    public void InvalidJoinArgumentsFailEvenForEmptyFrames()
    {
        var empty = Ids();
        Assert.Throws<ArgumentOutOfRangeException>("kind", () => empty.Join(empty, Id, Id, (JoinKind)8, JoinRelationship.ManyToOne, 0));
        Assert.Throws<ArgumentOutOfRangeException>("relationship", () => empty.Join(empty, Id, Id, JoinKind.Left, (JoinRelationship)9, 0));
        Assert.Throws<ArgumentOutOfRangeException>("maxRows", () => empty.Join(empty, Id, Id, JoinKind.Inner, JoinRelationship.OneToOne, -1));
        var wrong = Col.Named<long>("id");
        Assert.Throws<ArgumentException>("left", () => empty.Join(empty, wrong, wrong, JoinKind.Inner, JoinRelationship.OneToOne, 0));
    }

    private static ReadOnlyDataFrame Ids(params int[] ids) => [ReadOnlySeries.Create(ids, "id")];
}
