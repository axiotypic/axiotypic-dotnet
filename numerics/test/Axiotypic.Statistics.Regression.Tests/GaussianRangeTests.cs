// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.Statistics.Regression;

public sealed class GaussianRangeTests
{
    [Fact]
    public void TheInterceptErrorCanFitWhenTheResidualStandardDeviationOverflows()
    {
        // For two opposite observations, the sample deviation is √2 times their magnitude and the mean's error
        // is the magnitude itself.
        var large = Math.ScaleB(1.5, 1023);
        var fit = Fit(new DesignMatrixBuilder(2).Intercept().Build(), [-large, large]);
        Assert.Equal(double.PositiveInfinity, fit.ResidualStandardDeviation);
        Assert.Equal(1, fit.GetCoefficientTest(0).StandardError / large, 14);

        using var file = new MemoryStream();
        fit.Save(file);
        file.Position = 0;
        var loaded = GeneralizedLinearModel.Load<GaussianFit>(file);
        Assert.Equal(fit.GetCoefficientTest(0), loaded.GetCoefficientTest(0));
    }

    [Fact]
    public void AScaledInterceptContrastKeepsTheDigitsOfASubnormalError()
    {
        // The sample deviation is one unit of the smallest double. The mean's error is that divided by √3.
        var fit = Fit(new DesignMatrixBuilder(3).Intercept().Build(), [-double.Epsilon, 0, double.Epsilon]);
        var contrast = Contrast.Linear(fit.Schema, [Math.ScaleB(1, 1023)]);
        Assert.Equal(1 / Math.Sqrt(3), Math.ScaleB(fit.Estimate(contrast)[0].StandardError, 51), 14);
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(1e-9)]
    [InlineData(1e-20)]
    [InlineData(double.Epsilon)]
    public void SmallConfidenceLevelsKeepTheirWidth(double level)
    {
        // With one degree of freedom the central t quantile is tan(π level / 2). Scale the level first if it
        // is subnormal, where tan(x) and x agree to far more than double precision.
        var scale = Math.ScaleB(1, 512);
        var expected = double.IsSubnormal(level) ? scale * level * (Math.PI / 2) : scale * Math.Tan(level * (Math.PI / 2));
        // Only the first row contributes to the estimate, so its value is exactly zero.
        var design = new DesignMatrixBuilder().Continuous<double>("x", [1, 0]).Build();
        var fit = Fit(design, [0, scale]);
        var test = fit.GetCoefficientTest(0);
        var interval = test.GetConfidenceInterval(level);
        Assert.Equal(1, interval.Upper / expected, 1e-13);
        Assert.Equal(-1, interval.Lower / expected, 1e-13);
        Assert.Equal(1, fit.GetConfidenceIntervals(design, level: level)[0].Upper / expected, 1e-13);
        Assert.Equal(1, new SatterthwaiteTTest(0, scale, 0, 1, 1).GetConfidenceInterval(level).Upper / expected, 1e-13);

        if (level < 1e-7)
        {
            // The central normal quantile near zero is level times √(π / 2), with relative error of order level².
            var normal = new MarginalEstimate(0, scale, 0, null, 1).GetConfidenceInterval(level);
            Assert.Equal(1, normal.Upper / (scale * level * Math.Sqrt(Math.PI / 2)), 1e-13);
        }
    }

    [Theory]
    [InlineData(-800)]
    [InlineData(800)]
    public void ScalingTheResponsePreservesTestsAndIntervals(int exponent)
    {
        var scale = Math.ScaleB(1, exponent);
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", GaussianExample.X).Build();
        var fit = Fit(design, [scale, 4 * scale, 4 * scale]);
        var slope = Contrast.ForColumn(fit.Schema.Columns[1]);
        var estimate = fit.Estimate(slope);
        Assert.Equal(Math.Sqrt(0.75), estimate[0].StandardError / scale, 12);
        Assert.Equal(Math.Sqrt(3), fit.TTest(slope.EqualTo()).Statistic, 12);
        Assert.Equal(3, fit.WaldTest(slope.EqualTo()).Statistic, 12);
        Assert.Equal(3 + Math.Sqrt(2), fit.GetPredictionIntervals(design, level: 0.5)[1].Upper / scale, 12);
        Assert.Equal(3 - Math.Sqrt(0.5), fit.GetConfidenceIntervals(design, level: 0.5)[1].Lower / scale, 12);

        var smaller = GeneralizedLinearModel.FitGaussian(fit.Specification.Without(fit.Schema.Term("x"))).GetFitOrThrow();
        Assert.Equal(1, smaller.GetCoefficientTest(0).StandardError / scale, 12);
        var rows = smaller.Schema.Transform(1);
        // The 75th percentile of t with two degrees of freedom is √(2/3).
        Assert.Equal(3 + Math.Sqrt(2.0 / 3), smaller.GetConfidenceIntervals(rows, level: 0.5)[0].Upper / scale, 12);
    }

