// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.DataFrames;

public sealed class GroupSummaryTests
{
    [Fact]
    public void ScoresAndFeesUseTheSameVisitsButDifferentMissingValueRules()
    {
        var site = Col.Named<string>("site");
        var score = Col.Named<int>("score");
        var fee = Col.Named<NaValue<decimal>>("fee");
        NaValue<decimal>[] fees = [0m, 12.50m, default, 7.50m, 0m];
        var visits = DataFrame.Create(Series.Create([" A ", " B ", "B", "A", "A"], "site"),
            Series.Create([5, 8, 6, 7, 6], "score"), Series.Create(fees, "fee"));
        var groups = visits.WithColumn(site.Trim()).GroupByColumns(site);
        var result = groups.Summarize(score.Sum(), score.Min(), score.Max(), score.Variance(),
            score.StandardDeviation(), score.Median(), score.Quantile(0.25),
            fee.Sum(), fee.Sum(MissingValueHandling.Omit).As("known"), fee.CountDistinct(MissingValueHandling.Omit), fee.CountDistinct().As("all"));

        Assert.Equal(["A", "B"], result.Column(site).ToArray());
        Assert.Equal<NaInt<long>>([18L, 14L], result.Column<NaInt<long>>("score_sum").ToArray());
        Assert.Equal([5, 6], result.Column<int>("score_min").ToArray());
        Assert.Equal([7, 8], result.Column<int>("score_max").ToArray());
        Assert.Equal([1d, 2], result.Column<double>("score_variance").ToArray());
        Assert.Equal([1d, Math.Sqrt(2)], result.Column<double>("score_standard_deviation").ToArray());
        Assert.Equal([6d, 7], result.Column<double>("score_median").ToArray());
        Assert.Equal([5.5, 6.5], result.Column<double>("score_quantile").ToArray());
        Assert.Equal<NaValue<decimal>>([7.50m, default], result.Column<NaValue<decimal>>("fee_sum").ToArray());
        Assert.Equal<NaValue<decimal>>([7.50m, 12.50m], result.Column<NaValue<decimal>>("known").ToArray());
        Assert.Equal<NaInt<int>>([2, 1], result.Column<NaInt<int>>("fee_distinct").ToArray());
        Assert.Equal<NaInt<int>>([2, NaInt<int>.Na], result.Column<NaInt<int>>("all").ToArray());
    }

    [Fact]
    public void MissingResultsDoNotRemoveGroupsOrBecomeZero()
    {
        var x = Col.Named<double>("x");
        var frame = DataFrame.Create(Series.Create([1, 2, 1, 2, 3], "id"),
            Series.Create([double.NaN, 0, double.NaN, double.NaN, 4], "x"));
        var groups = frame.GroupByColumns(Col.Named<int>("id"));
        var result = groups.Summarize(x.Sum(MissingValueHandling.Omit), x.Min(MissingValueHandling.Omit), x.Max(MissingValueHandling.Omit),
            x.Median(MissingValueHandling.Omit), x.Quantile(1, missing: MissingValueHandling.Omit), x.CountDistinct(MissingValueHandling.Omit),
            x.Variance(MissingValueHandling.Omit), x.StandardDeviation(MissingValueHandling.Omit), x.CountPresent());

        Assert.Equal([1, 2, 3], result.Column<int>("id").ToArray());
        Assert.Equal([0, 1, 1], result.Column<int>("x_present").ToArray());
        Assert.Equal<NaInt<int>>([NaInt<int>.Na, 1, 1], result.Column<NaInt<int>>("x_distinct").ToArray());
        foreach (var name in new[] { "x_sum", "x_min", "x_max", "x_median", "x_quantile" })
        {
            Assert.Equal([double.NaN, 0, 4], result.Column<double>(name).ToArray());
        }

        Assert.All(result.Column<double>("x_variance"), value => Assert.True(double.IsNaN(value)));
        Assert.All(result.Column<double>("x_standard_deviation"), value => Assert.True(double.IsNaN(value)));
        var strict = groups.Summarize(x.Min(), x.Max(), x.Sum(), x.Median(), x.Quantile(0));
        foreach (var name in new[] { "x_sum", "x_min", "x_max", "x_median", "x_quantile" })
        {
            Assert.Equal([double.NaN, double.NaN, 4], strict.Column<double>(name).ToArray());
        }
    }

