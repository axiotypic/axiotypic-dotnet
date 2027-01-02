// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public sealed class FrameGroupColumnTests
{
    private static readonly ColumnRef<int> s_participant = Col.Named<int>("participant");
    private static readonly ColumnRef<double> s_score = Col.Named<double>("score");

    private static ReadOnlyDataFrame Visits(int[] participants, double[] scores) =>
        ReadOnlyDataFrame.Create(ReadOnlySeries.Create(participants, "participant"), ReadOnlySeries.Create(scores, "score"));

    [Fact]
    public void TheFirstVisitNeverUsesAnotherParticipantsScore()
    {
        var visits = Visits([1, 1, 2, 2], [10, 11, 50, 52]);
        Assert.Equal([double.NaN, 10, 11, 50], visits.Column(s_score).Lag(1).ToArray());

        var groups = visits.GroupByColumns(s_participant);
        var result = visits.WithColumn(groups.Lag(s_score, 1))
            .WithColumn(groups.Difference(s_score, 1))
            .WithColumn(groups.Rank(s_score))
            .WithColumn(groups.Mean(s_score));

        Assert.Equal([double.NaN, 10, double.NaN, 50], result.Column<double>("score_lag").ToArray());
        Assert.Equal([double.NaN, 1, double.NaN, 2], result.Column<double>("score_difference").ToArray());
        Assert.Equal([1.0, 2, 1, 2], result.Column<double>("score_rank").ToArray());
        Assert.Equal([10.5, 10.5, 51, 51], result.Column<double>("score_mean").ToArray());
        Assert.Equal([10.0, 11, 50, 52], result.Column(s_score).ToArray());
        Assert.Equal(2, visits.Count);
    }

    [Fact]
    public void InterleavedVisitsCountRowsSeparatelyForEachParticipant()
    {
        var groups = Visits([1, 2, 1, 2], [10, 50, 11, 52]).GroupByColumns(s_participant);
        Assert.Equal([double.NaN, double.NaN, 10, 50], groups.Lag(s_score, 1).ToArray());
        Assert.Equal([double.NaN, double.NaN, 1, 2], groups.Difference(s_score, 1).ToArray());
        Assert.Equal([10.5, 51, 10.5, 51], groups.Mean(s_score).ToArray());
        Assert.All(groups.Lag(s_score, int.MaxValue), value => Assert.True(double.IsNaN(value)));
        Assert.All(groups.Difference(s_score, int.MaxValue), value => Assert.True(double.IsNaN(value)));
    }

    [Fact]
    public void RankingSkipsMissingScoresButLagsStillCountThoseRows()
    {
        var groups = Visits([1, 2, 1, 1, 2, 1, 3], [5, 10, 5, double.NaN, 9, 7, double.NaN])
            .GroupByColumns(s_participant);

        Assert.Equal([1.5, 2, 1.5, double.NaN, 1, 3, double.NaN], groups.Rank(s_score).ToArray());
        Assert.Equal([double.NaN, double.NaN, 5, 5, 10, double.NaN, double.NaN], groups.Lag(s_score, 1).ToArray());
        Assert.Equal([double.NaN, double.NaN, 0, double.NaN, -1, double.NaN, double.NaN], groups.Difference(s_score, 1).ToArray());
        Assert.Equal([double.NaN, double.NaN, double.NaN, 5, double.NaN, 5, double.NaN], groups.Lag(s_score, 2).ToArray());
        Assert.Equal([double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 2, double.NaN],
            groups.Difference(s_score, 2).ToArray());
        Assert.Equal([double.NaN, 9.5, double.NaN, double.NaN, 9.5, double.NaN, double.NaN], groups.Mean(s_score).ToArray());
        Assert.Equal([17.0 / 3, 9.5, 17.0 / 3, 17.0 / 3, 9.5, 17.0 / 3, double.NaN],
            groups.Mean(s_score, MissingValueHandling.Omit).ToArray());
    }

    [Fact]
    public void MissingKeysAndCategoryAliasesKeepTheirOriginalRows()
    {
        var sites = CategorySet.Create(new HashSet<string>(["A", "B"], StringComparer.OrdinalIgnoreCase));
        var frame = DataFrame.Create(Series.Create(["A", "B", "a", "A", "B"], "site", sites),
            Series.Create([double.NaN, double.NaN, 1, double.NaN, double.NaN], "id"),
            Series.Create([7.0, 6, 3, 5, 8], "score"));
        var groups = frame.GroupByColumns(Col.Named<string>("site"), Col.Named<double>("id"));
        Assert.Equal([2.0, 1, 1, 1, 2], groups.Rank(s_score).ToArray());
        Assert.Equal([double.NaN, double.NaN, double.NaN, 7, 6], groups.Lag(s_score, 1).ToArray());
        Assert.Equal([double.NaN, double.NaN, double.NaN, -2, 2], groups.Difference(s_score, 1).ToArray());
        Assert.Equal([6.0, 7, 3, 6, 7], groups.Mean(s_score).ToArray());
    }

    [Fact]
    public void ASingleGroupMatchesTheSeriesBitForBit()
    {
        double[] values = [-0.0, 0.0, double.Epsilon, BitConverter.Int64BitsToDouble(0x7ff8000000000001),
            double.NegativeInfinity, double.MaxValue, -double.MaxValue, double.PositiveInfinity];
        var visits = Visits(new int[values.Length], values);
        var groups = visits.GroupByColumns(s_participant);
        var scores = visits.Column(s_score);
        for (int rows = 1; rows <= values.Length; rows++)
        {
            Assert.Equal(Bits(scores.Lag(rows)), Bits(groups.Lag(s_score, rows)));
            Assert.Equal(Bits(scores.Difference(rows)), Bits(groups.Difference(s_score, rows)));
        }

        Assert.Equal([3.5, 3.5, 5, double.NaN, 1, 6, 2, 7], groups.Rank(s_score).ToArray());

        static long[] Bits(IReadOnlySeries<double> series) => [.. series.Select(BitConverter.DoubleToInt64Bits)];
    }

    [Fact]
    public void IntegerAndDecimalChangesNeedAResultTypeWithAMissingValue()
    {
        var count = Col.Named<int>("count");
        var fee = Col.Named<decimal>("fee");
        var frame = DataFrame.Create(Series.Create([1, 1, 1], "participant"), Series.Create([7, 3, 9], "count"),
            Series.Create([1e20m + 1, 1e20m, 1e20m + 2], "fee"));
        var groups = frame.GroupByColumns(s_participant);
        Assert.Throws<OverflowException>(() => groups.Lag(count, 1));
        Assert.Throws<OverflowException>(() => groups.Difference(count, 1));
        Assert.Throws<OverflowException>(() => groups.Lag(fee, 1));
        Assert.Throws<OverflowException>(() => groups.Difference(fee, 1));
        Assert.Equal([NaInt<int>.Na, 7, 3], groups.Lag<int, NaInt<int>>(count, 1).ToArray());
        Assert.Equal([NaInt<int>.Na, -4, 6], groups.Difference<int, NaInt<int>>(count, 1).ToArray());
        // These fees coincide as doubles. Subtract and compare them as decimals first.
        Assert.Equal([double.NaN, -1, 2], groups.Difference<decimal, double>(fee, 1).ToArray());
        Assert.Equal([2.0, 1, 3], groups.Rank(fee).ToArray());
        Assert.Equal<NaValue<decimal>>([1e20m + 1, 1e20m + 1, 1e20m + 1], groups.Mean(fee).ToArray());
    }

    [Fact]
    public void MeansUseTheGroupedSummaryForMissingDecimalsAndFloatingPointValues()
    {
        var fee = Col.Named<NaValue<decimal>>("fee");
        var amount = Col.Named<NaFloat<double>>("amount");
        NaValue<decimal>[] fees = [1.0000000000000001m, default, default, default];
        NaFloat<double>[] amounts = [double.MaxValue, NaFloat<double>.Na, double.MaxValue, 4];
        var frame = DataFrame.Create(Series.Create([1, 2, 1, 2], "participant"),
            Series.Create(fees, "fee"), Series.Create(amounts, "amount"));
        var groups = frame.GroupByColumns(s_participant);
        Assert.All(groups.Mean(fee), value => Assert.False(value.HasValue));
        Assert.Equal<NaValue<decimal>>([fees[0], default, fees[0], default], groups.Mean(fee, MissingValueHandling.Omit).ToArray());
        Assert.Equal([double.MaxValue, double.NaN, double.MaxValue, double.NaN], groups.Mean(amount).ToArray());
        Assert.Equal([double.MaxValue, 4, double.MaxValue, 4], groups.Mean(amount, MissingValueHandling.Omit).ToArray());
    }

    [Fact]
    public void RanksUseDeclaredOrderWithoutUnusedCategoriesAndMeansRejectCodes()
    {
        var scores = Series.Create([10.0, 20, 10], "score", CategorySet.CreateOrdered(20.0, 30, 10));
        scores.ValueLabels.Add(10, "high");
        var groups = DataFrame.Create(Series.Create([1, 1, 1], "participant"), scores).GroupByColumns(s_participant);
        var rank = groups.Rank(s_score);
        Assert.Equal([2.5, 1, 2.5], rank.ToArray());
        Assert.False(rank.IsCategorical);
        Assert.False(rank.HasValueLabels);
        Assert.Throws<InvalidOperationException>(() => groups.Mean(s_score));
    }

    [Fact]
    public void OneVisitPerParticipantKeepsTheInputOrderAndAnAbsentScore()
    {
        var groups = Visits([3, 1, 2], [7, double.NaN, 5]).GroupByColumns(s_participant);
        Assert.Equal([7.0, double.NaN, 5], groups.Mean(s_score, MissingValueHandling.Omit).ToArray());
        Assert.Equal([1.0, double.NaN, 1], groups.Rank(s_score).ToArray());
    }

    [Fact]
    public void EmptyInputsStillValidateTypesReferencesAndArguments()
    {
        var groups = Visits([], []).GroupByColumns(s_participant);
        Assert.Empty(groups.Lag(s_participant, 1));
        Assert.Empty(groups.Difference(s_participant, 2));
        Assert.Empty(groups.Rank(s_score));
        Assert.Empty(groups.Mean(s_score));
        Assert.Throws<ArgumentOutOfRangeException>("rows", () => groups.Lag(s_score, 0));
        Assert.Throws<ArgumentOutOfRangeException>("rows", () => groups.Difference(s_score, -1));
        Assert.Throws<ArgumentOutOfRangeException>("missing", () => groups.Mean(s_score, (MissingValueHandling)20));
        Assert.Throws<ArgumentException>(() => groups.Lag<double, nint>(s_score, 1));
        Assert.Throws<ArgumentException>("column", () => groups.Rank(Col.Named<int>("score")));
        Assert.Throws<ArgumentException>("column", () => groups.Mean(Col.Named<double>("unknown")));
        Assert.Throws<ArgumentException>("column", () => groups.Difference(Col.Named<double>("unknown"), 1));
    }
}
