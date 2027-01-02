// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.CategoricalWlsTests;
using static Axiotypic.Statistics.Categorical.Tests.GskTransformTests;

namespace Axiotypic.Statistics.Categorical.Tests;

/// <summary>Rounding does not change a conclusion. Two designs with one model give one fit, even if a column nearly repeats
/// another or a number is very large.</summary>
public sealed class PrecisionTests
{
    // Eight groups at the times t, in two parts.
    private static readonly double[] Times = [0, 1, 2, 3, 0, 1, 2, 4];
    private static readonly double[] Parts = [0, 0, 0, 0, 1, 1, 1, 1];
    private static readonly BinomialResponse Counts =
        Response.Binomial([9, 29, 19, 37, 12, 24, 31, 45], [55, 63, 51, 65, 58, 49, 60, 72]);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1e12, 1)]
    [InlineData(-1e12, 1)]
    [InlineData(1e12, 5)]
    [InlineData(1e12, -5)]
    public void ALineDoesNotDependOnTheOrigin(double origin, double constant)
    {
        // The second constant is a column of one repeated number instead of an intercept.
        var builder = new DesignMatrixBuilder(8);
        builder = constant == 1 ? builder.Intercept() : builder.Continuous<double>("c", [.. Times.Select(_ => constant)]);
        var fit = Fit(builder.Continuous<double>("t", Moved(origin)));
        Near([13.214416517492946, 0.039754576446020185], [fit.SumOfSquares, fit.PValue]);
        Assert.Equal((2, 6), (fit.Rank, fit.DegreesOfFreedom));
        Near([-0.9588887499803128, -0.55210529277948954, -0.14532183557866629, 0.26146162162215696, -0.9588887499803128,
            -0.55210529277948954, -0.14532183557866629, 0.66824507882298021], fit.FittedValues);
        Check(fit, [0, 1], 0.40678345720082325, 0.074938954741125183);
        Check(fit, [constant, origin + 1], -0.55210529277948954, 0.1180196697204843);
        if (origin == 0)
            Check(fit, [constant, 0], -0.9588887499803128, 0.1716291927539603);
        else if (origin > 0)
            Check(fit, [constant, 0], -406783457201.78214, 74938954741.266257);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e12)]
    public void IndicatorsOfEveryGroupAreAConstantToo(double origin)
    {
        var fit = Fit(new DesignMatrixBuilder(8).Continuous<double>("first", [.. Parts.Select(part => 1 - part)])
            .Continuous<double>("second", Parts).Continuous<double>("t", Moved(origin)));
        Near([12.83634115521805, 0.024961661915440336], [fit.SumOfSquares, fit.PValue]);
        Check(fit, [0, 0, 1], 0.40081147711141168, 0.075565724915076115);
        Check(fit, [-1, 1, 0], 0.1212498620893775, 0.19719325909146319);
        Check(fit, [1, 0, origin + 1], -0.60895576454988896, 0.14992377912666239);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1e12, false)]
    [InlineData(1e12, true)]
    public void AProductWithAGroupHasTheOriginOfItsPredictor(double origin, bool sum)
    {
        // The group is 0 or 1, or it is 1 or -1. The two designs describe the same two lines.
        double[] part = [.. Parts.Select(value => sum ? 1 - (2 * value) : value)];
        var times = Moved(origin);
        var fit = Fit(new DesignMatrixBuilder(8).Intercept().Continuous<double>("part", part).Continuous<double>("t", times)
            .Continuous<double>("product", [.. part.Zip(times, (group, time) => group * time)]));
        Near([12.48375077416046, 0.014094153924466467], [fit.SumOfSquares, fit.PValue]);
        Near([-1.1196579082096699, -0.65460803436928943, -0.189558160528909, 0.27549171331147143, -0.82438944630128721,
            -0.45491988018317389, -0.085450314065060559, 0.65348881817116609], fit.FittedValues);
        Check(fit, [0, 0, 1, 0], sum ? 0.41725971997924688 : 0.46504987384038043, sum ? 0.080482822521307884 : 0.13196122203370946);
        Check(fit, [0, 0, 0, 1], sum ? 0.047790153861133551 : -0.095580307722267103,
            sum ? 0.080482822521307884 : 0.16096564504261577);
        Check(fit, [0, 1, 0, origin + 1], sum ? -0.099844077093057772 : 0.19968815418611554,
            sum ? 0.11867475968613031 : 0.23734951937226061);
    }

    [Fact]
    public void WithoutAConstantTheOriginMatters()
    {
        // A line through zero is another model after a change of origin. One indicator of two groups is not a constant.
        double[] times = [4, 5, 6, 7, 4, 5, 6, 8];
        var alone = Fit(new DesignMatrixBuilder(8).Continuous<double>("t", times));
        Near([46.014789212498135, -0.012226609360070682, 0.016222855930326766],
            [alone.SumOfSquares, .. Values(alone, [1])]);
        var second = Fit(new DesignMatrixBuilder(8).Continuous<double>("part", Parts).Continuous<double>("t", times));
        Near([46.011443291099519, -0.013195257971424056, 0.023315361708905867],
            [second.SumOfSquares, .. Values(second, [0, 1])]);
    }

    [Fact]
    public void AnExactFitOfLargeCountsStaysExact()
    {
        var counts = Response.Binomial([200_000_000, 800_000_000, 200_000_000, 800_000_000],
            [1_000_000_000, 1_000_000_000, 1_000_000_000, 1_000_000_000]);
        foreach (var origin in new[] { 0, 1e6, 1e12 })
        {
            var design = Design(4, "x", [origin, origin + 1, origin, origin + 1]);
            var fit = EmpiricalLogits.Fit(new RegressionSpec(design, counts, Link.Logit)).GetFitOrThrow();
            Near([0, 1], [fit.SumOfSquares, fit.PValue]);
            var level = Math.Log(4);
            Near([-level, level, -level, level], fit.FittedValues);
            Check(fit, [0, 1], 2 * level, Math.Sqrt(6.25e-9));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e11)]
    [InlineData(1e12)]
    public void NestingDoesNotDependOnTheOrigin(double origin)
    {
        var counts = Response.Binomial([20, 80, 20, 80], [100, 100, 100, 100]);
        CategoricalWlsFit Of(DesignMatrixBuilder builder) =>
            EmpiricalLogits.Fit(new RegressionSpec(builder.Build(), counts, Link.Logit)).GetFitOrThrow();
        double[] x = [origin, origin + 1, origin, origin + 1];
        var reduced = Of(new DesignMatrixBuilder(4).Intercept().Continuous<double>("x", x));

        // Neither of these predictors gives x.
        var other = Of(new DesignMatrixBuilder(4).Intercept().Continuous<double>("a", [0, 0, 1, 1])
            .Continuous<double>("b", [0, 1, 1, 0]));
        Refuse("reduced", "The second model does not contain the first.", () => CategoricalWls.Compare(reduced, other));

        // The larger model can have another origin.
        var full = Of(new DesignMatrixBuilder(4).Intercept().Continuous<double>("a", [0, 0, 1, 1])
            .Continuous<double>("x", [5, 7, 5, 7]));
        CategoricalWlsTests.Check(CategoricalWls.Compare(reduced, full), 1, 0, 1);
        var level = Of(new DesignMatrixBuilder(4).Intercept());
        CategoricalWlsTests.Check(CategoricalWls.Compare(level, reduced), 1, 64 * Math.Log(4) * Math.Log(4), null);
    }

    [Theory]
    [InlineData(1e4)]
    [InlineData(1e8)]
    [InlineData(1e11)]
    public void NestingAllowsForNearlyDependentColumns(double origin)
    {
        // The product of two predictors nearly repeats the first one.
        double[] x = [0.3, 0.9, 0.1, 0.4, 0.7, 0.2, 0.8, 0.6];
        double[] product = [.. x.Zip(Times, (value, time) => value * (origin + time))];
        var reduced = Fit(new DesignMatrixBuilder(8).Intercept().Continuous<double>("x", x).Continuous<double>("product", product));
        var full = Fit(new DesignMatrixBuilder(8).Continuous<double>("part", Parts).Continuous<double>("product", product)
            .Continuous<double>("x", x).Intercept());
        Assert.InRange(CategoricalWls.Compare(reduced, full).Statistic, 0, reduced.SumOfSquares);
        var other = Fit(new DesignMatrixBuilder(8).Intercept().Continuous<double>("x", x).Continuous<double>("t", Times)
            .Continuous<double>("part", Parts));
        Refuse("reduced", "The second model does not contain the first.", () => CategoricalWls.Compare(reduced, other));
    }

    [Fact]
    public void ColumnsThatTheWeightsNearlyHideAreNotNested()
    {
        // The first function has 1e28 times the weight of the others, so it nearly decides the constant alone.
        double[] derivatives = [1, 0, 0, 0, 0, 1e14, 0, 0, 0, 0, 1e14, 0, 0, 0, 0, 1e14];
        var functions = GskTransform.Delta(Injuries(SamplingKind.ProductMultinomial), [1, 3, 5, 7], [1, 2, 3, 5],
            derivatives);
        CategoricalWlsFit Of(DesignMatrixBuilder builder) => CategoricalWls.Fit(functions, builder.Build()).GetFitOrThrow();
        var reduced = Of(new DesignMatrixBuilder(4).Intercept().Continuous<double>("x", [1, 0, 1, 0]));
        var full = Of(new DesignMatrixBuilder(4).Intercept().Continuous<double>("a", [1, 1, 0, 0])
            .Continuous<double>("b", [1, 0, 0, 1]));
        Refuse("reduced", "The second model does not contain the first.", () => CategoricalWls.Compare(reduced, full));
    }

    [Fact]
    public void AModelThatTheWeightsNearlyHideStaysNested()
    {
        // The first function has more than 1e45 times the weight of the others. The full model adds z and has the columns in another
        // order.
        double[] derivatives = [2e-23, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
        var functions = GskTransform.Delta(Injuries(SamplingKind.ProductMultinomial), [1, 3, 5, 7], [1, 2, 3, 5], derivatives);
        CategoricalWlsFit Of(DesignMatrixBuilder builder) => CategoricalWls.Fit(functions, builder.Build()).GetFitOrThrow();
        double[] x = [0.6, 0.7, 0.2, 0.1];
        double[] y = [0.7, 0.1, 0.9, 0.3];
        var reduced = Of(new DesignMatrixBuilder(4).Continuous<double>("x", x).Continuous<double>("y", y));
        var full = Of(new DesignMatrixBuilder(4).Continuous<double>("z", [0.3, 0.2, 0.6, 0.7]).Continuous<double>("y", y)
            .Continuous<double>("x", x));
        Near([1.7223650210799957, 0.0081109808986525672], [reduced.SumOfSquares, full.SumOfSquares]);
        CategoricalWlsTests.Check(CategoricalWls.Compare(reduced, full), 1, 1.7142540401813432, 0.19043435950383487);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e6)]
    [InlineData(1e10)]
    [InlineData(1e12)]
    public void ASmallChangeInAColumnIsAnotherModel(double origin)
    {
        // A multiple of the group g does not change the smaller model. The larger one has 0.999 instead of 1 in the last row.
        var counts = Response.Binomial([500_000_000, 500_000_000, 800_000_000, 200_000_000, 800_000_000, 200_000_000],
            [.. Enumerable.Repeat(1_000_000_000, 6)]);
        double[] g = [1, 1, 0, 0, 0, 0];
        var reduced = Fit(new DesignMatrixBuilder(6).Intercept().Continuous<double>("g", g)
            .Continuous<double>("x", [origin, origin, 1, -1, 1, -1]), counts);
        Near([0, 1], [reduced.SumOfSquares, reduced.PValue]);
        var full = Fit(new DesignMatrixBuilder(6).Intercept().Continuous<double>("g", g)
            .Continuous<double>("x", [0, 0, 1, -1, 1, -0.999]).Continuous<double>("first", [1, 0, 0, 0, 0, 0]), counts);
        LogLinearTests.Near(153.82184653549598, full.SumOfSquares);
        Refuse("reduced", "The second model does not contain the first.", () => CategoricalWls.Compare(reduced, full));
    }

    [Fact]
    public void ASmallChangeMattersWithoutAnEffect()
    {
        // The larger model contains the fitted values of the smaller one, which are all zero. It does not contain its predictor.
        var counts = Response.Binomial([50, 50, 50, 50], [100, 100, 100, 100]);
        CategoricalWlsFit Of(double last, params double[] other)
        {
            var builder = new DesignMatrixBuilder(4).Intercept().Continuous<double>("x", [0, 1, 0, last]);
            return Fit(other.Length == 0 ? builder : builder.Continuous<double>("z", other), counts);
        }

        double[] z = [0, 0, 1, 1];
        CategoricalWlsTests.Check(CategoricalWls.Compare(Of(1), Of(1, z)), 1, 0, 1);
        Refuse("reduced", "The second model does not contain the first.", () => CategoricalWls.Compare(Of(1), Of(1.00001, z)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1 << 24)]
    [InlineData(1L << 38)]
    public void AModelContainsAColumnThatTwoOfItsColumnsGive(double factor)
    {
        // The third column is a multiple of z plus x.
        var counts = Response.Binomial([50, 40, 80, 20, 90, 30], [.. Enumerable.Repeat(100, 6)]);
        double[] x = [0, 1, 0, 1, 0, 1];
        double[] z = [1, 1, 2, 2, 3, 3];
        var reduced = Fit(new DesignMatrixBuilder(6).Intercept().Continuous<double>("x", x), counts);
        var full = Fit(new DesignMatrixBuilder(6).Intercept().Continuous<double>("z", z)
            .Continuous<double>("mixed", [.. z.Zip(x, (first, second) => (factor * first) + second)]), counts);
        Near([48.262680655531636, 41.277576579718464], [reduced.SumOfSquares, full.SumOfSquares]);
        CategoricalWlsTests.Check(CategoricalWls.Compare(reduced, full), 1, 6.9851040758131719, 0.0082190873580877818);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, -1)]
    [InlineData(5, 2)]
    [InlineData(0.1, 0.7)]
    public void TheCodesOfAGroupDoNotMatter(double first, double second)
    {
        // The predictor is zero in the first group and a time stamp in the second.
        var counts = Response.Binomial([500_000_000, 500_000_000, 200_000_000, 800_000_000],
            [.. Enumerable.Repeat(1_000_000_000, 4)]);
        var fit = Fit(new DesignMatrixBuilder(4).Intercept().Continuous<double>("g", [first, first, second, second])
            .Continuous<double>("t", [0, 0, 1e11, 1e11 + 1]), counts);
        Near([0, 1], [fit.SumOfSquares, fit.PValue]);
        Near([0, 0, -Math.Log(4), Math.Log(4)], fit.FittedValues);
        Check(fit, [0, 0, 1], 2 * Math.Log(4), Math.Sqrt(1.25e-8));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1e12)]
    [InlineData(-1e12)]
    public void AConstantInEveryResponseDoesNotMatter(double constant)
    {
        var means = Means(constant);
        var level = CategoricalWls.Fit(means, new DesignMatrixBuilder(4).Intercept().Build()).GetFitOrThrow();
        var line = CategoricalWls.Fit(means, Design(4, "x", [0, 1, 0, 1])).GetFitOrThrow();
        Near([0, 1, 0, 1], [level.SumOfSquares, level.PValue, line.SumOfSquares, line.PValue]);
        CategoricalWlsTests.Check(CategoricalWls.Compare(level, line), 1, 0, 1);
        Check(line, [0, 1], 0, Math.Sqrt(2.5e-10));

        // The offset takes the same constant out of the log odds.
        var known = Offset.Fixed([.. Times.Select(_ => constant)]);
        var fit = EmpiricalLogits.Fit(new RegressionSpec(Design(8, "t", Times), Counts, Link.Logit, known)).GetFitOrThrow();
        Near([13.214416517492946, 0.039754576446020185], [fit.SumOfSquares, fit.PValue]);
        LogLinearTests.Near(-0.55210529277948954, fit.FittedValues[1]);
        Check(fit, [0, 1], 0.40678345720082325, 0.074938954741125183);
    }

    [Theory]
    [InlineData(1e6, 1e-11)]
    [InlineData(1e12, 1e-11)]
    [InlineData(1e12, 1e-13)]
    public void ATinyChangeInAColumnMattersToALargeResponse(double constant, double change)
    {
        // The change moves a fitted value by many standard errors.
        var means = Means(constant);
        double[] same = [1, 1, 1, 1];
        double[] changed = [1, 1, 1, 1 + change];
        CategoricalWlsFit One(double[] level) => CategoricalWls.Fit(means,
            new DesignMatrixBuilder(4).Continuous<double>("level", level).Build()).GetFitOrThrow();
        CategoricalWlsFit Two(double[] level) => CategoricalWls.Fit(means, new DesignMatrixBuilder(4)
            .Continuous<double>("level", level).Continuous<double>("x", [0, 1, 0, 1]).Build()).GetFitOrThrow();
        CategoricalWlsTests.Check(CategoricalWls.Compare(One(same), Two(same)), 1, 0, 1);

        // Here the larger model fits worse than the smaller one.
        Assert.True(Two(changed).SumOfSquares > One(same).SumOfSquares);
        Refuse("reduced", "The second model does not contain the first.", () => CategoricalWls.Compare(One(same), Two(changed)));
        Refuse("reduced", "The second model does not contain the first.", () => CategoricalWls.Compare(One(changed), Two(same)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e308)]
    [InlineData(double.MaxValue)]
    [InlineData(1e-308)]
    public void TheUnitOfAPredictorDoesNotMatter(double unit)
    {
        var fit = Fit(new DesignMatrixBuilder(4).Intercept().Continuous<double>("x", [0, unit, 0, unit]),
            Response.Binomial([20, 80, 20, 80], [100, 100, 100, 100]));
        Near([0, 1], [fit.SumOfSquares, fit.PValue]);
        Near([-Math.Log(4), Math.Log(4), -Math.Log(4), Math.Log(4)], fit.FittedValues);
        Check(fit, [0, unit], 2 * Math.Log(4), 0.25);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFixedTotalKeepsItsVarianceInEveryCoding(bool sum)
    {
        // With the counts n and 3, the variance of log n is 1/n − 1/(n + 3).
        const double variance = 2.256949153578792e-36;
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var options = new LogLinearOptions { Coding = sum ? CodingOptions.Sum : CodingOptions.Treatment };
        TableWlsFit Of(CountTable table, SamplingPlan plan, params Generator[] terms) => CategoricalWls.Fit(
            LogLinearSpec.Create(table, GeneratorSet.Maximal(terms), plan), options, TestContext.Current.CancellationToken).GetFitOrThrow();

        var fit = Of(CountTable.Create([a], [1L << 60, 3]), SamplingPlan.FixedTotal, Generator.Of(a));
        Assert.Equal(1, fit.Estimate(fit.Basis.CreateContrast([0], [1])).Covariance[0, 0] / variance, 1e-12);

        // With three levels the numbers are not powers of two. The variance of log n is 1/n - 1/(n + 10).
        var level3 = TableAxis.Create<int>("level", [0, 1, 2]);
        var three = Of(CountTable.Create([level3], [1234567890123456789, 7, 3]), SamplingPlan.FixedTotal, Generator.Of(level3));
        Assert.Equal(1, three.Estimate(three.Basis.CreateContrast([0], [1])).Covariance[0, 0] / 6.5610001180980016e-36, 1e-12);

        // Two such totals. A function of one of them has no covariance with the other.
        var two = Of(CountTable.Create([a, b], [1L << 60, 3, 3, 1L << 60]), SamplingPlan.FixedBy(a), Generator.Of(a, b));
        var estimates = two.Estimate(two.Basis.CreateContrast([0, 3], [1, 0, 0, 1]));
        Assert.Equal(1, estimates.Covariance[0, 0] / variance, 1e-12);
        Assert.Equal(1, estimates.Covariance[1, 1] / variance, 1e-12);
        Assert.InRange(Math.Abs(estimates.Covariance[0, 1] / variance), 0, 1e-12);

        // To first order, two equal counts with a fixed total have a constant sum of logs. Only the third log varies.
        var mixed = Of(CountTable.Create([a, b], [1, 1, 1L << 60, 3]), SamplingPlan.FixedBy(a), Generator.Of(a, b));
        Assert.Equal(1, mixed.Estimate(mixed.Basis.CreateContrast([0, 1, 2], [1, 1, 1])).Covariance[0, 0] / variance, 1e-12);

        // Without an effect of b, the totals decide every fitted count.
        var level = Of(CountTable.Create([a, b], [1L << 60, 3, 5, 7]), SamplingPlan.FixedBy(a), Generator.Of(a));
        foreach (var cell in new[] { 0, 1, 2, 3 })
            Assert.Equal(0, level.Estimate(level.Basis.CreateContrast([cell], [1]))[0].StandardError);
    }

    // The mean score of each of four groups. It is 0.5 plus the constant, with a variance of 1/4 over the total of the group.
    private static TableEstimate Means(double constant)
    {
        var group = TableAxis.Create<int>("group", [0, 1, 2, 3]);
        var item = TableAxis.Create<int>("item", [0, 1]);
        var sample = SamplingPlan.FixedBy(group).Apply(CountTable.Create([group, item], [.. Enumerable.Repeat(500_000_000L, 8)]));
        var weights = new double[32];
        for (var i = 0; i < 4; i++)
            (weights[10 * i], weights[(10 * i) + 1]) = (constant, constant + 1);
        return GskTransform.Proportions(sample, [0, 1, 2, 3, 4, 5, 6, 7], weights);
    }

    private static double[] Moved(double origin) => [.. Times.Select(time => origin + time)];

    private static CategoricalWlsFit Fit(DesignMatrixBuilder builder, BinomialResponse? counts = null) =>
        EmpiricalLogits.Fit(new RegressionSpec(builder.Build(), counts ?? Counts, Link.Logit)).GetFitOrThrow();

    private static double[] Values(CategoricalWlsFit fit, double[] weights)
    {
        var estimate = fit.Estimate(Contrast.Linear(fit.ColumnRank.Schema, weights))[0];
        return [estimate.Estimate, estimate.StandardError];
    }

    private static void Check(CategoricalWlsFit fit, double[] weights, double value, double error) =>
        Near([value, error], Values(fit, weights));
}
