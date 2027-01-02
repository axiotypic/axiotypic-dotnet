// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.DataFrames;

public sealed class FrameGroupTotalTests
{
    private static readonly ColumnRef<string> s_site = Col.Named<string>("site");
    private static readonly ColumnRef<double> s_score = Col.Named<double>("score");

    private static FrameGroups Group<T>(string[] sites, T[] scores) where T : IEquatable<T> =>
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(scores, "score"))
            .GroupByColumns(s_site);

    private static FrameGroups One<T>(params T[] scores) where T : IEquatable<T> =>
        Group([.. Enumerable.Repeat("A", scores.Length)], scores);

    [Fact]
    public void AGapStopsTheTotalOrIsLeftOutOfIt()
    {
        const double Gap = double.NaN;
        var groups = Group(["A", "B", "A", "C", "B", "A", "A", "B", "C"], [2, Gap, Gap, Gap, 10, Gap, 5, Gap, Gap]);
        var propagated = groups.RunningTotal(s_score);
        Assert.Equal([2, Gap, Gap, Gap, Gap, Gap, Gap, Gap, Gap], propagated.ToArray());
        Assert.Equal("score_running_total", propagated.Name);
        Assert.Equal([2, Gap, Gap, Gap, 10, Gap, 7, Gap, Gap], groups.RunningTotal(s_score, MissingValueHandling.Omit).ToArray());
    }

    [Fact]
    public void ZeroCountsAsARecordedValue()
    {
        var groups = Group(["A", "B", "A", "B"], [0, double.NaN, 3, 0]);
        Assert.Equal([0, double.NaN, 3, double.NaN], groups.RunningTotal(s_score).ToArray());
        Assert.Equal([0, double.NaN, 3, 0], groups.RunningTotal(s_score, MissingValueHandling.Omit).ToArray());
    }

    [Fact]
    public void RowsWithAMissingKeyShareOneTotal() =>
        Assert.Equal([1.0, 4, 1, 7], Group([null!, null!, "A", null!], [1.0, 3, 1, 3]).RunningTotal(s_score).ToArray());

    [Fact]
    public void MissingKeysShareATotalOnlyWhenEveryGroupingColumnMatches()
    {
        var participant = Col.Named<string>("participant");
        ReadOnlyDataFrame visits =
        [
            ReadOnlySeries.Create<string>([null!, null!, null!], "participant"),
            ReadOnlySeries.Create(["A", "B", "A"], "site"),
            ReadOnlySeries.Create([2.0, 10, 5], "score"),
        ];
        Assert.Equal([2.0, 12, 17], visits.GroupByColumns(participant).RunningTotal(s_score).ToArray());
        Assert.Equal([2.0, 10, 7], visits.GroupByColumns(participant, s_site).RunningTotal(s_score).ToArray());
    }

    [Fact]
    public void EmptyAndSingleRowsNeedNoSpecialCase()
    {
        Assert.Empty(One<double>().RunningTotal(s_score));
        Assert.Empty(One<int>().RunningTotal(Col.Named<int>("score")));
        Assert.Equal([4.0], One(4.0).RunningTotal(s_score).ToArray());
        Assert.Equal([double.NaN], One(double.NaN).RunningTotal(s_score, MissingValueHandling.Omit).ToArray());
    }

    [Theory]
    [InlineData(MissingValueHandling.Propagate)]
    [InlineData(MissingValueHandling.Omit)]
    public void TotalsMatchALoopOverEachGroupsMembers(MissingValueHandling missing)
    {
        const int Rows = 500;
        var random = new Pcg64Dxsm(1656);
        var sites = new string[Rows];
        var visits = new int[Rows];
        var counts = new NaInt<int>[Rows];
        var fees = new NaValue<decimal>[Rows];
        var scores = new double[Rows];
        for (int i = 0; i < Rows; i++)
        {
            sites[i] = random.NextInt32(4) is var site and > 0 ? $"S{site}" : null!;
            visits[i] = random.NextInt32(5);
            // Few gaps, so that several groups have a run of values before the first one.
            bool gap = random.NextInt32(12) == 0;
            int cents = random.NextInt32(-9999, 10000);
            counts[i] = gap ? NaInt<int>.Na : cents;
            fees[i] = gap ? NaValue<decimal>.Na : cents / 100m;
            scores[i] = gap ? double.NaN : cents / 7.0;
        }

        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(sites, "site"), ReadOnlySeries.Create(visits, "visit"),
            ReadOnlySeries.Create(counts, "count"), ReadOnlySeries.Create(fees, "fee"), ReadOnlySeries.Create(scores, "score"));
        var groups = frame.GroupByColumns(s_site, Col.Named<int>("visit"));
        var countTotals = new NaInt<long>[Rows];
        var feeTotals = new NaValue<decimal>[Rows];
        var scoreTotals = new double[Rows];
        for (int group = 0; group < groups.Count; group++)
        {
            long count = 0;
            decimal fee = 0;
            double score = 0;
            bool missed = false;
            foreach (int row in groups.Members(group).Indices)
            {
                missed = double.IsNaN(scores[row]) || (missed && missing == MissingValueHandling.Propagate);
                if (missed)
                {
                    (countTotals[row], feeTotals[row], scoreTotals[row]) = (NaInt<long>.Na, NaValue<decimal>.Na, double.NaN);
                    continue;
                }

                countTotals[row] = count += (int)counts[row];
                feeTotals[row] = fee += fees[row].Value;
                scoreTotals[row] = score += scores[row];
            }
        }

        Assert.InRange(scoreTotals.Count(double.IsNaN), 1, Rows - 100);
        Assert.Equal(countTotals, groups.RunningTotal(Col.Named<NaInt<int>>("count"), missing).ToArray());
        Assert.Equal(feeTotals, groups.RunningTotal(Col.Named<NaValue<decimal>>("fee"), missing).ToArray());
        Assert.Equal(scoreTotals, groups.RunningTotal(s_score, missing).ToArray());

        // The last total of a group is its sum. With Omit, that total can come before the last row.
        var sums = groups.Summarize(s_score.Sum(missing)).Column<double>("score_sum");
        for (int group = 0; group < groups.Count; group++)
        {
            var totals = groups.Members(group).Indices.Select(row => scoreTotals[row]);
            Assert.Equal(missing == MissingValueHandling.Propagate ? totals.Last() : totals.LastOrDefault(total => !double.IsNaN(total), double.NaN),
                sums[group]);
        }
    }

    [Fact]
    public void EachNumberTypeUsesTheResultTypeOfTheGroupedSum()
    {
        Assert.Equal<NaInt<long>>([200L, 400L], One<byte>(200, 200).RunningTotal(Col.Named<byte>("score")).ToArray());
        Assert.Equal<NaInt<long>>([2147483647L, 4294967294L], One(int.MaxValue, int.MaxValue).RunningTotal(Col.Named<int>("score")).ToArray());
        Assert.Equal<NaInt<long>>([1L, NaInt<long>.Na, 4L],
            One<NaInt<short>>(1, NaInt<short>.Na, 3).RunningTotal(Col.Named<NaInt<short>>("score"), MissingValueHandling.Omit).ToArray());
        Assert.Equal<NaInt<long>>([5L, 12L],
            One(new DateTime64(5), new DateTime64(7)).RunningTotal(Col.Named<DateTime64>("score")).ToArray());
        Assert.Equal([float.MaxValue, 2.0 * float.MaxValue], One(float.MaxValue, float.MaxValue).RunningTotal(Col.Named<float>("score")).ToArray());
        Assert.Equal([60000.0, 120000], One((Half)60000, (Half)60000).RunningTotal(Col.Named<Half>("score")).ToArray());
        Assert.Equal([1.5, double.NaN, 4],
            One<NaFloat<double>>(1.5, NaFloat<double>.Na, 2.5).RunningTotal(Col.Named<NaFloat<double>>("score"), MissingValueHandling.Omit).ToArray());
        Assert.Equal<NaValue<decimal>>([0.1m, 0.3m], One(0.1m, 0.2m).RunningTotal(Col.Named<decimal>("score")).ToArray());
    }

    [Theory]
    [InlineData(MissingValueHandling.Propagate, double.NaN)]
    [InlineData(MissingValueHandling.Omit, 4.0)]
    public void EveryFloatingPointTypeFollowsTheMissingValueRule(MissingValueHandling missing, double last)
    {
        double[] expected = [1.5, double.NaN, last];
        Assert.Equal(expected, One(1.5, double.NaN, 2.5).RunningTotal(s_score, missing).ToArray());
        Assert.Equal(expected, One(1.5f, float.NaN, 2.5f).RunningTotal(Col.Named<float>("score"), missing).ToArray());
        Assert.Equal(expected, One((Half)1.5, Half.NaN, (Half)2.5).RunningTotal(Col.Named<Half>("score"), missing).ToArray());
        Assert.Equal(expected, One<NaFloat<float>>(1.5f, NaFloat<float>.Na, 2.5f).RunningTotal(Col.Named<NaFloat<float>>("score"), missing).ToArray());
    }

    [Fact]
    public void OnlyNumericCalculationsRejectACategoricalColumn()
    {
        var codes = Series.Create([1.0, 2, 2], "score", CategorySet.CreateOrdered(1.0, 2));
        var groups = DataFrame.Create(Series.Create(["A", "A", "B"], "site"), codes).GroupByColumns(s_site);
        Assert.Equal([2.0, 1], groups.Summarize(s_score.Summarize("rows", values => (double)values.Length)).Column<double>("rows").ToArray());
        foreach (var calculate in new Action[] { () => groups.RunningTotal(s_score), () => groups.Summarize(s_score.Sum()) })
        {
            var error = Assert.Throws<InvalidOperationException>(calculate);
            Assert.Equal("Column 'score' is categorical. This calculation requires numeric measurements.", error.Message);
        }
    }

    [Fact]
    public void ATotalThatDoesNotFitThrowsAndTheReservedIntegerNeverBecomesMissing()
    {
        var wide = Col.Named<long>("score");
        Assert.Equal<NaInt<long>>([long.MaxValue - 1], One(long.MaxValue - 1).RunningTotal(wide).ToArray());
        Assert.Throws<OverflowException>(() => One(long.MaxValue - 1, 1).RunningTotal(wide));
        Assert.Throws<OverflowException>(() => One(long.MaxValue - 1, 2).RunningTotal(wide));
        Assert.Throws<OverflowException>(() => One(long.MinValue, -1).RunningTotal(wide));
        Assert.Throws<OverflowException>(() => One(long.MaxValue).RunningTotal(wide));
        Assert.Throws<OverflowException>(() => One(ulong.MaxValue).RunningTotal(Col.Named<ulong>("score")));
        Assert.Throws<OverflowException>(() => One(decimal.MaxValue, 1m).RunningTotal(Col.Named<decimal>("score")));
    }

    [Fact]
    public void AnOverflowBeforeAGapThrowsAndOneAfterItIsNeverReached()
    {
        var fee = Col.Named<NaValue<decimal>>("score");
        var early = One<NaValue<decimal>>(decimal.MaxValue, 1m, default);
        Assert.False(early.Summarize(fee.Sum()).Column<NaValue<decimal>>("score_sum")[0].HasValue);
        Assert.Throws<OverflowException>(() => early.RunningTotal(fee));

        var late = One<NaValue<decimal>>(1m, default, decimal.MaxValue, 1m);
        Assert.Equal<NaValue<decimal>>([1m, default, default, default], late.RunningTotal(fee).ToArray());
        Assert.Throws<OverflowException>(() => late.RunningTotal(fee, MissingValueHandling.Omit));
    }

    [Fact]
    public void FloatingPointTotalsCanBecomeInfiniteAndThenNaN()
    {
        Assert.Equal([double.MaxValue, double.PositiveInfinity, double.PositiveInfinity],
            One(double.MaxValue, double.MaxValue, -double.MaxValue).RunningTotal(s_score).ToArray());
        Assert.Equal([double.PositiveInfinity, double.NaN, double.NaN],
            One(double.PositiveInfinity, double.NegativeInfinity, 1).RunningTotal(s_score, MissingValueHandling.Omit).ToArray());
    }

    [Fact]
    public void CategoriesTextAndUnknownRulesAreRejected()
    {
        var codes = Series.Create([1.0, 2], "score", CategorySet.CreateOrdered(1.0, 2));
        var groups = DataFrame.Create(Series.Create(["A", "A"], "site"), codes).GroupByColumns(s_site);
        Assert.Throws<InvalidOperationException>(() => groups.RunningTotal(s_score));
        Assert.Throws<ArgumentException>("column", () => One('a').RunningTotal(Col.Named<char>("score")));
        Assert.Throws<ArgumentOutOfRangeException>("missing", () => One<double>().RunningTotal(s_score, (MissingValueHandling)20));
        Assert.Throws<ArgumentException>("column", () => One(1).RunningTotal(s_score));
        Assert.Throws<ArgumentException>("column", () => One(1.0).RunningTotal(Col.Named<double>("unknown")));
        Assert.Throws<ArgumentNullException>("column", () => One(1.0).RunningTotal((ColumnRef<double>)null!));
    }

    [Fact]
    public void TheTotalsDropLabelsAndDoNotFollowLaterEdits()
    {
        var scores = Series.Create([1.0, 2, 4], "score");
        scores.ValueLabels.Add(1, "low");
        var frame = DataFrame.Create(Series.Create(["A", "B", "A"], "site"), scores);
        var totals = frame.GroupByColumns(s_site).RunningTotal(s_score);
        Assert.Equal([1.0, 2, 4], scores.ToArray());
        scores[0] = 100;
        Assert.Equal([1.0, 2, 5], totals.ToArray());
        Assert.False(totals.HasValueLabels);
        Assert.False(totals.IsCategorical);
    }

    [Fact]
    public void ReorderingOneGroupLeavesTheOtherAlone()
    {
        var first = Group(["A", "B", "A", "B"], [1.0, 10, 2, 20]).RunningTotal(s_score);
        var second = Group(["A", "B", "A", "B"], [2.0, 10, 1, 20]).RunningTotal(s_score);
        Assert.Equal([1.0, 10, 3, 30], first.ToArray());
        Assert.Equal([2.0, 10, 3, 30], second.ToArray());
    }
}