    [Fact]
    public void ConstantCoefficientVarianceCanBeFiniteWhenResidualVarianceOverflows()
    {
        var fit = Fit(new DesignMatrixBuilder(7).Intercept().Build(), [-3e154, 3e154, 0, 0, 0, 0, 0]);
        Assert.Equal(double.PositiveInfinity, fit.ResidualVariance);
        Assert.Equal(3.0 / 7, fit.Covariance[0, 0] / 1e308, 12);
    }

    [Fact]
    public void MaximizedLogLikelihoodRemainsFiniteWhenTheNormOverflows()
    {
        var large = Math.ScaleB(1.5, 1023);
        var fit = Fit(new DesignMatrixBuilder().Continuous<double>("x", [1, 0, 0, 0]).Build(),
            [large, large, large, double.Epsilon]);
        // RSS / n = large² / 2 up to an unrepresentably small correction.
        Assert.Equal(-2 * (Math.Log(Math.PI) + 1 + 2 * Math.Log(large)), fit.LogLikelihood, 1e-11);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-3)]
    [InlineData(0.5)]
    public void RescaledContrastsUseTheTranslatedDesign(double multiplier)
    {
        const double Origin = 1e12;
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("x", [Origin - 1, Origin, Origin + 1]).Build();
        var fit = Fit(design, [1, 4, 5]);
        var a = Contrast.Linear(fit.Schema, [1, Origin]);
        var b = Contrast.Linear(fit.Schema, [multiplier, multiplier * Origin]);
        var slope = Contrast.ForColumn(fit.Schema.Columns[1]);
        Assert.Equal(multiplier * (10.0 / 3), fit.Estimate(b)[0].Estimate, 12);
        Assert.Equal(Math.Sign(multiplier) * fit.TTest(a.EqualTo([3])).Statistic,
            fit.TTest(b.EqualTo([3 * multiplier])).Statistic, 12);
        Assert.Equal(fit.WaldTest(Contrast.Stack(a, slope).EqualTo()).Statistic,
            fit.WaldTest(Contrast.Stack(b, slope).EqualTo()).Statistic, 11);
    }

    [Fact]
    public void NestedComparisonHandlesAnOverflowingExtraNorm()
    {
        var b = Math.ScaleB(1, 1023);
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("x", [-1, 0, 1, -1, 0, 1, -1, 0, 1]).Build();
        var fit = Fit(design, [-b, b, b, -b, b, b, -b, b, b]);
        var reduced = GeneralizedLinearModel.FitGaussian(fit.Specification.Without(fit.Schema.Term("x"))).GetFitOrThrow();
        Assert.Equal(21, fit.CompareNested(reduced).Statistic, 11);
    }

    [Fact]
    public void NestedComparisonHandlesAnOverflowingFullNorm()
    {
        var b = Math.ScaleB(1.5, 1023);
        var design = new DesignMatrixBuilder().Continuous<double>("x", [1, 0, 0, 0])
            .Continuous<double>("z", [0, 1, 0, 0]).Build();
        var fit = Fit(design, [b, b, b, -b]);
        var reduced = GeneralizedLinearModel.FitGaussian(fit.Specification.Without(fit.Schema.Term("z"))).GetFitOrThrow();
        Assert.Equal(1, fit.CompareNested(reduced).Statistic, 12);
    }

    [Fact]
    public void SubnormalErrorsAndPredictorsCanYieldOrdinaryUncertainty()
    {
        const double E = double.Epsilon;
        var design = new DesignMatrixBuilder().Continuous<double>("x", [1, 0, 0, 0, 0, 0, 0])
            .Continuous<double>("z", [0, E, 0, 0, 0, 0, 0]).Build();
        var fit = Fit(design, [Math.ScaleB(1, 1023), E, E, 0, 0, 0, 0]);
        var z = fit.Estimate(Contrast.ForColumn(fit.Schema.Columns[1]));
        Assert.Equal(1, z[0].Estimate);
        Assert.Equal(1 / Math.Sqrt(5), z[0].StandardError, 14);
        Assert.Equal(0.2, z.Covariance[0, 0], 14);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExactFitsDoNotProvideFTests(bool constant)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, 1, 2, 3]).Build();
        var fit = Fit(design, constant ? [2, 2, 2, 2] : [1, 3, 5, 7]);
        var reduced = GeneralizedLinearModel.FitGaussian(fit.Specification.Without(fit.Schema.Term("x"))).GetFitOrThrow();
        var a = Contrast.ForColumn(fit.Schema.Columns[0]);
        var b = Contrast.ForColumn(fit.Schema.Columns[1]);
        Assert.Equal(0, fit.ResidualSumOfSquares);
        Assert.Throws<InvalidOperationException>(() => fit.WaldTest(b.EqualTo()));
        Assert.Throws<InvalidOperationException>(() => fit.WaldTest(Contrast.Stack(a, b).EqualTo()));
        Assert.Throws<InvalidOperationException>(() => fit.CompareNested(reduced));
        Assert.Null(fit.OverallTest);
    }

    private static GaussianFit Fit(DesignMatrix design, double[] values) =>
        GeneralizedLinearModel.FitGaussian(new RegressionSpec(design, Response.Gaussian(values), Link.Identity)).GetFitOrThrow();
}
