// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public sealed class KeyReconciliationTests
{
    private static ColumnRef<string> Site => Col.Named<string>("site");
    private static ColumnRef<string> Code => Col.Named<string>("code");

    [Fact]
    public void ABlankFeeStillHasARecord()
    {
        ReadOnlyDataFrame visits = [ReadOnlySeries.Create(["A", "B"], "site"), ReadOnlySeries.Create([3, 4], "amount")];
        ReadOnlyDataFrame fees = [ReadOnlySeries.Create(["B", "C"], "code"), ReadOnlySeries.Create([double.NaN, 5], "amount")];
        var check = visits.ReconcileKeys(fees, Site, Code, JoinRelationship.ManyToOne);

        Assert.Equal([0], check.LeftOnly.Indices);
        Assert.Equal([1], check.MatchedLeft.Indices);
        Assert.Equal([1], check.RightOnly.Indices);
        Assert.Equal([0], check.MatchedRight.Indices);
        Assert.Equal(1, check.PairCount);
        Assert.Equal(["A"], visits.TakeRows(check.LeftOnly).Column(Site).ToArray());
        Assert.Equal(["C"], fees.TakeRows(check.RightOnly).Column(Code).ToArray());
    }

    [Fact]
    public void MatchedSelectionsKeepTheirOwnOrderEvenWhenPairsCross()
    {
        ReadOnlyDataFrame visits = [ReadOnlySeries.Create(["A", "B"], "site")];
        ReadOnlyDataFrame fees = [ReadOnlySeries.Create(["B", "A"], "code")];
        var check = visits.ReconcileKeys(fees, Site, Code, JoinRelationship.OneToOne);
        Assert.Empty(check.LeftOnly.Indices);
        Assert.Empty(check.RightOnly.Indices);
        Assert.Equal([0, 1], check.MatchedLeft.Indices);
        Assert.Equal([0, 1], check.MatchedRight.Indices);
        var joined = visits.JoinWithPositions(fees, Site, Code, JoinKind.Inner, JoinRelationship.OneToOne, 2);
        Assert.Equal([(0, 1), (1, 0)], joined.LeftRows.Zip(joined.RightRows));
    }

    [Fact]
    public void RepeatedKeysCountAllPairsButSelectEachOriginalRecordOnce()
    {
        var sites = Series.Wrap(["B", "A", "B"], "site");
        var codes = Series.Wrap(["B", "B", "C"], "code");
        DataFrame visits = [sites];
        DataFrame fees = [codes];
        var check = visits.ReconcileKeys(fees, Site, Code, JoinRelationship.ManyToMany);
        sites[1] = "B";
        codes[0] = "C";

        Assert.Equal(4, check.PairCount);
        Assert.Equal([0, 2], check.MatchedLeft.Indices);
        Assert.Equal([0, 1], check.MatchedRight.Indices);
        Assert.Equal([1], check.LeftOnly.Indices);
        Assert.Equal([2], check.RightOnly.Indices);
        int[] visitRecords = [12, 17, 35];
        int[] feeRecords = [70, 80, 90];
        Assert.Equal([12, 35], check.MatchedLeft.Apply(visitRecords));
        Assert.Equal([90], check.RightOnly.Apply(feeRecords));
        Assert.Throws<ArgumentException>("values", () => check.LeftOnly.Apply(visitRecords[..2]));
    }

    [Fact]
    public void RepeatedMissingVisitsStayUnmatchedOnBothSides()
    {
        var id = Col.Named<int>("id");
        var visit = Col.Named<double>("visit");
        ReadOnlyDataFrame left =
        [
            ReadOnlySeries.Create([1, 1, 1, 2], "id"),
            ReadOnlySeries.Create([double.NaN, 2, double.NaN, 2], "visit"),
        ];
        ReadOnlyDataFrame right =
        [
            ReadOnlySeries.Create([1, 1, 1, 1], "id"),
            ReadOnlySeries.Create([double.NaN, double.NaN, 2, 3], "visit"),
        ];
        var check = left.ReconcileKeys(right, [(id, id), (visit, visit)], JoinRelationship.OneToOne);
        Assert.Equal([0, 2, 3], check.LeftOnly.Indices);
        Assert.Equal([0, 1, 3], check.RightOnly.Indices);
        Assert.Equal([1], check.MatchedLeft.Indices);
        Assert.Equal([2], check.MatchedRight.Indices);
        Assert.Equal(1, check.PairCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DuplicateCompleteKeysReportBothPositionsEvenWhenUnmatched(bool repeatLeft)
    {
        var id = Col.Named<int>("id");
        var visit = Col.Named<int>("visit");
        ReadOnlyDataFrame one = [ReadOnlySeries.Create([1], "id"), ReadOnlySeries.Create([1], "visit")];
        ReadOnlyDataFrame repeated = [ReadOnlySeries.Create([2, 2, 2], "id"), ReadOnlySeries.Create([1, 2, 1], "visit")];
        var left = repeatLeft ? repeated : one;
        var right = repeatLeft ? one : repeated;
        var error = Assert.Throws<ArgumentException>(repeatLeft ? "left" : "right", () =>
            left.ReconcileKeys(right, [(id, id), (visit, visit)], JoinRelationship.OneToOne));
        Assert.Contains("rows 0 and 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BothSidesUseTheAgreedComparerForMatchesAndDuplicates()
    {
        var lower = CategorySet.Create(new HashSet<string>(["a"], StringComparer.OrdinalIgnoreCase));
        var upper = CategorySet.Create(new HashSet<string>(["A"], StringComparer.OrdinalIgnoreCase));
        DataFrame left = [Series.Create(["a"], "site", lower)];
        DataFrame right = [Series.Create(["A", "a"], "code", upper)];
        var check = left.ReconcileKeys(right, Site, Code, JoinRelationship.OneToMany);
        Assert.Equal([0], check.MatchedLeft.Indices);
        Assert.Equal([0, 1], check.MatchedRight.Indices);
        Assert.Equal(2, check.PairCount);
        Assert.Throws<ArgumentException>("right", () => left.ReconcileKeys(right, Site, Code, JoinRelationship.OneToOne));
    }

    [Fact]
    public void EmptyFramesStillRequireValidKeyPairsAndARelationship()
    {
        ReadOnlyDataFrame empty = [ReadOnlySeries.Create<string>([], "site"), ReadOnlySeries.Create<string>([], "code")];
        const JoinRelationship unique = JoinRelationship.OneToOne;
        Assert.Throws<ArgumentNullException>("leftKey", () => empty.ReconcileKeys(empty, null!, Code, unique));
        Assert.Throws<ArgumentNullException>("rightKey", () => empty.ReconcileKeys(empty, Site, null!, unique));
        Assert.Throws<ArgumentNullException>("keys", () => empty.ReconcileKeys(empty, null!, unique));
        Assert.Throws<ArgumentException>("keys", () => empty.ReconcileKeys(empty, [], unique));
        Assert.Throws<ArgumentException>("keys", () => empty.ReconcileKeys(empty, [(Site, Site), (Site, Code)], unique));
        Assert.Throws<ArgumentException>("keys", () => empty.ReconcileKeys(empty, [(Site, Site), (Code, Site)], unique));
        Assert.Throws<ArgumentOutOfRangeException>("relationship", () => empty.ReconcileKeys(empty, Site, Code, (JoinRelationship)9));
    }

    [Fact]
    public void ACountLargerThanAnArrayNeedsSpaceOnlyForTheInputs()
    {
        const int count = 46_341;
        var id = Col.Named<int>("id");
        ReadOnlyDataFrame repeated = [ReadOnlySeries.Create(new int[count], "id")];
        var before = AllocationCounter.Start();
        var check = repeated.ReconcileKeys(repeated, id, id, JoinRelationship.ManyToMany);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(2_147_488_281L, check.PairCount);
        Assert.Equal(count, check.MatchedLeft.Count);
        Assert.Equal(count, check.MatchedRight.Count);
        Assert.Empty(check.LeftOnly.Indices);
        Assert.Empty(check.RightOnly.Indices);
        // Two arrays of pair positions would take over 16 GiB. Allow 2 MiB for the index and selections.
        Assert.InRange(allocated, 0, 2 << 20);
        Assert.Throws<InvalidOperationException>(() =>
            repeated.Join(repeated, id, id, JoinKind.Inner, JoinRelationship.ManyToMany, int.MaxValue));
    }
}
