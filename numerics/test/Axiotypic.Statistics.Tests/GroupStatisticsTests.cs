// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class GroupStatisticsTests
{
    [Fact]
    public void InterleavedGroupsMatchStatisticsOnTheOriginalSequence()
    {
        var x = Col.Named<double>("x");
        var frame = DataFrame.Create(Series.Create([1, 2, 1, 1, 2, 1, 2, 1], "id"),
            Series.Create([1e20, 4, 1, double.NaN, -5, -1e20, 0, 2], "x"));
        var groups = frame.GroupByColumns(Col.Named<int>("id"));
        double[][] values = [[1e20, 1, -1e20, 2], [4, -5, 0]];
        var result = groups.Summarize(x.Sum(MissingValueHandling.Omit), x.Variance(MissingValueHandling.Omit), x.StandardDeviation(MissingValueHandling.Omit),
            x.Median(MissingValueHandling.Omit), x.Variance().As("strict_variance"), x.StandardDeviation().As("strict_deviation"));

        Assert.True(double.IsNaN(result.Column<double>("strict_variance")[0]));
        Assert.True(double.IsNaN(result.Column<double>("strict_deviation")[0]));
        for (int i = 0; i < values.Length; i++)
        {
            Assert.Equal(Stats.SumChecked<double>(values[i]), result.Column<double>("x_sum")[i]);
            Assert.Equal(Stats.Variance<double>(values[i]), result.Column<double>("x_variance")[i]);
            Assert.Equal(Stats.StandardDeviation<double>(values[i]), result.Column<double>("x_standard_deviation")[i]);
            Assert.Equal(Stats.Median<double>(values[i]), result.Column<double>("x_median")[i]);
        }

        foreach (var method in Enum.GetValues<QuantileMethod>())
        {
            var quantiles = groups.Summarize(x.Quantile(0.3, method, MissingValueHandling.Omit));
            for (int i = 0; i < values.Length; i++)
            {
                Assert.Equal(Stats.Quantile<double>(values[i], 0.3, method), quantiles.Column<double>("x_quantile")[i]);
            }
        }
    }

    [Fact]
    public void DecimalsKeepSmallDifferencesAndOppositeSignedMidpoints()
    {
        var x = Col.Named<NaValue<decimal>>("x");
        const decimal Origin = 10_000_000_000_000_000m;
        NaValue<decimal>[] input = [Origin, -Origin, default, Origin + 1, Origin + 1];
        var frame = DataFrame.Create(Series.Create([1, 2, 1, 2, 1], "id"), Series.Create(input, "x"));
        var result = frame.GroupByColumns(Col.Named<int>("id")).Summarize(x.Variance(MissingValueHandling.Omit),
            x.StandardDeviation(MissingValueHandling.Omit), x.Median(MissingValueHandling.Omit), x.Quantile(0.5, missing: MissingValueHandling.Omit));
        decimal[] pair = [Origin, Origin + 1];
        Assert.Equal(0.5, result.Column<double>("x_variance")[0]);
        Assert.Equal(Stats.Variance<decimal, double>(pair), result.Column<double>("x_variance")[0]);
        Assert.Equal(Stats.StandardDeviation<decimal, double>(pair), result.Column<double>("x_standard_deviation")[0]);
        Assert.Equal(0.5, result.Column<double>("x_median")[1]);
        Assert.Equal(0.5, result.Column<double>("x_quantile")[1]);
    }

    [Fact]
    public void CategoryCodesAreRejectedEvenForEmptyGroups()
    {
        var code = Col.Named<int>("code");
        var fee = Col.Named<NaValue<decimal>>("fee");
        var frame = DataFrame.Create(Series.Create(Array.Empty<int>(), "code", CategorySet.CreateOrdered(2, 1)),
            Series.Create(Array.Empty<NaValue<decimal>>(), "fee", CategorySet.CreateOrdered<NaValue<decimal>>(1m, 2m)));
        var groups = frame.GroupByColumns(code);
        GroupSummary[] summaries =
        [
            code.Mean(), code.Sum(), code.Variance(), code.StandardDeviation(), code.Median(), code.Quantile(0.5),
            fee.Mean(), fee.Sum(), fee.Variance(), fee.StandardDeviation(), fee.Median(), fee.Quantile(0.5),
        ];
        foreach (var summary in summaries)
        {
            Assert.Throws<InvalidOperationException>(() => groups.Summarize(summary));
        }

        var result = groups.Summarize(code.Min(), code.Max(), fee.CountDistinct());
        Assert.Empty(result.Column<int>("code_min"));
        Assert.Empty(result.Column<int>("code_max"));
        Assert.Empty(result.Column<NaInt<int>>("fee_distinct"));
    }

    [Fact]
    public void InvalidRequestsFailBeforeEvaluation()
    {
        var x = Col.Named<double>("x");
        var character = Col.Named<char>("character");
        Assert.Throws<ArgumentException>("column", () => character.Sum());
        Assert.Throws<ArgumentException>("column", () => character.Variance());
        Assert.Throws<ArgumentException>("column", () => character.StandardDeviation());
        Assert.Throws<ArgumentException>("column", () => character.Median());
        Assert.Throws<ArgumentException>("column", () => character.Quantile(0.5));
        Assert.Throws<ArgumentOutOfRangeException>("probability", () => x.Quantile(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("probability", () => x.Quantile(1.1));
        Assert.Throws<ArgumentOutOfRangeException>("method", () => x.Quantile(0.5, (QuantileMethod)99));
        Assert.Throws<ArgumentOutOfRangeException>("missing", () => x.Quantile(0.5, missing: (MissingValueHandling)99));
        Assert.Throws<ArgumentOutOfRangeException>("missing", () => x.CountDistinct((MissingValueHandling)99));
        Assert.Throws<ArgumentOutOfRangeException>("missing", () => x.Min((MissingValueHandling)99));
        Assert.Throws<ArgumentOutOfRangeException>("missing", () => x.Summarize("n", values => values.Length, (MissingValueHandling)99));
    }
}
