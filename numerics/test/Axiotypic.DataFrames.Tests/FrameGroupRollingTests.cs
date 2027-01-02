// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.DataFrames;

public sealed class FrameGroupRollingTests
{
    private const double Gap = double.NaN;
    private static readonly ColumnRef<string> s_site = Col.Named<string>("site");
    private static readonly ColumnRef<double> s_score = Col.Named<double>("score");

    private static FrameGroups Group<T>(string[] sites, T[] scores) where T : IEquatable<T> =>
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(scores, "score"))
            .GroupByColumns(s_site);

    private static FrameGroups One<T>(params T[] scores) where T : IEquatable<T> =>
        Group([.. Enumerable.Repeat("A", scores.Length)], scores);

    [Theory]
    [InlineData(1, new[] { 1, 1, 0, 0, 1, 1, 1, 0, 0 })]
    [InlineData(2, new[] { 1, 1, 1, 0, 2, 1, 2, 1, 0 })]
    [InlineData(3, new[] { 1, 1, 1, 0, 2, 2, 2, 2, 0 })]
    [InlineData(4, new[] { 1, 1, 1, 0, 2, 2, 3, 2, 0 })]
    [InlineData(int.MaxValue, new[] { 1, 1, 1, 0, 2, 2, 3, 2, 0 })]
    public void AGapTakesUpARowAndEachGroupHasItsOwnWindows(int window, int[] expected)
    {
        var groups = Group(["A", "B", "A", "C", "B", "A", "A", "B", "C"], [2, 10, Gap, Gap, 12, 4, 8, Gap, Gap]);
        var counts = groups.RollingCountPresent(s_score, window);
        Assert.Equal(expected, counts.ToArray());
        Assert.Equal("score_rolling_present", counts.Name);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(40)]
    [InlineData(1000)]
    public void CountsMatchAScanOfEachWindow(int window)
    {
        const int Rows = 500;
        var random = new Pcg64Dxsm(1657);
        var sites = new string[Rows];
        var visits = new int[Rows];
        var scores = new double[Rows];
        for (int i = 0; i < Rows; i++)
        {
            sites[i] = random.NextInt32(4) is var site and > 0 ? $"S{site}" : null!;
            visits[i] = random.NextInt32(3);
            // One in three is a gap and one in three is a recorded zero.
            scores[i] = random.NextInt32(3) switch { 0 => Gap, 1 => 0, _ => i };
        }

        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(visits, "visit"),
            ReadOnlySeries.Create(scores, "score"));
        var expected = new int[Rows];
        for (int row = 0; row < Rows; row++)
        {
            // Walk back from each row, without the groups under test.
            int covered = 0;
            for (int earlier = row; earlier >= 0 && covered < window; earlier--)
            {
                if (sites[earlier] == sites[row] && visits[earlier] == visits[row])
                {
                    covered++;
                    expected[row] += double.IsNaN(scores[earlier]) ? 0 : 1;
                }
            }
        }

        var groups = frame.GroupByColumns(s_site, Col.Named<int>("visit"));
        Assert.Equal(12, groups.Count);
        Assert.Equal(expected, groups.RollingCountPresent(s_score, window).ToArray());
    }

    [Fact]
    public void EmptyInputSingleRowsAndGroupsWithoutValuesNeedNoSpecialCase()
    {
        Assert.Empty(One<double>().RollingCountPresent(s_score, 3));
        Assert.Equal([1], One(0.0).RollingCountPresent(s_score, 3).ToArray());
        Assert.Equal([0, 0, 0], One(Gap, Gap, Gap).RollingCountPresent(s_score, 2).ToArray());
    }

    [Fact]
    public void MissingKeysShareAWindowOnlyWhenEveryGroupingColumnMatches()
    {
        var participant = Col.Named<string>("participant");
        ReadOnlyDataFrame visits =
        [
            ReadOnlySeries.Create<string>([null!, null!, null!], "participant"),
            ReadOnlySeries.Create(["A", "B", "A"], "site"),
            ReadOnlySeries.Create([2.0, 10, 5], "score"),
        ];
        Assert.Equal([1, 2, 3], visits.GroupByColumns(participant).RollingCountPresent(s_score, 3).ToArray());
        Assert.Equal([1, 1, 2], visits.GroupByColumns(participant, s_site).RollingCountPresent(s_score, 3).ToArray());
    }

    [Fact]
    public void EachTypeUsesItsOwnMissingValue()
    {
        int[] expected = [1, 1, 1];
        Assert.Equal(expected, One("low", null!, "high").RollingCountPresent(Col.Named<string>("score"), 2).ToArray());
        Assert.Equal(expected, One(0f, float.NaN, 1f).RollingCountPresent(Col.Named<float>("score"), 2).ToArray());
        Assert.Equal(expected, One<NaInt<int>>(0, NaInt<int>.Na, 1).RollingCountPresent(Col.Named<NaInt<int>>("score"), 2).ToArray());
        Assert.Equal(expected,
            One<NaValue<decimal>>(0m, default, 1m).RollingCountPresent(Col.Named<NaValue<decimal>>("score"), 2).ToArray());
        Assert.Equal([1, 2, 2], One(0, 0, 0).RollingCountPresent(Col.Named<int>("score"), 2).ToArray());
        Assert.Equal([1, 2, 2], One(0m, 0m, 0m).RollingCountPresent(Col.Named<decimal>("score"), 2).ToArray());
    }

    [Fact]
    public void ACategoricalColumnCanBeCountedAndTheCountsDropItsMetadata()
    {
        var codes = Series.Create([1.0, Gap, 2], "score", CategorySet.CreateOrdered(1.0, 2));
        codes.ValueLabels.Add(1, "low");
        var groups = DataFrame.Create(Series.Create(["A", "A", "A"], "site"), codes).GroupByColumns(s_site);
        var counts = groups.RollingCountPresent(s_score, 2);
        Assert.Equal([1, 1, 1], counts.ToArray());
        Assert.False(counts.IsCategorical);
        Assert.False(counts.HasValueLabels);
    }

    [Fact]
    public void ChangingOnlyTheDatesLeavesTheWindowsUnchanged()
    {
        var day = new DateOnly(2026, 1, 5);
        var close = Count([day, day.AddDays(1), day.AddDays(2), day.AddDays(3)]);
        var irregular = Count([day, day, day.AddDays(400), day.AddDays(401)]);
        Assert.Equal([1, 1, 1, 2], close);
        Assert.Equal(close, irregular);

        static int[] Count(DateOnly[] dates) =>
            ReadOnlyDataFrame.Create(ReadOnlySeries.Create(["A", "A", "A", "A"], "site"), ReadOnlySeries.Create(dates, "date"),
                ReadOnlySeries.Create([1, Gap, 3, 4], "score"))
            .SortRows(Col.Named<DateOnly>("date").Ascending(MissingPlacement.Last))
            .GroupByColumns(s_site).RollingCountPresent(s_score, 2).ToArray();
    }

    [Fact]
    public void TheCallKeepsTheSourceAndTheGroupsAndTheCountsDoNotFollowLaterEdits()
    {
        var scores = Series.Create([1, Gap, 4, 8], "score");
        var groups = DataFrame.Create(Series.Create(["A", "B", "A", "B"], "site"), scores).GroupByColumns(s_site);
        var counts = groups.RollingCountPresent(s_score, 2);
        Assert.Equal([1, Gap, 4, 8], scores.ToArray());
        Assert.Equal([0, 2], groups.Members(0).Indices);
        Assert.Equal([1, 3], groups.Members(1).Indices);
        scores[0] = Gap;
        Assert.Equal([1, 0, 2, 1], counts.ToArray());
    }

    [Fact]
    public void InvalidWindowsAndColumnsAreRejected()
    {
        foreach (int window in new[] { 0, -1, int.MinValue })
        {
            Assert.Throws<ArgumentOutOfRangeException>("window", () => One(1.0).RollingCountPresent(s_score, window));
            Assert.Throws<ArgumentOutOfRangeException>("window", () => One<double>().RollingCountPresent(s_score, window));
        }

        Assert.Throws<ArgumentException>("column", () => One(1).RollingCountPresent(s_score, 1));
        Assert.Throws<ArgumentException>("column", () => One(1.0).RollingCountPresent(Col.Named<double>("unknown"), 1));
        Assert.Throws<ArgumentNullException>("column", () => One(1.0).RollingCountPresent((ColumnRef<double>)null!, 1));
    }

    [Fact]
    public void AWindowWithTooFewPresentValuesIsMissingAndAnEarlyReadingLeavesIt()
    {
        var groups = Group(["A", "B", "A", "C", "B", "A", "A", "B", "C"], [2, 10, Gap, Gap, 12, 4, 8, Gap, Gap]);
        var sums = groups.RollingSum(s_score, 3, 2);
        var means = groups.RollingMean(s_score, 3, 2);
        Assert.Equal([Gap, Gap, Gap, Gap, 22, 6, 12, 22, Gap], sums.ToArray());
        Assert.Equal([Gap, Gap, Gap, Gap, 11, 3, 6, 11, Gap], means.ToArray());
        Assert.Equal("score_rolling_sum", sums.Name);
        Assert.Equal("score_rolling_mean", means.Name);
        Assert.Equal([2, 10, 2, Gap, 22, 6, 12, 22, Gap], groups.RollingSum(s_score, 3, 1).ToArray());
        Assert.Equal([2, 10, 2, Gap, 11, 3, 6, 11, Gap], groups.RollingMean(s_score, 3, 1).ToArray());
        Assert.All(groups.RollingSum(s_score, 3, 3), sum => Assert.True(double.IsNaN(sum)));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(7, 7)]
    [InlineData(40, 5)]
    [InlineData(1000, 1)]
    public void SumsAndMeansMatchAScanOfEachWindow(int window, int minimumPresent)
    {
        const int Rows = 500;
        // Quarters are exact in binary, so sums are too. A mean is at most 2,500, and two units in its last place are 1e-12.
        const double MeanTolerance = 1e-12;
        var random = new Pcg64Dxsm(1657);
        var sites = new string[Rows];
        var visits = new int[Rows];
        var counts = new NaInt<int>[Rows];
        var fees = new NaValue<decimal>[Rows];
        var scores = new double[Rows];
        for (int i = 0; i < Rows; i++)
        {
            sites[i] = random.NextInt32(4) is var site and > 0 ? $"S{site}" : null!;
            visits[i] = random.NextInt32(3);
            bool gap = random.NextInt32(6) == 0;
            int quarters = random.NextInt32(4) == 0 ? 0 : random.NextInt32(-9999, 10000);
            counts[i] = gap ? NaInt<int>.Na : quarters;
            fees[i] = gap ? NaValue<decimal>.Na : quarters / 4m;
            scores[i] = gap ? Gap : quarters / 4.0;
        }

        var groups = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(visits, "visit"),
            ReadOnlySeries.Create(counts, "count"), ReadOnlySeries.Create(fees, "fee"), ReadOnlySeries.Create(scores, "score"))
            .GroupByColumns(s_site, Col.Named<int>("visit"));
        var count = Col.Named<NaInt<int>>("count");
        var fee = Col.Named<NaValue<decimal>>("fee");
        var (countSums, countMeans) = (groups.RollingSum(count, window, minimumPresent), groups.RollingMean(count, window, minimumPresent));
        var (feeSums, feeMeans) = (groups.RollingSum(fee, window, minimumPresent), groups.RollingMean(fee, window, minimumPresent));
        var (sums, means) = (groups.RollingSum(s_score, window, minimumPresent), groups.RollingMean(s_score, window, minimumPresent));
        int missing = 0;
        for (int row = 0; row < Rows; row++)
        {
            int covered = 0;
            int present = 0;
            long total = 0;
            for (int earlier = row; earlier >= 0 && covered < window; earlier--)
            {
                if (sites[earlier] == sites[row] && visits[earlier] == visits[row])
                {
                    covered++;
                    if (fees[earlier].HasValue)
                    {
                        present++;
                        total += (long)(fees[earlier].Value * 4);
                    }
                }
            }

            if (present < minimumPresent)
            {
                missing++;
                Assert.Equal((NaInt<long>.Na, NaValue<decimal>.Na, NaValue<decimal>.Na), (countSums[row], feeSums[row], feeMeans[row]));
                Assert.Equal((Gap, Gap, Gap), (countMeans[row], sums[row], means[row]));
                continue;
            }

            Assert.Equal(total, (long)countSums[row]);
            Assert.Equal(total / 4m, feeSums[row].Value);
            Assert.Equal(total / 4.0, sums[row]);
            Assert.Equal(total / 4m / present, feeMeans[row].Value, 20);
            Assert.Equal((double)total / present, countMeans[row], 4 * MeanTolerance);
            Assert.Equal(total / 4.0 / present, means[row], MeanTolerance);
        }

        Assert.InRange(missing, 1, Rows - 50);
    }

    [Fact]
    public void AWindowOfAWholeGroupGivesTheGroupedSumAndMean()
    {
        // Sevenths are not exact, so this also compares the rounding.
        var scores = Enumerable.Range(0, 60).Select(i => i % 7 == 3 ? Gap : (i - 31) / 7.0).ToArray();
        var groups = Group([.. Enumerable.Range(0, 60).Select(i => i % 2 == 0 ? "A" : "B")], scores);
        var summary = groups.Summarize(s_score.Sum(Missing.Omit), s_score.Mean(Missing.Omit));
        Assert.Equal(summary.Column<double>("score_sum").ToArray(), groups.RollingSum(s_score, 30, 1).ToArray()[^2..]);
        Assert.Equal(summary.Column<double>("score_mean").ToArray(), groups.RollingMean(s_score, 30, 1).ToArray()[^2..]);
    }

    [Fact]
    public void AValueThatLeavesTheWindowHasNoFurtherEffect()
    {
        // Subtracting 1e16 from a running sum would leave 2 on the third row, because 1e16 + 1 rounds to 1e16.
        var large = One(1e16, 1, 2, 3);
        Assert.Equal([1e16, 1e16, 3, 5], large.RollingSum(s_score, 2, 1).ToArray());
        Assert.Equal([1e16, 5e15, 1.5, 2.5], large.RollingMean(s_score, 2, 1).ToArray());

        var infinite = One(double.PositiveInfinity, 1, 2);
        Assert.Equal([double.PositiveInfinity, double.PositiveInfinity, 3], infinite.RollingSum(s_score, 2, 1).ToArray());
        Assert.Equal([double.PositiveInfinity, double.PositiveInfinity, 1.5], infinite.RollingMean(s_score, 2, 1).ToArray());

        var extreme = One(double.MaxValue, double.MaxValue, 1);
        Assert.Equal([double.MaxValue, double.PositiveInfinity, double.MaxValue], extreme.RollingSum(s_score, 2, 1).ToArray());
        Assert.Equal([double.MaxValue, double.MaxValue, double.MaxValue / 2], extreme.RollingMean(s_score, 2, 1).ToArray());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AShortWindowOfALargeGroupAllocatesLittleMoreThanItsResult(int window)
    {
        const int Rows = 100_000;
        var groups = One([.. Enumerable.Range(0, Rows).Select(i => i % 10 == 0 ? Gap : i)]);
        Assert.InRange(AllocationCounter.Allocated(() => groups.RollingSum(s_score, window, 1)), Rows * 8, (Rows * 8) + 4096);
        Assert.InRange(AllocationCounter.Allocated(() => groups.RollingMean(s_score, window, 1)), Rows * 8, (Rows * 8) + 4096);
    }

    [Fact]
    public void OnlyAWindowWithEnoughValuesCanOverflow()
    {
        var wide = Col.Named<long>("score");
        var values = One(long.MaxValue - 1, 1, 2);
        Assert.Equal<NaInt<long>>([long.MaxValue - 1, 1, 2], values.RollingSum(wide, 1, 1).ToArray());
        Assert.Throws<OverflowException>(() => values.RollingSum(wide, 2, 1));
        Assert.Throws<OverflowException>(() => One(long.MinValue, -1).RollingSum(wide, 2, 1));
        Assert.Throws<OverflowException>(() => One(long.MaxValue).RollingSum(wide, 1, 1));
        Assert.Equal<NaInt<long>>([NaInt<long>.Na], One(ulong.MaxValue).RollingSum(Col.Named<ulong>("score"), 2, 2).ToArray());
        Assert.Throws<OverflowException>(() => One(ulong.MaxValue).RollingSum(Col.Named<ulong>("score"), 2, 1));

        // The second addition does not fit, although the whole window would.
        Assert.Throws<OverflowException>(() => One(long.MaxValue - 1, 2, -2).RollingSum(wide, 3, 3));
        Assert.Equal<NaInt<long>>([NaInt<long>.Na, NaInt<long>.Na, long.MaxValue - 1],
            One(-2, 2, long.MaxValue - 1).RollingSum(wide, 3, 3).ToArray());

        var fee = Col.Named<decimal>("score");
        Assert.Throws<OverflowException>(() => One(decimal.MaxValue, 1m).RollingSum(fee, 2, 1));
        Assert.Throws<OverflowException>(() => One(decimal.MaxValue, 1m, -1m).RollingSum(fee, 3, 3));
        Assert.Throws<OverflowException>(() => One(decimal.MaxValue, decimal.MaxValue).RollingMean(fee, 2, 1));
        Assert.Equal<NaValue<decimal>>([decimal.MaxValue, 1m], One(decimal.MaxValue, 1m).RollingSum(fee, 1, 1).ToArray());
    }

    [Fact]
    public void EachNumberTypeUsesTheResultTypeOfTheGroupSummaries()
    {
        Assert.Equal<NaInt<long>>([200L, 400], One<byte>(200, 200).RollingSum(Col.Named<byte>("score"), 2, 1).ToArray());
        Assert.Equal([200.0, 200], One<byte>(200, 200).RollingMean(Col.Named<byte>("score"), 2, 1).ToArray());
        Assert.Equal([Gap, Gap, 1.5], One<NaInt<int>>(NaInt<int>.Na, 1, 2).RollingMean(Col.Named<NaInt<int>>("score"), 2, 2).ToArray());
        Assert.Equal([float.MaxValue, 2.0 * float.MaxValue],
            One(float.MaxValue, float.MaxValue).RollingSum(Col.Named<float>("score"), 2, 1).ToArray());
        Assert.Equal([60000.0, 60000], One((Half)60000, (Half)60000).RollingMean(Col.Named<Half>("score"), 2, 1).ToArray());
        Assert.Equal([60000.0, 120000], One((Half)60000, (Half)60000).RollingSum(Col.Named<Half>("score"), 2, 1).ToArray());
        var wrapped = One<NaFloat<double>>(1.5, NaFloat<double>.Na, 2.5);
        Assert.Equal([1.5, 1.5, 4], wrapped.RollingSum(Col.Named<NaFloat<double>>("score"), 3, 1).ToArray());
        Assert.Equal([1.5, 1.5, 2], wrapped.RollingMean(Col.Named<NaFloat<double>>("score"), 3, 1).ToArray());
        Assert.Equal<NaValue<decimal>>([0.1m, 0.3m], One(0.1m, 0.2m).RollingSum(Col.Named<decimal>("score"), 2, 1).ToArray());
        Assert.Equal<NaValue<decimal>>([0.1m, 0.15m], One(0.1m, 0.2m).RollingMean(Col.Named<decimal>("score"), 2, 1).ToArray());
        Assert.Equal<NaValue<decimal>>([12.5m, 12.5m, default],
            One<NaValue<decimal>>(12.5m, default, default).RollingMean(Col.Named<NaValue<decimal>>("score"), 2, 1).ToArray());
    }

    [Fact]
    public void SumsAndMeansRejectCategoriesTextAndInvalidArguments()
    {
        var codes = Series.Create([1.0, 2], "score", CategorySet.CreateOrdered(1.0, 2));
        var categorical = DataFrame.Create(Series.Create(["A", "A"], "site"), codes).GroupByColumns(s_site);
        Assert.Throws<InvalidOperationException>(() => categorical.RollingSum(s_score, 2, 1));
        Assert.Throws<InvalidOperationException>(() => categorical.RollingMean(s_score, 2, 1));
        Assert.Throws<ArgumentException>("column", () => One('a').RollingSum(Col.Named<char>("score"), 2, 1));
        Assert.Throws<ArgumentException>("column", () => One(1).RollingSum(s_score, 2, 1));
        Assert.Throws<ArgumentException>("column", () => One(1).RollingMean(s_score, 2, 1));
        Assert.Throws<ArgumentNullException>("column", () => One(1.0).RollingSum((ColumnRef<double>)null!, 2, 1));
        Assert.Throws<ArgumentNullException>("column", () => One(1.0).RollingMean((ColumnRef<double>)null!, 2, 1));

        var empty = One<double>();
        foreach (var (window, minimum, name) in new[] { (0, 1, "window"), (-1, 1, "window"), (3, 0, "minimumPresent"), (3, -1, "minimumPresent"), (3, 4, "minimumPresent") })
        {
            Assert.Throws<ArgumentOutOfRangeException>(name, () => empty.RollingSum(s_score, window, minimum));
            Assert.Throws<ArgumentOutOfRangeException>(name, () => empty.RollingMean(s_score, window, minimum));
        }

        Assert.Empty(empty.RollingSum(s_score, 3, 3));
        Assert.Empty(empty.RollingMean(s_score, int.MaxValue, int.MaxValue));
    }

    [Fact]
    public void ChangingOnlyTheDatesLeavesSumsAndMeansUnchanged()
    {
        var day = new DateOnly(2026, 1, 5);
        var close = Visits([day, day.AddDays(1), day.AddDays(2), day.AddDays(3)]);
        var irregular = Visits([day, day, day.AddDays(400), day.AddDays(401)]);
        Assert.Equal([1, 1, 3, 7], close.RollingSum(s_score, 2, 1).ToArray());
        Assert.Equal(close.RollingSum(s_score, 2, 1).ToArray(), irregular.RollingSum(s_score, 2, 1).ToArray());
        Assert.Equal(close.RollingMean(s_score, 2, 1).ToArray(), irregular.RollingMean(s_score, 2, 1).ToArray());

        static FrameGroups Visits(DateOnly[] dates) =>
            ReadOnlyDataFrame.Create(ReadOnlySeries.Create(["A", "A", "A", "A"], "site"), ReadOnlySeries.Create(dates, "date"),
                ReadOnlySeries.Create([1, Gap, 3, 4], "score"))
            .SortRows(Col.Named<DateOnly>("date").Ascending(MissingPlacement.Last))
            .GroupByColumns(s_site);
    }

    [Fact]
    public void SumsAndMeansDropLabelsAndDoNotFollowLaterEdits()
    {
        var scores = Series.Create([1, Gap, 4, 8], "score");
        scores.ValueLabels.Add(1, "low");
        var groups = DataFrame.Create(Series.Create(["A", "B", "A", "B"], "site"), scores).GroupByColumns(s_site);
        var sums = groups.RollingSum(s_score, 2, 1);
        var means = groups.RollingMean(s_score, 2, 1);
        Assert.Equal([1, Gap, 4, 8], scores.ToArray());
        Assert.Equal([0, 2], groups.Members(0).Indices);
        scores[0] = 100;
        Assert.Equal([1, Gap, 5, 8], sums.ToArray());
        Assert.Equal([1, Gap, 2.5, 8], means.ToArray());
        Assert.False(sums.HasValueLabels || means.HasValueLabels);
    }
}
