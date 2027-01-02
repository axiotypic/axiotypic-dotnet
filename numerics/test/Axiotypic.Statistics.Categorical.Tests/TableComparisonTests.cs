// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableComparisonTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EqualTotalsNeedNotMeanZeroGainWithUnequalExposureOrExcludedCells()
    {
        var a = TableAxis.Create<int>("A", [0, 1]);
        var b = TableAxis.Create<int>("B", [0, 1]);
        var pair = CountTable.Create([b], [20, 20]);
        var masked = CountTable.Create([a, b], [0, 10, 20, 10], CellMask.Create([false, true, true, true]));
        CheckGain(pair, Offset.LogExposure([1, 2]));
        CheckGain(masked, null);

        void CheckGain(CountTable table, Offset? offset)
        {
            var term = Generator.Of(b);
            var full = LogLinearSpec.Create(table, GeneratorSet.Maximal(term), SamplingPlan.FixedTotal, offset);
            var test = Selection.Partial(full, term, cancellationToken: Token);
            // The reduced model splits 40 in the ratio 1:2. The two observed totals are both 20.
            Assert.Equal(40 * Math.Log(9.0 / 8), test.Statistic, 1e-10);
        }
    }

    [Fact]
    public void C04IndependenceInATwoByTwoTable()
    {
        var a = TableAxis.Create<string>("group", ["first", "second"]);
        var b = TableAxis.Create<string>("answer", ["yes", "no"]);
        var table = CountTable.Create([a, b], [309, 191, 319, 281]);
        foreach (var plan in new[] { SamplingPlan.Poisson, SamplingPlan.FixedTotal, SamplingPlan.FixedBy(a) })
        {
            var reduced = Fit(table, plan, [Generator.Of(a), Generator.Of(b)]);
            var full = Fit(table, plan, [Generator.Of(a, b)]);
            Check(reduced, full, 1, 2360.0 / 11, (8.322319550742435, 0.003916088138925861),
                (3689455.0 / 444624, 0.00396904804722582), (3689455.0 / 444624, 0.00396904804722582));
        }
    }

    [Theory]
    [InlineData(SamplingKind.Poisson)]
    [InlineData(SamplingKind.Multinomial)]
    [InlineData(SamplingKind.ProductMultinomial)]
    public void C10TheThreeStatisticsDifferAndDoNotDependOnThePlanOrTheCoding(SamplingKind kind)
    {
        var (table, a, b, c) = Injuries();
        var plan = kind switch
        {
            SamplingKind.Poisson => SamplingPlan.Poisson,
            SamplingKind.Multinomial => SamplingPlan.FixedTotal,
            _ => SamplingPlan.FixedBy(a, b)
        };
        foreach (var first in new[] { CodingOptions.Treatment, CodingOptions.Sum })
        {
            foreach (var second in new[] { CodingOptions.Treatment, CodingOptions.Sum })
            {
                var reduced = Fit(table, plan, [Generator.Of(a, b), Generator.Of(a, c)], first);
                var full = Fit(table, plan, [Generator.Of(b, c), Generator.Of(a, c), Generator.Of(a, b)], second);
                Check(reduced, full, 1, 1045.0 / 59, (15.466299535823955, 8.398947602590737e-05),
                    (453818.0 / 29925, 9.850320090293233e-05), (2057913904238 / 135713288025.0, 9.858106770305627e-05));

                // The residual Pearson statistics do not add up in this way.
                Near(14.942412876654362, reduced.Pearson - full.Pearson);
            }
        }
    }

    [Fact]
    public void C08ATestOfAJointTermIsTheTestInItsMargin()
    {
        TableAxis[] axes = [TableAxis.Create<int>("x0", [0, 1]), TableAxis.Create<int>("x1", [0, 1, 2]), TableAxis.Create<int>("x2", [0, 1])];
        var table = CountTable.Create(axes, [12, 7, 9, 15, 20, 6, 8, 11, 14, 5, 10, 13]);
        var (first, pair) = (Generator.Of(axes[0]), Generator.Of(axes[1], axes[2]));
        (double, double) ratio = (0.8311100833306689, 0.6599738660330047), others = (137801690.0 / 166577313, 0.6612476666970367);
        Check(Fit(table, SamplingPlan.FixedTotal, [first, Generator.Of(axes[1]), Generator.Of(axes[2])]),
            Fit(table, SamplingPlan.FixedTotal, [first, pair]), 2, 66063.0 / 8450, ratio, others, others);
        var margin = table.Project(axes[1], axes[2]);
        Check(Fit(margin, SamplingPlan.FixedTotal, [Generator.Of(axes[1]), Generator.Of(axes[2])]),
            Fit(margin, SamplingPlan.FixedTotal, [pair]), 2, 1083.0 / 65, ratio, others, others);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C11ChangingTheFirstLevelDoesNotChangeTheTestsOfInteractionOrder(bool reverse)
    {
        var source = TableFitReferenceTests.Tension();
        var axes = source.Axes.ToArray();
        var counts = source.Counts.ToArray();
        if (reverse)
        {
            axes[0] = TableAxis.Create<int>(axes[0].Name, [1, 0]);
            counts = [.. Enumerable.Range(0, 16).Select(i => counts[i ^ 8])];
        }

        var table = CountTable.Create(axes, counts);
        var (a, b, c, d) = (axes[0], axes[1], axes[2], axes[3]);
        var main = Fit(table, SamplingPlan.FixedTotal, [.. axes.Select(axis => Generator.Of(axis))]);
        var pairs = Fit(table, SamplingPlan.FixedTotal,
            [Generator.Of(a, b), Generator.Of(a, c), Generator.Of(a, d), Generator.Of(b, c), Generator.Of(b, d), Generator.Of(c, d)],
            CodingOptions.Sum);
        var triples = Fit(table, SamplingPlan.FixedTotal,
            [Generator.Of(a, b, c), Generator.Of(a, b, d), Generator.Of(a, c, d), Generator.Of(b, c, d)]);

        // Differences of the independent deviances in TableFitReferenceTests. Four binary factors have six pairs and four triples.
        var second = TableComparison.Nested(main, pairs, NestedStatistic.LikelihoodRatio);
        var third = TableComparison.Nested(pairs, triples, NestedStatistic.LikelihoodRatio);
        Assert.Equal(6, second.DegreesOfFreedom);
        Assert.Equal(4, third.DegreesOfFreedom);
        Near(39.37595909310634 - 10.935312790352018, second.Statistic);
        Near(10.935312790352018 - 9.034742600436356, third.Statistic);
    }

    [Fact]
    public void C14AndC37TheTestsAgreeWithGroupedLogisticRegression()
    {
        var table = TableFitReferenceTests.Tension();
        var predictors = table.Axes.Take(3).ToArray();
        var outcome = table.Axes[3];
        var plan = SamplingPlan.FixedBy(predictors);
        var builder = new DesignMatrixBuilder().Intercept();
        for (var axis = 0; axis < 3; axis++)
            builder.Continuous<int>(predictors[axis].Name, Enumerable.Range(0, 8).Select(i => (i >> (2 - axis)) & 1).ToArray());
        builder.Interaction(predictors[0].Name, predictors[1].Name);
        var spec = new RegressionSpec(builder.Build(),
            Response.Binomial(TableFitReferenceTests.High, TableFitReferenceTests.Totals), Link.Logit);
        var smaller = spec.Without(spec.Design.Schema.Terms[^1]);
        var logistic = GeneralizedLinearModel.FitBinomial(smaller, Token).GetFitOrThrow();
        var ratio = LikelihoodRatioTest.Compare(logistic, GeneralizedLinearModel.FitBinomial(spec, Token).GetFitOrThrow());
        var score = ScoreTest.Compare(logistic, spec);

        var reduced = Fit(table, plan, [.. predictors.Select(axis => Generator.Of(axis, outcome))]);
        var full = Fit(table, plan, [Generator.Of(predictors[0], predictors[1], outcome), Generator.Of(predictors[2], outcome)]);
        var tests = Enum.GetValues<NestedStatistic>().Select(kind => TableComparison.Nested(reduced, full, kind)).ToArray();
        Near(ratio.Statistic, tests[0].Statistic);
        Near(ratio.PValue, tests[0].PValue);
        Near(score.Statistic, tests[2].Statistic);
        Near(score.PValue, tests[2].PValue);
        Assert.All(tests, test => Assert.Equal(1, test.DegreesOfFreedom));
    }

    [Fact]
    public void C35AnAliasedColumnDoesNotCountAsAParameter()
    {
        var source = TableBasisTests.StructuralTable();
        var axes = source.Table.Axes;
        var table = CountTable.Create(axes.ToArray(), [4, 7, 2, 0, 9, 3, 5, 0, 6, 8, 3, 5, 2, 7, 4, 6], source.Table.Support);
        var pairs = Fit(table, SamplingPlan.FixedTotal,
            [Generator.Of(axes[0], axes[1]), Generator.Of(axes[0], axes[2]), Generator.Of(axes[1], axes[2])]);
        var main = Fit(table, SamplingPlan.FixedTotal, [.. axes.Select(axis => Generator.Of(axis))]);
        var saturated = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(axes.ToArray())]);
        Assert.NotEmpty(pairs.Basis.ColumnRank.AliasedColumns);
        Assert.Equal(6, TableComparison.Nested(main, pairs, NestedStatistic.LikelihoodRatio).DegreesOfFreedom);
        Near(main.Deviance - pairs.Deviance, TableComparison.Nested(main, pairs, NestedStatistic.LikelihoodRatio).Statistic);

        // Against the saturated model, each statistic is a goodness-of-fit statistic of the smaller model.
        foreach (var fit in new[] { main, pairs })
        {
            Assert.Equal(fit.DegreesOfFreedom, TableComparison.Nested(fit, saturated, NestedStatistic.Score).DegreesOfFreedom);
            Near(fit.Deviance, TableComparison.Nested(fit, saturated, NestedStatistic.LikelihoodRatio).Statistic);
            Near(fit.Pearson, TableComparison.Nested(fit, saturated, NestedStatistic.Pearson).Statistic);
            Near(fit.Pearson, TableComparison.Nested(fit, saturated, NestedStatistic.Score).Statistic);
        }
    }

    [Fact]
    public void AnExposureEntersTheSmallerModel()
    {
        // The null hypothesis is one rate for exposures of 2 and 5. It expects 76/7 and 190/7 of the 38 events.
        var a = TableAxis.Create<int>("a", [0, 1]);
        var table = CountTable.Create([a], [8, 30]);
        var offset = Offset.LogExposure([2, 5]);
        var reduced = Fit(table, SamplingPlan.Poisson, [], offset: offset);
        var full = Fit(table, SamplingPlan.Poisson, [Generator.Of(a)], offset: Offset.LogExposure([2, 5]));
        var ratio = TableComparison.Nested(reduced, full, NestedStatistic.LikelihoodRatio);
        Near(2 * ((8 * Math.Log(56.0 / 76)) + (30 * Math.Log(210.0 / 190))), ratio.Statistic);
        Near(76.0 / 7, ratio.SmallestExpectedCount);
        Near(400.0 / 49 * ((7.0 / 76) + (7.0 / 190)), TableComparison.Nested(reduced, full, NestedStatistic.Pearson).Statistic);
    }

    [Fact]
    public void AVerySmallDifferenceInALargeTableKeepsItsPrecision()
    {
        // The values come from 60-digit arithmetic. Each count is about 5e8, and the statistic is 17 orders smaller.
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, b], [500_000_003, 500_000_000, 500_000_000, 500_000_000]);
        var reduced = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a), Generator.Of(b)]);
        var full = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, b)]);
        foreach (var kind in Enum.GetValues<NestedStatistic>())
            Assert.Equal(4.4999999797500005e-09, TableComparison.Nested(reduced, full, kind).Statistic, 1e-14);
    }

    [Fact]
    public void ALargerModelThatFitsWorseIsAnError()
    {
        // No fit gave this result, so call the internal method with the models exchanged.
        var (table, a, b, c) = Injuries();
        var reduced = Fit(table, SamplingPlan.Poisson, [Generator.Of(a), Generator.Of(b)]);
        var full = Fit(table, SamplingPlan.Poisson, [Generator.Of(a), Generator.Of(b), Generator.Of(c)]);
        Assert.Throws<InvalidOperationException>(() => TableComparison.LikelihoodRatio(full, reduced));
    }

    [Fact]
    public void FitsOfDifferentExperimentsAreRefused()
    {
        var (table, a, b, c) = Injuries();
        var terms = new[] { Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c) };
        var reduced = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a), Generator.Of(b), Generator.Of(c)]);
        var counts = table.Counts.ToArray();
        (counts[0], counts[1]) = (counts[1], counts[0]);
        var renamed = TableAxis.Create<int>("rollover", [0, 1]);
        var zero = new long[] { 46, 9, 34, 29, 32, 19, 28, 0 };
        var mask = CellMask.Create([true, true, true, true, true, true, true, false]);
        var masked = CountTable.Create([a, b, c], zero, mask);
        var offset = Offset.Fixed([0, 0, 0, 0, 0, 0, 0, 0.5]);

        Refuse("counts", Fit(CountTable.Create([a, b, c], counts), SamplingPlan.FixedTotal, terms));
        Refuse("sampling plan", Fit(table, SamplingPlan.Poisson, terms));
        Refuse("sampling plan", Fit(table, SamplingPlan.FixedBy(a), terms));
        Refuse("offsets", Fit(table, SamplingPlan.FixedTotal, terms, offset: offset));
        Refuse("axes", Fit(CountTable.Create([renamed, b, c], table.Counts.ToArray()), SamplingPlan.FixedTotal,
            [Generator.Of(renamed, b), Generator.Of(renamed, c), Generator.Of(b, c)]));

        // The same counts with one possible zero and with one impossible cell.
        reduced = Fit(CountTable.Create([a, b, c], zero), SamplingPlan.FixedTotal, [Generator.Of(a), Generator.Of(b), Generator.Of(c)]);
        Refuse("support", Fit(masked, SamplingPlan.FixedTotal, [Generator.Of(a, b), Generator.Of(c)]));

        // No offset and an offset of zero are the same experiment.
        var none = Fit(table, SamplingPlan.FixedTotal, terms, offset: Offset.Fixed(new double[8]));
        reduced = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a), Generator.Of(b), Generator.Of(c)]);
        Assert.Equal(3, TableComparison.Nested(reduced, none, NestedStatistic.Pearson).DegreesOfFreedom);

        void Refuse(string part, TableFit full)
        {
            var exception = Assert.Throws<ArgumentException>(nameof(reduced),
                () => TableComparison.Nested(reduced, full, NestedStatistic.LikelihoodRatio));
            Assert.StartsWith($"The two fits do not have the same {part}.", exception.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ModelsThatAreNotNestedAreRefused()
    {
        var (table, a, b, c) = Injuries();
        var one = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, b), Generator.Of(c)]);
        var other = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, c), Generator.Of(b, c)]);
        var same = Fit(table, SamplingPlan.FixedTotal, [Generator.Of(a, b), Generator.Of(c)], CodingOptions.Sum);
        Refuse(one, other, "The second model does not contain the first.");
        Refuse(one, same, "The first fit does not have fewer parameters than the second.");
        Refuse(other, one, "The first fit does not have fewer parameters than the second.");
        Assert.Throws<ArgumentNullException>("reduced", () => TableComparison.Nested(null!, one, NestedStatistic.Score));
        Assert.Throws<ArgumentNullException>("full", () => TableComparison.Nested(one, null!, NestedStatistic.Score));
        Assert.Throws<ArgumentOutOfRangeException>("statistic", () => TableComparison.Nested(one, other, (NestedStatistic)3));

        static void Refuse(TableFit reduced, TableFit full, string message)
        {
            var exception = Assert.Throws<ArgumentException>(nameof(reduced),
                () => TableComparison.Nested(reduced, full, NestedStatistic.Pearson));
            Assert.StartsWith(message, exception.Message, StringComparison.Ordinal);
        }
    }

    private static void Check(TableFit reduced, TableFit full, int df, double smallest, params (double Statistic, double PValue)[] expected)
    {
        foreach (var kind in Enum.GetValues<NestedStatistic>())
        {
            var test = TableComparison.Nested(reduced, full, kind);
            Near(expected[(int)kind].Statistic, test.Statistic);
            Near(expected[(int)kind].PValue, test.PValue);
            Near(smallest, test.SmallestExpectedCount);
            Assert.Equal(df, test.DegreesOfFreedom);
        }
    }

    internal static (CountTable Table, TableAxis A, TableAxis B, TableAxis C) Injuries()
    {
        var a = TableAxis.Create<int>("rollover", [0, 1]);
        var b = TableAxis.Create<int>("ejection", [0, 1]);
        var c = TableAxis.Create<string>("severity", ["other", "severe"]);
        return (CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]), a, b, c);
    }

    internal static TableFit Fit(CountTable table, SamplingPlan plan, Generator[] terms, CodingOptions? coding = null,
        Offset? offset = null)
    {
        var options = new LogLinearOptions { Coding = coding ?? CodingOptions.Treatment };
        return Regular(LogLinear.Fit(LogLinearSpec.Create(table, GeneratorSet.Maximal(terms), plan, offset), options, Token));
    }
}
