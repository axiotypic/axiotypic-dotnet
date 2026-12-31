// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

public sealed class GeneralizedLeastSquaresTests
{
    private static RegressionSpec Line() => new(new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2]).Build(),
        Response.Gaussian([11d, 3, 5]), Link.Identity, Offset.Fixed([10d, -2, 1]));

    private static ObservationCovariance Matrix(double[] values) =>
        new([4, 6, 9], new ReadOnlyTensorSpan<double>(values, [3, 3]));

    [Theory]
    [InlineData(CovarianceScale.Known, 1)]
    [InlineData(CovarianceScale.Estimated, 25.0 / 6)]
    public void CorrelationChangesTheSlopeAndBothSourcesOfPredictionError(CovarianceScale scale, double multiplier)
    {
        // Subtract the first adjusted row from the second. The three rows become (1,0), (0,1), (1,2)
        // with responses 1,4,4. The inverse information has rows (5,-2) and (-2,2), divided by six.
        var spec = Line();
        var covariance = Matrix([1, 1, 0, 1, 2, 0, 0, 0, 1]);
        var fit = GeneralizedLeastSquares.Fit(spec, [4, 6, 9], covariance, scale).GetFitOrThrow();
        Near(1.5, GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow().Coefficients.AsReadOnlySpan()[1]);
        Near([1.0 / 6, 7.0 / 3], fit.Coefficients.AsReadOnlySpan());
        Near([61.0 / 6, 0.5, 35.0 / 6], fit.FittedValues);
        Near([5.0 / 6, 2.5, -5.0 / 6], fit.Residuals);
        Near([5.0 / 6, 5.0 / 3, -5.0 / 6], fit.WhitenedResiduals);
        Near(25.0 / 6, fit.SumOfSquares);
        Assert.Equal(1, fit.DegreesOfFreedom);
        Assert.Equal(scale, fit.Scale);
        Near(multiplier, fit.Dispersion);
        Near(5 * multiplier / 6, fit.Covariance[0, 0]);
        Near(-multiplier / 3, fit.Covariance[0, 1]);
        Near(multiplier / 3, fit.Covariance[1, 1]);

        var means = fit.MeanCovariance(spec.Design);
        Near(multiplier / 2, means[0, 1]);
        Near(multiplier / 2, means[1, 1]);
        var prediction = fit.PredictiveCovariance(spec.Design, [4, 6, 9], covariance);
        Near(1.5 * multiplier, prediction[0, 1]);
        Near(2.5 * multiplier, prediction[1, 1]);
        Assert.Throws<ArgumentException>("rowIds", () => fit.PredictiveCovariance(spec.Design, [6, 4, 9], covariance));
    }

    [Fact]
    public void IdentityAndDiagonalCovariancesRecoverOrdinaryAndWeightedFits()
    {
        var spec = Line();
        var ordinary = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var identity = Matrix([1, 0, 0, 0, 1, 0, 0, 0, 1]);
        var fit = GeneralizedLeastSquares.Fit(spec, [4, 6, 9], identity, CovarianceScale.Estimated).GetFitOrThrow();
        Near(ordinary.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Near(ordinary.Covariance, fit.Covariance);
        Near(ordinary.Residuals, fit.Residuals);

        var weights = ObservationWeights.Precision([1d, 4, 0.5]);
        var weighted = Glm.Fit(GlmSpec.From(spec, weights)).GetFitOrThrow();
        var diagonal = Matrix([1, 0, 0, 0, 0.25, 0, 0, 0, 2]);
        var other = GeneralizedLeastSquares.Fit(spec, [4, 6, 9], diagonal, CovarianceScale.Estimated).GetFitOrThrow();
        Near(weighted.Coefficients.AsReadOnlySpan(), other.Coefficients.AsReadOnlySpan());
        Near(weighted.Covariance, other.Covariance);
        Near(weighted.Deviance, other.SumOfSquares);
    }

    [Theory]
    [InlineData(-1000)]
    [InlineData(0)]
    [InlineData(960)]
    [InlineData(1000)]
    public void EstimatedCovarianceIgnoresTheCommonScale(int exponent)
    {
        // The sample variance is step². The variance of the mean is a third of that, even when
        // the multiplier of the supplied covariance, step² / scale, rounds to zero.
        var scale = Math.ScaleB(1, exponent);
        var covariance = Matrix([scale, 0, 0, 0, scale, 0, 0, 0, scale]);
        var step = Math.ScaleB(1.3, -50);
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([-step, 0, step]), Link.Identity);
        var fit = GeneralizedLeastSquares.Fit(spec, [4, 6, 9], covariance, CovarianceScale.Estimated).GetFitOrThrow();
        var variance = step * step;
        Near(1.0 / 3, fit.Covariance[0, 0] / variance);
        var predictions = fit.PredictiveCovariance(design, [4, 6, 9], covariance);
        Near(4.0 / 3, predictions[0, 0] / variance);
        Near(1.0 / 3, predictions[0, 1] / variance);
    }

    [Fact]
    public void IdentityCovariancePreservesAnEffectSmallerThanTheSharedOffsetSpacing()
    {
        const double Shared = 1L << 53;
        const double Step = 1 << 26;
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0, 1, 0, 1]).Build();
        var response = Response.Gaussian([0, 0.125, Step, Step + 0.375]);
        var offset = Offset.Fixed([Shared, Shared, Shared + Step, Shared + Step]);
        var spec = new RegressionSpec(design, response, Link.Identity, offset);
        var ordinary = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        double[] identity = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
        var covariance = new ObservationCovariance([0, 1, 2, 3], new ReadOnlyTensorSpan<double>(identity, [4, 4]));
        var fit = GeneralizedLeastSquares.Fit(spec, [0, 1, 2, 3], covariance, CovarianceScale.Estimated).GetFitOrThrow();
        Near(0.25, fit.Coefficients.AsReadOnlySpan()[1]);
        Near(1.0 / 32, fit.SumOfSquares);
        Near(ordinary.Residuals, fit.Residuals);
        Near(ordinary.Covariance, fit.Covariance);
    }

    [Fact]
    public void WhiteningPreservesTheOffsetRemaindersWithoutAnIntercept()
    {
        // Solving each pair subtracts its first row from its second. The two differences, 0.125 and
        // 0.375, survive only in the remainders of the offset subtraction.
        const double Shared = 1L << 53;
        var design = new DesignMatrixBuilder().Continuous("a", [1d, 1, 2, 2]).Continuous("b", [0d, 1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([0.125, 0.25, 0.25, 0.625]), Link.Identity,
            Offset.Fixed([Shared, Shared, 2 * Shared, 2 * Shared]));
        double[] entries = [1, 1, 0, 0, 1, 2, 0, 0, 0, 0, 1, 1, 0, 0, 1, 2];
        var covariance = new ObservationCovariance([0, 1, 2, 3], new ReadOnlyTensorSpan<double>(entries, [4, 4]));
        var fit = GeneralizedLeastSquares.Fit(spec, [0, 1, 2, 3], covariance, CovarianceScale.Estimated).GetFitOrThrow();
        Near(0.25, fit.Coefficients.AsReadOnlySpan()[1]);
        Near(1.0 / 32, fit.SumOfSquares);
        Near([0, -0.125, 0, 0.125], fit.WhitenedResiduals);
    }

    [Fact]
    public void OnlyKnownScaleGivesUncertaintyForASaturatedFit()
    {
        var spec = Line().SelectRows([0, 1]);
        var covariance = new ObservationCovariance([4, 6], new ReadOnlyTensorSpan<double>(new double[] { 1, 1, 1, 2 }, [2, 2]));
        var known = GeneralizedLeastSquares.Fit(spec, [4, 6], covariance, CovarianceScale.Known).GetFitOrThrow();
        Near(1, known.Covariance[1, 1]);
        Near(0, known.Covariance[0, 1]);
        var estimated = GeneralizedLeastSquares.Fit(spec, [4, 6], covariance, CovarianceScale.Estimated).GetFitOrThrow();
        Assert.True(double.IsNaN(estimated.Dispersion));
        Assert.True(double.IsNaN(estimated.Covariance[1, 1]));
        Assert.Throws<InvalidOperationException>(() => estimated.MeanCovariance(spec.Design));
    }

    [Fact]
    public void TheCovarianceCopiesBothAxesAndRequiresTheirExactOrder()
    {
        int[] keys = [4, 6, 9];
        double[] entries = [1, 1, 0, 1, 2, 0, 0, 0, 1];
        var covariance = new ObservationCovariance(keys, new ReadOnlyTensorSpan<double>(entries, [3, 3]));
        keys[0] = 2;
        entries[0] = 5;
        Assert.Equal(4, covariance.RowIds[0]);
        Near(1, covariance.Matrix[0, 0]);
        Assert.Throws<ArgumentException>("rowIds", () => GeneralizedLeastSquares.Fit(Line(), keys, covariance, CovarianceScale.Known));
        Assert.Throws<ArgumentException>("rowIds", () => GeneralizedLeastSquares.Fit(Line(), [], covariance, CovarianceScale.Known));
        Assert.Throws<ArgumentException>("rowIds", () =>
            new ObservationCovariance([1, 2, 1], new ReadOnlyTensorSpan<double>(entries, [3, 3])));
        Assert.Throws<ArgumentException>("covariance", () => new ObservationCovariance([1, 2], covariance.Matrix));
        Assert.Throws<ArgumentException>("covariance", () => Matrix([1, 2, 0, 2, 1, 0, 0, 0, 1]));
        Assert.Throws<ArgumentException>("covariance", () => Matrix([2, 2, 0, 2, 2, 0, 0, 0, 1]));
        Assert.Throws<ArgumentException>("covariance", () => Matrix([1, 1, 0, 0, 2, 0, 0, 0, 1]));
        Assert.Throws<ArgumentException>("covariance", () => Matrix([1, 0, 0, 0, double.NaN, 0, 0, 0, 1]));
    }

    [Fact]
    public void AliasesAndMissingValuesReferToTheOriginalRowsAndColumns()
    {
        var covariance = Matrix([1, 1, 0, 1, 2, 0, 0, 0, 1]);
        var spec = Line().SelectRows([1, 1, 1]);
        var result = GeneralizedLeastSquares.Fit(spec, [4, 6, 9], covariance, CovarianceScale.Known);
        Assert.Same(spec.Design.Schema.Columns[1], Assert.IsType<RankDeficient>(result.Value).AliasedColumn);
        var missing = Line().WithResponse(Response.Gaussian([1d, double.NaN, 3]));
        var failure = GeneralizedLeastSquares.Fit(missing, [4, 6, 9], covariance, CovarianceScale.Known);
        Assert.Equal(1, Assert.Single(Assert.IsType<MissingData>(failure.Value).Observations).Row);
    }
}