    [Fact]
    public void ExtremaKeepTheDeclaredOrderUnusedLevelsAndLabels()
    {
        var stage = Col.Named<string>("stage");
        var source = Series.Create(["high", "medium", "low"], "stage",
            CategorySet.CreateOrdered("low", "medium", "high", "unused"));
        source.ValueLabels.Add("low", "First");
        var frame = DataFrame.Create(Series.Create([1, 1, 1], "id"), source);
        var result = frame.GroupByColumns(Col.Named<int>("id")).Summarize(stage.Min(), stage.Max());
        source.ValueLabels.Clear();
        Assert.Equal("low", result.Column<string>("stage_min")[0]);
        Assert.Equal("high", result.Column<string>("stage_max")[0]);
        foreach (var position in new[] { 1, 2 })
        {
            var column = Assert.IsType<ReadOnlySeries<string>>(result[position]);
            Assert.True(column.Categories.IsOrdered);
            Assert.Equal(["low", "medium", "high", "unused"], column.Categories.ToArray());
            Assert.Equal("First", column.ValueLabels["low"]);
        }
    }

    [Fact]
    public void DistinctCountsUseProfileEqualityAndExtremaNeedAnOrder()
    {
        var key = Col.Named<string>("key");
        var number = Col.Named<double>("number");
        var levels = CategorySet.Create(new SortedSet<string>(["A", "B", "C"], StringComparer.OrdinalIgnoreCase));
        var frame = DataFrame.Create(Series.Create([1, 2, 1, 2, 1, 2], "id"),
            Series.Create(["A", "a", "a", "A", "B", "a"], "key", levels),
            Series.Create([0d, 3, -0d, 3, double.NaN, -1], "number"));
        var groups = frame.GroupByColumns(Col.Named<int>("id"));
        var result = groups.Summarize(key.CountDistinct(), number.CountDistinct(MissingValueHandling.Omit));
        Assert.Equal<NaInt<int>>([2, 1], result.Column<NaInt<int>>("key_distinct").ToArray());
        Assert.Equal<NaInt<int>>([1, 2], result.Column<NaInt<int>>("number_distinct").ToArray());
        Assert.Throws<InvalidOperationException>(() => groups.Summarize(key.Min()));
        Assert.Throws<InvalidOperationException>(() => groups.Summarize(key.Max()));
    }

    [Fact]
    public void DatesAndOrdinalTextRetainTheirTypes()
    {
        var date = Col.Named<DateTime>("date");
        var text = Col.Named<string>("text");
        var start = DateTime.UnixEpoch;
        var end = start.AddDays(1);
        var frame = DataFrame.Create(Series.Create([1, 1, 1], "id"),
            Series.Create([end, start, end], "date"), Series.Create(["a", null!, "Z"], "text"));
        var result = frame.GroupByColumns(Col.Named<int>("id")).Summarize(
            date.Min(), date.Max(), text.Min(MissingValueHandling.Omit), text.Max(MissingValueHandling.Omit), text.Max().As("strict"));
        Assert.Equal(start, result.Column<DateTime>("date_min")[0]);
        Assert.Equal(end, result.Column<DateTime>("date_max")[0]);
        Assert.Equal("Z", result.Column<string>("text_min")[0]);
        Assert.Equal("a", result.Column<string>("text_max")[0]);
        Assert.Null(result.Column<string>("strict")[0]);
    }

