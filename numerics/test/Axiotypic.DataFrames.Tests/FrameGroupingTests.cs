// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.DataFrames;

public sealed class FrameGroupingTests
{
    [Fact]
    public void DifferentKeysThatSortEquallyStayTiedUntilTheNextSortColumn()
    {
        // The levels distinguish decimal scales, but the numeric order compares 1 and 1.0 as equal.
        var byScale = EqualityComparer<decimal>.Create(
            (x, y) => x == y && x.Scale == y.Scale, x => HashCode.Combine(x, x.Scale));
        var levels = CategorySet.Create(new HashSet<decimal>([1m, 1.0m, 2m], byScale));
        var key = Col.Named<decimal>("code");
        var id = Col.Named<int>("id");
        var frame = DataFrame.Create(Series.Create([1m, 2m, 1.0m, 1m], "code", levels),
            Series.Create([4, 1, 3, 2], "id"));

        Assert.Equal(3, frame.GroupByColumns(key).Count);
        var ascending = frame.SortRows(key.Ascending(MissingPlacement.Last));
        Assert.Equal([4, 3, 2, 1], ascending.Column(id).ToArray());
        var descending = frame.SortRows(key.Descending(MissingPlacement.First), id.Ascending(MissingPlacement.Last));
        Assert.Equal([1, 2, 3, 4], descending.Column(id).ToArray());
    }

    [Fact]
    public void CharacterCodesAreNotNumericMeasurements()
    {
        var code = Col.Named<char>("code");
        Assert.Throws<ArgumentException>("column", () => code.Mean());
        Assert.Throws<ArgumentException>("column", () => code.Mean(MissingValueHandling.Omit));
    }

    [Fact]
    public void ProfilesCountOnlyDistinctPresentValuesAndUseTheCategoryComparer()
    {
        var levels = CategorySet.Create(new SortedSet<string>(["A", "B", "unused"], StringComparer.OrdinalIgnoreCase));
        var site = Col.Named<string>("site");
        var data = DataFrame.Create(Series.Create(["B", "a", "A", "b"], "site", levels),
            Series.Create([0.0, double.NaN, -0.0, double.NaN], "hours"), Series.Create([0, 1, 2, 3], "row"));
        var profiles = data.Profile();
        Assert.Equal(3, profiles.Count);
        Assert.Equal("site", profiles[0].Column.Name);
        Assert.Same(levels, profiles[0].Column.Categories);
        Assert.Equal(2, profiles[0].DistinctCount);
        Assert.Equal(4, profiles[0].PresentCount);
        Assert.Equal("hours", profiles[1].Column.Name);
        Assert.Equal(1, profiles[1].Column.Index);
        Assert.Equal(2, profiles[1].MissingCount);
        Assert.Equal(2, profiles[1].PresentCount);
        Assert.Equal(1, profiles[1].DistinctCount);
        Assert.Equal([1, 2, 0, 3], data.SortRows(site.Ascending(MissingPlacement.Last)).Column<int>("row").ToArray());
        Assert.Equal(2, data.GroupByColumns(site).Count);
    }

