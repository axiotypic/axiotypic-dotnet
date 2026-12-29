// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Categorical.Tests.CategoricalWlsTests;
using static Axiotypic.Statistics.Categorical.Tests.GskTransformTests;

namespace Axiotypic.Statistics.Categorical.Tests;

/// <summary>A number added to every value of a predictor changes coefficients but not the model.</summary>
public sealed class PredictorOriginTests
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
        // The product of two predictors nearly repeats the first one, and no change of origin prevents that.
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
        // The first function has 1e28 times the weight of the others. Rounding does not hide a column, but it nearly does.
        double[] derivatives = [1, 0, 0, 0, 0, 1e14, 0, 0, 0, 0, 1e14, 0, 0, 0, 0, 1e14];
        var functions = GskTransform.Delta(Injuries(Modeling.Tables.SamplingKind.ProductMultinomial), [1, 3, 5, 7], [1, 2, 3, 5],
            derivatives);
        CategoricalWlsFit Of(DesignMatrixBuilder builder) => CategoricalWls.Fit(functions, builder.Build()).GetFitOrThrow();
        var reduced = Of(new DesignMatrixBuilder(4).Intercept().Continuous<double>("x", [1, 0, 1, 0]));
        var full = Of(new DesignMatrixBuilder(4).Intercept().Continuous<double>("a", [1, 1, 0, 0])
            .Continuous<double>("b", [1, 0, 0, 1]));
        Refuse("reduced", "The second model does not contain the first.", () => CategoricalWls.Compare(reduced, full));
    }

    private static double[] Moved(double origin) => [.. Times.Select(time => origin + time)];

    private static CategoricalWlsFit Fit(DesignMatrixBuilder builder) =>
        EmpiricalLogits.Fit(new RegressionSpec(builder.Build(), Counts, Link.Logit)).GetFitOrThrow();

    private static double[] Values(CategoricalWlsFit fit, double[] weights)
    {
        var estimate = fit.Estimate(Contrast.Linear(fit.ColumnRank.Schema, weights))[0];
        return [estimate.Estimate, estimate.StandardError];
    }

    private static void Check(CategoricalWlsFit fit, double[] weights, double value, double error) =>
        Near([value, error], Values(fit, weights));
}