    [Fact]
    public void IntegerTotalsWidenBeforeAddingAndCheckTheReservedValue()
    {
        var frame = DataFrame.Create(Series.Create([1, 1], "id"),
            Series.Create([int.MaxValue, 1], "n"), Series.Create([long.MinValue, -1L], "underflow"),
            Series.Create([long.MaxValue - 1, 1L], "reserved"), Series.Create([ulong.MaxValue, 0UL], "wide"),
            Series.Create([decimal.MaxValue, 1m], "fee"));
        var groups = frame.GroupByColumns(Col.Named<int>("id"));
        var result = groups.Summarize(Col.Named<int>("n").Sum());
        Assert.Equal<NaInt<long>>(2147483648L, result.Column<NaInt<long>>("n_sum")[0]);
        Assert.Throws<OverflowException>(() => groups.Summarize(Col.Named<long>("underflow").Sum()));
        Assert.Throws<OverflowException>(() => groups.Summarize(Col.Named<long>("reserved").Sum()));
        Assert.Throws<OverflowException>(() => groups.Summarize(Col.Named<ulong>("wide").Sum()));
        Assert.Throws<OverflowException>(() => groups.Summarize(Col.Named<decimal>("fee").Sum()));
    }

    [Fact]
    public void MissingValuesTakePrecedenceOverOverflow()
    {
        NaValue<decimal>[] fees = [decimal.MaxValue, 1m, default];
        NaInt<int>[] counts = [int.MaxValue - 1, 3, NaInt<int>.Na];
        var frame = DataFrame.Create(Series.Create([1, 1, 1], "id"), Series.Create(fees, "fee"), Series.Create(counts, "n"));
        var fee = Col.Named<NaValue<decimal>>("fee");
        var n = Col.Named<NaInt<int>>("n");
        var groups = frame.GroupByColumns(Col.Named<int>("id"));
        var result = groups.Summarize(fee.Sum(), n.Sum(), n.Sum(MissingValueHandling.Omit).As("known"));
        Assert.False(result.Column<NaValue<decimal>>("fee_sum")[0].HasValue);
        Assert.True(result.Column<NaInt<long>>("n_sum")[0].IsNa);
        Assert.Equal<NaInt<long>>(2147483649L, result.Column<NaInt<long>>("known")[0]);
        Assert.Throws<OverflowException>(() => groups.Summarize(fee.Sum(MissingValueHandling.Omit)));
    }

    [Fact]
    public void ACustomSummarySeesOnlyNonemptyGroupsInInputOrder()
    {
        var x = Col.Named<double>("x");
        var frame = DataFrame.Create(Series.Create([1, 2, 1, 3, 1, 2], "id"),
            Series.Create([3d, 8, double.NaN, double.NaN, 2, 1], "x"));
        var groups = frame.GroupByColumns(Col.Named<int>("id"));
        var calls = new List<double[]>();
        var sum = x.Summarize("total", values =>
        {
            calls.Add(values.ToArray());
            return Stats.SumChecked<double>(values);
        }, MissingValueHandling.Omit);
        var result = groups.Summarize(sum.As("custom"), x.Sum(MissingValueHandling.Omit), x.Summarize("first", values => values[0]));
        Assert.Equal([[3d, 2], [8d, 1]], calls.ToArray());
        Assert.Equal([double.NaN, 8, double.NaN], result.Column<double>("first").ToArray());
        Assert.Equal(result.Column<double>("x_sum").ToArray(), result.Column<double>("custom").ToArray());
        Assert.Throws<InvalidOperationException>(() => groups.Summarize(x.Summarize("length", values => values.Length)));
        var error = new FormatException();
        Assert.Same(error, Assert.Throws<FormatException>(() =>
            groups.Summarize(x.Summarize<double>("fail", _ => throw error, MissingValueHandling.Omit))));
        Assert.Throws<ArgumentException>("name", () => x.Summarize(" ", values => values.Length));
        Assert.Throws<ArgumentNullException>("calculate", () => x.Summarize<double>("x", null!));
        Assert.Throws<ArgumentException>(() => x.Summarize("unsupported", _ => Guid.Empty));
    }
}