    [Fact]
    public void GrowingTheKeyTablePreservesEarlierPositionsAndMissingGroups()
    {
        var key = Col.Named<double>("key");
        double[] values = [double.NaN, .. Enumerable.Range(0, 2000).Select(i => (double)i), -0.0, double.NaN, 1999.0];
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "key"));
        var groups = frame.GroupByColumns(key);
        Assert.Equal(2001, groups.Count);
        Assert.Equal(2000, frame.Profile()[0].DistinctCount);
        Assert.Equal([0, 2002], groups.Members(0).Indices);
        Assert.Equal([1, 2001], groups.Members(1).Indices);
        Assert.Equal([2000, 2003], groups.Members(2000).Indices);
    }

    [Fact]
    public void GroupOnceAndComputeCountsAndMeansWithoutRemovingParticipants()
    {
        var site = Col.Named<string>("site");
        var hours = Col.Named<double>("hours");
        var frame = ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([" A ", " B ", "B", "A", "A"], "site"),
            ReadOnlySeries.Create([0.0, 2, 0, 2, double.NaN], "hours"));

        var clean = frame.SelectColumns(site, hours).WithColumn(site.Trim());
        var groups = clean.GroupByColumns(site);
        var bySite = groups.Summarize(
            Rows.Count().As("participants"),
            hours.CountPresent().As("recorded"),
            hours.Mean(MissingValueHandling.Omit).As("mean_hours"));
        Assert.Equal(2, groups.Count);
        Assert.Equal([0, 3, 4], groups.Members(0).Indices);
        Assert.Equal([1, 2], groups.Members(1).Indices);
        Assert.Equal(["A", "B"], bySite.Column(site).ToArray());
        Assert.Equal([3, 2], bySite.Column<int>("participants").ToArray());
        Assert.Equal([2, 2], bySite.Column<int>("recorded").ToArray());
        Assert.Equal([1.0, 1], bySite.Column<double>("mean_hours").ToArray());
        Assert.Equal([double.NaN, 1], groups.Summarize(hours.Mean()).Column<double>("hours_mean").ToArray());
        Assert.Equal(" A ", frame.Column(site)[0]);

        var sorted = clean.SortRows(site.Descending(MissingPlacement.Last), hours.Descending(MissingPlacement.First));
        var again = sorted.GroupByColumns(site).Summarize(Rows.Count(), hours.Mean(MissingValueHandling.Omit));
        Assert.Equal(["B", "A"], again.Column(site).ToArray());
        Assert.Equal([2, 3], again.Column<int>("count").ToArray());
        Assert.Equal([1.0, 1], again.Column<double>("hours_mean").ToArray());
    }

    [Fact]
    public void CompositeKeysMatchCategoryAliasesAndMissingValuesAndKeepFirstKeyOrder()
    {
        var site = Col.Named<string>("site");
        var time = Col.Named<double>("time");
        var levels = new HashSet<string>(["A", "B", "unused"], StringComparer.OrdinalIgnoreCase);
        var labels = Series.Create(["b", "A", "B", "a", "B", "A"], "site", CategorySet.Create(levels));
        labels.ValueLabels.Add("A", "First");
        var frame = DataFrame.Create(labels, Series.Create([double.NaN, 1, 0, 1, double.NaN, 2], "time"),
            Series.Create([10, 11, 12, 13, 14, 15], "id"));
        var groups = frame.GroupByColumns(site, time);
        Assert.True(groups.HasDuplicates);
        Assert.Equal(4, groups.Count);
        Assert.Equal([0, 4], groups.Members(0).Indices);
        Assert.Equal([1, 3], groups.Members(1).Indices);
        Assert.Equal([0, 1, 3, 4], groups.DuplicateRows().Indices);
        Assert.Equal([10, 11, 13, 14], groups.DuplicateRows().Apply(frame.Column<int>("id").ToArray()));
        Assert.Equal([10, 11, 12, 15], frame.DistinctRows(DuplicateRetention.First, site, time).Column<int>("id").ToArray());
        Assert.Equal([14, 13, 12, 15], frame.DistinctRows(DuplicateRetention.Last, site, time).Column<int>("id").ToArray());

        var result = groups.Summarize(Rows.Count());
        Assert.Equal(["b", "A", "B", "A"], result.Column(site).ToArray());
        Assert.Equal([2, 2, 1, 1], result.Column<int>("count").ToArray());
        var keys = Assert.IsType<ReadOnlySeries<string>>(result[0]);
        levels.Clear();
        labels.ValueLabels.Clear();
        Assert.Contains("unused", keys.Categories);
        Assert.True(keys.Categories.Contains("b"));
        Assert.Equal("First", keys.ValueLabels["A"]);
    }

    [Fact]
    public void ManyPairsOfKeysGroupLikeAReferenceInEitherOrder()
    {
        var random = new Pcg64Dxsm(20261228);
        int[] first = [.. Enumerable.Range(0, 5_000).Select(_ => random.NextInt32(80))];
        int[] second = [.. first.Select(_ => random.NextInt32(80))];
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(first, "a"), ReadOnlySeries.Create(second, "b"));
        var (a, b) = (Col.Named<int>("a"), Col.Named<int>("b"));

        // GroupBy lists its groups, and the rows in each, in order of first appearance too.
        var expected = Enumerable.Range(0, first.Length)
            .GroupBy(row => (first[row], second[row])).Select(g => g.ToArray()).ToArray();
        foreach (var groups in new[] { frame.GroupByColumns(a, b), frame.GroupByColumns(b, a) })
        {
            Assert.Equal(
                expected, Enumerable.Range(0, groups.Count).Select(group => groups.Members(group).Indices.ToArray()));
        }
    }

    [Fact]
    public void ThreeKeysKeepEarlierGroupsAndCountDistinctValuesOnBothSidesOfAMissingValue()
    {
        int[] a = [0, 0, 1, 0, 0, 0, 0, 1, 0];
        string[] b = ["x", "y", "x", "x", "x", "y", "x", "x", "x"];
        double[] c = [1, 1, 1, double.NaN, 1, 1, double.NaN, 1, 1];
        double[] values = [3, 3, double.NaN, 4, double.NaN, 3, 5, double.NaN, 4];
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(a, "a"), ReadOnlySeries.Create(b, "b"),
            ReadOnlySeries.Create(c, "c"), ReadOnlySeries.Create(values, "value"));
        var value = Col.Named<double>("value");
        var groups = frame.GroupByColumns(Col.Named<int>("a"), Col.Named<string>("b"), Col.Named<double>("c"));
        var expected = Enumerable.Range(0, a.Length).GroupBy(row => (a[row], b[row], c[row]));
        Assert.Equal(expected.Select(g => g.ToArray()),
            Enumerable.Range(0, groups.Count).Select(group => groups.Members(group).Indices.ToArray()));

        var counts = groups.Summarize(value.CountDistinct(), value.CountDistinct(MissingValueHandling.Omit).As("present"));
        Assert.Equal<NaInt<int>>([NaInt<int>.Na, 1, NaInt<int>.Na, 2], counts.Column<NaInt<int>>("value_distinct").ToArray());
        Assert.Equal<NaInt<int>>([2, 1, NaInt<int>.Na, 2], counts.Column<NaInt<int>>("present").ToArray());
    }

    [Fact]
    public void SortUsesDeclaredOrderThenDirectionAndKeepsTiesStable()
    {
        var code = Col.Named<int>("code");
        var age = Col.Named<double>("age");
        var levels = CategorySet.CreateOrdered(20, 10, 30);
        var frame = DataFrame.Create(Series.Create([10, 20, 20, 20, 10, 20], "code", levels),
            Series.Create([0.0, 3, double.NaN, 3, 1, 4], "age"), Series.Create([0, 1, 2, 3, 4, 5], "row"));
        var sorted = frame.SortRows(code.Ascending(MissingPlacement.Last), age.Descending(MissingPlacement.First));
        Assert.Equal([2, 5, 1, 3, 4, 0], sorted.Column<int>("row").ToArray());
        Assert.Equal([1, 3, 5, 2, 0, 4], frame.SortRows(code.Ascending(MissingPlacement.Last),
            age.Ascending(MissingPlacement.Last)).Column<int>("row").ToArray());
        var groups = sorted.GroupByColumns(code);
        var keys = Assert.IsType<ReadOnlySeries<int>>(groups.Summarize()[0]);
        Assert.Equal([20, 10], keys.ToArray());
        Assert.True(keys.Categories.IsOrdered);
        Assert.Equal([20, 10, 30], keys.Categories.ToArray());
        Assert.Throws<InvalidOperationException>(() => groups.Summarize(code.Mean()));
        Assert.Equal([0, 1, 2, 3, 4, 5], frame.Column<int>("row").ToArray());
    }

    [Fact]
    public void RandomSortsMatchAStableSortOfTheValues()
    {
        var random = new Pcg64Dxsm(20261228);
        double[] pool = [double.NaN, double.NegativeInfinity, -1.5, -0.0, 0.0, 2, double.PositiveInfinity];
        NaValue<string>[] levels = ["low", "medium", "high", "unused"];
        for (var trial = 0; trial < 500; trial++)
        {
            var count = random.NextInt32(60);
            double[] x = [.. Enumerable.Range(0, count).Select(_ => pool[random.NextInt32(pool.Length)])];
            NaInt<int>[] n = [.. x.Select(_ => random.NextInt32(4) == 0 ? NaInt<int>.Na : random.NextInt32(-3, 4))];
            NaValue<string>[] stage =
                [.. x.Select(_ => random.NextInt32(4) == 0 ? default : levels[random.NextInt32(3)])];
            var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(x, "x"), ReadOnlySeries.Create(n, "n"),
                Series.Create(stage, "stage", CategorySet.CreateOrdered(levels)).AsReadOnly(),
                ReadOnlySeries.Create(Enumerable.Range(0, count).ToArray(), "row"));

            // The reference sorts numbers, with NaN for a missing key.
            (ColumnRef Column, double[] Values)[] keys =
            [
                (Col.Named<double>("x"), x),
                (Col.Named<NaInt<int>>("n"), [.. n.Select(value => value.IsNa ? double.NaN : (int)value)]),
                (Col.Named<NaValue<string>>("stage"),
                    [.. stage.Select(value => value.HasValue ? Array.IndexOf(levels, value) : double.NaN)]),
            ];
            keys = [.. keys.OrderBy(_ => random.NextUInt32())];
            var expected = Enumerable.Range(0, count).OrderBy(_ => 0);
            var order = new List<RowSort>();
            foreach (var (column, values) in keys.Take(1 + random.NextInt32(keys.Length)))
            {
                var missing = random.NextInt32(2) == 0 ? MissingPlacement.First : MissingPlacement.Last;
                var descending = random.NextInt32(2) == 0;
                order.Add(descending ? column.Descending(missing) : column.Ascending(missing));
                expected = missing == MissingPlacement.First
                    ? expected.ThenByDescending(row => double.IsNaN(values[row]))
                    : expected.ThenBy(row => double.IsNaN(values[row]));
                expected = descending
                    ? expected.ThenByDescending(row => values[row])
                    : expected.ThenBy(row => values[row]);
            }

            Assert.Equal(expected, frame.SortRows([.. order]).Column<int>("row").ToArray());
        }
    }

    [Fact]
    public void MissingKeysFormOneGroupAndAbsenceDoesNotBecomeZero()
    {
        var site = Col.Named<NaValue<string>>("site");
        var fee = Col.Named<NaValue<decimal>>("fee");
        var n = Col.Named<NaInt<int>>("n");
        NaValue<string>[] sites = [default, "B", default, "B", "A"];
        NaValue<decimal>[] fees = [12.50m, default, 0m, default, 1.0000000000000001m];
        NaInt<int>[] counts = [1, NaInt<int>.Na, 2, NaInt<int>.Na, 4];
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(fees, "fee"),
            ReadOnlySeries.Create(counts, "n"));
        var result = frame.GroupByColumns(site).Summarize(Rows.Count(), n.Mean(MissingValueHandling.Omit),
            fee.Mean(MissingValueHandling.Omit), fee.CountPresent());
        Assert.Equal([2, 2, 1], result.Column<int>("count").ToArray());
        Assert.Equal([2, 0, 1], result.Column<int>("fee_present").ToArray());
        Assert.Equal([1.5, double.NaN, 4], result.Column<double>("n_mean").ToArray());
        Assert.Equal<NaValue<decimal>>([6.25m, default, 1.0000000000000001m], result.Column<NaValue<decimal>>("fee_mean").ToArray());
        Assert.Equal(1, frame.DropMissing(site, n).RowCount);
        Assert.Equal(3, frame.DropMissing(fee).RowCount);
        Assert.Equal<NaValue<string>>(["B", "B", "A", default, default],
            frame.SortRows(site.Descending(MissingPlacement.Last)).Column(site).ToArray());
    }

    [Fact]
    public void DecimalOverflowIsDifferentFromAnAbsentMean()
    {
        var fee = Col.Named<NaValue<decimal>>("fee");
        var site = Col.Named<int>("site");
        var exact = Col.Named<decimal>("exact");
        NaValue<decimal>[] values = [decimal.MaxValue, 1m, default];
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1, 1, 1], "site"),
            ReadOnlySeries.Create(values, "fee"), ReadOnlySeries.Create([1m, 2m, 2m], "exact"));
        var groups = frame.GroupByColumns(site);
        var means = groups.Summarize(fee.Mean(), exact.Mean());
        Assert.False(means.Column<NaValue<decimal>>("fee_mean")[0].HasValue);
        Assert.Equal(5m / 3m, means.Column<NaValue<decimal>>("exact_mean")[0].Value);
        Assert.Throws<OverflowException>(() => groups.Summarize(fee.Mean(MissingValueHandling.Omit)));
    }

    [Fact]
    public void TheExistingFloatingMeanHandlesAnOverflowingIntermediateSum()
    {
        var value = Col.Named<double>("v");
        var key = Col.Named<int>("key");
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1, 1, 2, 2], "key"),
            ReadOnlySeries.Create([double.MaxValue, double.MaxValue, double.NaN, double.NaN], "v"));
        var result = frame.GroupByColumns(key).Summarize(value.Mean(MissingValueHandling.Omit), value.CountPresent());
        Assert.Equal([double.MaxValue, double.NaN], result.Column<double>("v_mean").ToArray());
        Assert.Equal([2, 0], result.Column<int>("v_present").ToArray());
    }

    [Fact]
    public void EmptyGroupsRetainTypedKeysAndValidateReferencesAndOutputNames()
    {
        var key = Col.Named<string>("key");
        var number = Col.Named<int>("n");
        var levels = CategorySet.CreateOrdered("red", "blue");
        var frame = DataFrame.Create(Series.Create(Array.Empty<string>(), "key", levels),
            Series.Create(Array.Empty<int>(), "n"));
        var groups = frame.GroupByColumns(key);
        Assert.Equal(0, groups.Count);
        Assert.False(groups.HasDuplicates);
        Assert.Empty(groups.DuplicateRows().Indices);
        var result = groups.Summarize(number.Mean(), Rows.Count());
        Assert.Empty(result.Column<double>("n_mean"));
        Assert.Empty(result.Column<int>("count"));
        Assert.Equal(["red", "blue"], Assert.IsType<ReadOnlySeries<string>>(result[0]).Categories.ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => groups.Members(0));
        Assert.Throws<ArgumentException>(() => groups.Summarize(Rows.Count().As("key")));
        Assert.Throws<ArgumentException>(() => groups.Summarize(Rows.Count(), Rows.Count()));
        Assert.Throws<ArgumentException>(() => groups.Summarize(Col.Named<double>("n").Mean()));
        Assert.Throws<ArgumentException>(() => frame.GroupByColumns());
        Assert.Throws<ArgumentException>(() => frame.GroupByColumns(key, key));
        Assert.Throws<ArgumentException>(() => frame.GroupByColumns(Col.Named<string>("unknown")));
        Assert.Throws<ArgumentException>(() => frame.SortRows());
        Assert.Throws<ArgumentException>(() => frame.DropMissing());
        Assert.Throws<ArgumentOutOfRangeException>(() => number.Mean((MissingValueHandling)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => key.Ascending((MissingPlacement)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => frame.DistinctRows((DuplicateRetention)99, key));
    }
}
