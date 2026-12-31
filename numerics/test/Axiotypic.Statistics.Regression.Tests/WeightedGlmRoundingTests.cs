// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>Checks fits with weights where the rows, columns or offsets have very different sizes.</summary>
public sealed class WeightedGlmRoundingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DesignMatrix Mean(int rows) => new DesignMatrixBuilder(rows).Intercept().Build();

    private static DesignMatrix Line(params double[] x) => new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();

    private static DesignMatrix Column(params double[] x) => new DesignMatrixBuilder().Continuous("x", x).Build();

    private static RegressionSpec Gaussian(DesignMatrix design, double[] response, double[]? offset = null) =>
        new(design, Response.Gaussian(response), Link.Identity, offset is null ? null : Offset.Fixed(offset));

    private static ExtendedGlmFit Fit(RegressionSpec spec, ObservationWeights? weights) =>
        Glm.Fit(GlmSpec.From(spec, weights)).GetFitOrThrow();

    private static int[] Repeat(int[] frequencies) =>
        [.. frequencies.SelectMany((frequency, row) => Enumerable.Repeat(row, frequency))];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FittedCountsDoNotLoseTheDigitsOfTheCoefficients(bool weighted)
    {
        // The log means lie on a line, so each fitted mean is its observation. The coefficients round to about 1e-4 of a mean.
        var design = Line(1e12, 1e12 + 1, 1e12 + 2);
        var weights = weighted ? ObservationWeights.Frequency([2, 1, 3]) : null;
        var poisson = Fit(new RegressionSpec(design, Response.Poisson([1, 2, 4]), Link.Log), weights);
        Near([1, 2, 4], poisson.FittedValues);
        Near([0, 0, 0], poisson.Residuals);
        Near(0, poisson.Deviance);

        // The odds are 1/4, 1 and 4.
        var binomial = Fit(new RegressionSpec(design, Response.Binomial([2, 5, 8], 10), Link.Logit), weights);
        Near([0.2, 0.5, 0.8], binomial.FittedValues);
        Near([0, 0, 0], binomial.Residuals);
    }

    [Theory]
    [InlineData(1e200, 1)]
    [InlineData(1e300, 1e-150)]
    [InlineData(1e10, 1e-300)]
    public void ALargeRowDoesNotHideTheResidualsOfTheOthers(double large, double small)
    {
        // Only the first row has a predictor, so the residuals of the others are the observations.
        var spec = Gaussian(Column(1, 0, 0), [large, small, 2 * small]);
        var fit = Fit(spec, ObservationWeights.Frequency([1, 1, 1]));
        var expected = GeneralizedLinearModel.Fit(spec, Token).GetFitOrThrow();
        Near(1, fit.Coefficients[0] / large);
        Assert.Equal([0, small, 2 * small], fit.Residuals);
        Near(expected.LogLikelihood, fit.LogLikelihood!.Value);
        Assert.Equal(5 * small * small, fit.Deviance, 1e-10 * small * small);
        Assert.Equal(2.5 * small * small, fit.Dispersion!.Value, 1e-10 * small * small);
        Assert.Equal(2.5 * small * small, fit.Covariance[0, 0], 1e-10 * small * small);
    }

    [Theory]
    [InlineData(1e10)]
    [InlineData(1e34)]
    [InlineData(1e100)]
    public void AnImpreciseOutlierSetsNeitherTheStartNorTheEnd(double outlier)
    {
        // The outlier adds one to the deviance. The other rows have the means 1.5 and 3, and the slope 5/5 = 1.
        double[] response = [1, 3, 4, 4];
        foreach (var unit in new[] { 0.7, 1, 1.5, 3, 1e30 })
        {
            var precision = unit / outlier / outlier;
            var mean = Fit(Gaussian(Mean(3), [1, 3, outlier]), ObservationWeights.Precision([unit, unit, precision]));
            Near([2], mean.Coefficients.AsReadOnlySpan());
            Near(3, mean.Deviance / unit);
            Near(0.75, mean.Covariance[0, 0]);

            var line = Fit(Gaussian(Line(0, 1, 2, 3, 1), [.. response, outlier]),
                ObservationWeights.Precision([unit, unit, unit, unit, precision]));
            Near([1.5, 1], line.Coefficients.AsReadOnlySpan());
            Near([1.5, 2.5, 3.5, 4.5, 2.5], line.FittedValues);
            Near([-0.5, 0.5, 0.5, -0.5], line.Residuals[..4]);
            Near(2, line.Deviance / unit);
            Near(2 / 3d / 5, line.Covariance[1, 1]);
        }
    }

    [Theory]
    [InlineData(1e18)]
    [InlineData(-1e18)]
    [InlineData(1e30)]
    public void AShiftOfTheOffsetsMovesOnlyTheIntercept(double shift)
    {
        var weights = ObservationWeights.Combine(ObservationWeights.Frequency([1, 2, 1, 3]), ObservationWeights.Precision([1, 0.5, 2, 1]));
        double[] response = [1, 2, 4, 4];
        double[] shifts = [shift, shift, shift, shift];

        // The last design has no intercept, although its column is constant.
        foreach (var design in new[] { Mean(4), Line(0, 1, 2, 3), Column(1, 1, 1, 1) })
        {
            var expected = Fit(Gaussian(design, response), weights);
            var fit = Fit(Gaussian(design, response, shifts), weights);
            Near(expected.FittedValues, fit.FittedValues);
            Near(expected.Residuals, fit.Residuals);
            Near(expected.Deviance, fit.Deviance);
            Near(expected.Covariance, fit.Covariance);
            Near(1, (expected.Coefficients[0] - shift) / fit.Coefficients[0]);
        }
    }

    [Theory]
    [InlineData(1e8)]
    [InlineData(1e14)]
    public void ALargeResponseOnTheColumnsLeavesSmallResiduals(double large)
    {
        // The first column is constant but not an intercept, so nothing removes the mean first. The slope is 6.5/5 = 1.3, and
        // the residuals are -0.3, 0.4, 0.1 and -0.2. Twice each row leaves 8 - 2 degrees of freedom.
        var design = new DesignMatrixBuilder().Continuous("c", [3d, 3, 3, 3]).Continuous("x", [1d, 2, 3, 4]).Build();
        double[] response = [large + 1, large + 3, large + 4, large + 5];
        var fit = Fit(Gaussian(design, response), ObservationWeights.Frequency([2, 2, 2, 2]));
        Near([-0.3, 0.4, 0.1, -0.2], fit.Residuals);
        Near(0.6, fit.Deviance);
        Near(0.1, fit.Dispersion!.Value);
        Near(1.3, fit.Coefficients[1]);
        Near(0.1 / 10, fit.Covariance[1, 1]);
    }

    [Fact]
    public void TheRoundingOfAProductStaysOutOfTheResiduals()
    {
        // Each response is exact, but the slope times x is not. It rounds to 1/8, and the errors are close to 1.
        double[] x = [1048573, 700001, 300007, 900001];
        double[] errors = [1, -1, 2, -2];
        var slope = x.Zip(errors, (value, error) => value * error).Sum() / x.Sum(value => value * value);
        var fit = Fit(Gaussian(Column(x), [.. x.Zip(errors, (value, error) => value * (1 << 30) + error)]),
            ObservationWeights.Frequency([1, 1, 1, 1]));
        double[] expected = [.. x.Zip(errors, (value, error) => error - value * slope)];
        Near(expected, fit.Residuals);
        Near(expected.Sum(value => value * value), fit.Deviance);
        Near(1 << 30, fit.Coefficients[0]);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(0.7, 0.9)]
    public void ALongFirstStepLeavesNoErrorBehind(double second, double third)
    {
        // The last two rows give the second coefficient. The first step has an error of about 1e184 in it.
        var design = new DesignMatrixBuilder().Continuous("a", [1d, 0, 0]).Continuous("b", [0.3, second, third]).Build();
        var fit = Fit(Gaussian(design, [1e200, 1, 2]), ObservationWeights.Frequency([1, 1, 1]));
        var squares = second * second + third * third;
        var slope = (second + 2 * third) / squares;
        double[] residuals = [1 - second * slope, 2 - third * slope];
        var variance = residuals.Sum(value => value * value);
        Near(1, fit.Coefficients[0] / 1e200);
        Near(slope, fit.Coefficients[1]);
        Near(residuals, fit.Residuals[1..]);
        Near(variance, fit.Dispersion!.Value);
        Near(variance / squares, fit.Covariance[1, 1]);
    }

    [Theory]
    [InlineData(1e-13)]
    [InlineData(1e-20)]
    [InlineData(1e-24)]
    public void APreciseRowFarFromZeroCanHoldTheLine(double precision)
    {
        // The line goes through the first row, and its slope of 0.6 comes from the others. The rounding of a coefficient moves the
        // first mean by about 1e-4, which counts for more than the misfit of the others.
        var fit = Fit(Gaussian(Line(1e12, 1e12 + 1, 1e12 + 3), [2, 5, 3]),
            ObservationWeights.Precision([1, precision, precision]));
        Near(0.6, fit.Coefficients[1]);
        Near([0, 2.4, -0.8], fit.Residuals);
        Near(6.4, fit.Dispersion!.Value / precision);
        Near(0.64, fit.Covariance[1, 1]);
    }

    [Fact]
    public void AModelOfCommonNumbersNeedsTwoSteps()
    {
        // The second step finds that the first left only rounding.
        var fit = Fit(Gaussian(Line(0, 1, 2, 4), [1, 4, 4, 9]), ObservationWeights.Precision([1d, 2, 1, 0.5]));
        Assert.Equal(2, fit.Iterations);
    }

    [Theory]
    [InlineData(0, 0.6)]
    [InlineData(1e12, 3)] // Here the terms of a mean are 1e12 times the mean, and their rounding limits the residuals.
    public void AnExactFitNeedsFewSteps(double origin, double width)
    {
        // Two rows determine the line, so the residuals are only rounding.
        var fit = Fit(Gaussian(Line(origin, origin + width), [2.1, 2.8]), ObservationWeights.Precision([1d, 3]));
        Near(0.7 / width, fit.Coefficients[1]);
        Near([2.1, 2.8], fit.FittedValues);
        Near([0, 0], fit.Residuals);
        Assert.InRange(fit.Iterations, 1, 5);
    }

    [Fact]
    public void ResidualsOfAnyOrderAndSizeAddUp()
    {
        // Only one row has a predictor, so the other residuals are 1e-200 and 2.
        double[] response = [1e-200, 2, 3];
        var weights = ObservationWeights.Frequency([1, 1, 1]);
        Near(4, Fit(Gaussian(Column(0, 0, 1), response), weights).Deviance);
        Near(4, Fit(Gaussian(Column(1, 0, 0), [3, 2, 1e-200]), weights).Deviance);
    }

    [Fact]
    public void ResponsesNearTheEndOfTheRangeHaveAFit()
    {
        // The sum of the eight observations is outside the range of a double, but their mean is not.
        const double Unit = 1e307;
        double[] response = [15 * Unit, 14 * Unit, 16 * Unit];
        var weights = ObservationWeights.Frequency([3, 2, 3]);
        Near(121 / 8d, Fit(Gaussian(Mean(3), response), weights).Coefficients[0] / Unit);
        var expected = Fit(Gaussian(Line(0, 1, 3), [15, 14, 16]), weights);
        var fit = Fit(Gaussian(Line(0, 1, 3), response), weights);
        for (var i = 0; i < 3; i++)
        {
            Near(expected.FittedValues[i], fit.FittedValues[i] / Unit);
            Near(expected.Residuals[i], fit.Residuals[i] / Unit);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e-309)]
    [InlineData(1e-200)]
    [InlineData(1e300)]
    public void ACommonUnitOfTheResponseAndTheColumnCancels(double unit)
    {
        // Only the first row has a predictor. Its coefficient is one in every unit.
        var weights = ObservationWeights.Frequency([1, 1, 1]);
        var fit = Fit(Gaussian(Column(unit, 0, 0), [unit, unit, unit]), weights);
        Near([1], fit.Coefficients.AsReadOnlySpan());
        Near(1, fit.Covariance[0, 0]);
        Assert.Equal([unit, 0, 0], fit.FittedValues);
        Assert.Equal([0, unit, unit], fit.Residuals);
        Near(Fit(Gaussian(Column(1, 0, 0), [1, 1, 1]), weights).LogLikelihood!.Value - 3 * Math.Log(unit), fit.LogLikelihood!.Value);
    }

    [Fact]
    public void ASlopeAndItsVarianceKeepTheirDigitsInSubnormalUnits()
    {
        // In units of the smallest double the column is constant at one. The mean is 7/3 and the sum of squared
        // deviations is 14/3. Divide by two residual degrees of freedom and then by three observations.
        const double Unit = double.Epsilon;
        var spec = Gaussian(Column(Unit, Unit, Unit), [Unit, 2 * Unit, 4 * Unit]);
        var fit = Fit(spec, ObservationWeights.Frequency([1, 1, 1]));
        Near(7 / 3d, fit.Coefficients[0]);
        Near(7 / 9d, fit.Covariance[0, 0]);
    }

    [Fact]
    public void ATinyAdjustedResponseCanAccompanyALargeOffset()
    {
        // The adjusted responses are 0, 0 and 3 units. The first fitted value rounds back to the offset.
        const double Unit = double.Epsilon;
        var spec = Gaussian(Mean(3), [double.MaxValue, 0, 3 * Unit], [double.MaxValue, 0, 0]);
        var fit = Fit(spec, ObservationWeights.Frequency([1, 1, 1]));
        Assert.Equal([double.MaxValue, Unit, Unit], fit.FittedValues);
    }

    [Fact]
    public void LargeResponsesOfBothSignsKeepTheirMean()
    {
        // The large values cancel, and the four others add up to four.
        int[] frequencies = [1, 4, 1];
        var spec = Gaussian(Mean(3), [1e16, 1, -1e16]);
        var expected = GeneralizedLinearModel.Fit(spec.SelectRows(Repeat(frequencies)), Token).GetFitOrThrow();
        var fit = Fit(spec, ObservationWeights.Frequency(frequencies));
        Near([4 / 6d], fit.Coefficients.AsReadOnlySpan());
        Near(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Near([4 / 6d, 4 / 6d, 4 / 6d], fit.FittedValues);
        Near(1 - 4 / 6d, fit.Residuals[1]);

        // No step of the solver is needed.
        Assert.Equal(0, fit.Iterations);

        // Half of each large value, with twice its weight, has the same sum. The total weight is eight.
        fit = Fit(Gaussian(Mean(3), [5e15, 1, -5e15]), ObservationWeights.Precision([2d, 4, 2]));
        Near([4 / 8d], fit.Coefficients.AsReadOnlySpan());
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 1, 1)]
    public void ARowWithoutTrialsKeepsTheIndexThatTheCallerGave(int first, int second, int last)
    {
        var spec = new RegressionSpec(Mean(3), Response.Binomial([1, 2, 0], [4, 4, 0]), Link.Logit);
        var error = Assert.Throws<ArgumentException>("spec",
            () => Glm.Fit(GlmSpec.From(spec, ObservationWeights.Frequency([first, second, last]))));
        Assert.StartsWith("Row 2 has no trials.", error.Message, StringComparison.Ordinal);
        Assert.Equal(1 / 4d + 1 / 8d, Fit(spec, ObservationWeights.Frequency([1, 1, 0])).FittedValues[0], 1e-10);
    }

    [Theory]
    [InlineData(Family.Binomial, 70)]
    [InlineData(Family.Poisson, 8)]
    public void ACountFitStartsAtTheSamePlaceAsWithRepeatedRows(Family family, double shift)
    {
        // The offsets differ so much that the start decides how the solver gets on. The column is constant, but it is not an
        // intercept, so the Poisson solver starts from the rows too.
        int[] frequencies = [2, 1];
        var response = family == Family.Binomial ? Response.Binomial([1, 1], 2) : (Response)Response.Poisson([1, 3]);
        var spec = new RegressionSpec(Column(1, 1), response, family == Family.Binomial ? Link.Logit : Link.Log,
            Offset.Fixed([0d, shift]));
        var expected = GeneralizedLinearModel.Fit(spec.SelectRows(Repeat(frequencies)), Token).GetFitOrThrow();
        var fit = Fit(spec, ObservationWeights.Frequency(frequencies));
        NearSummary(expected, fit);
        Assert.Equal(expected.Iterations, fit.Iterations);

        // Precisions in the same ratio have the same coefficients, so they need the same start.
        foreach (var weights in new[]
        {
            ObservationWeights.Precision([2d, 1]),
            ObservationWeights.Combine(ObservationWeights.Frequency(frequencies), ObservationWeights.Precision([3d, 3])),
        })
        {
            fit = Fit(spec, weights);
            Near(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
            Assert.Equal(expected.Iterations, fit.Iterations);
        }
    }

    [Fact]
    public void TheRankIsThatOfTheRepeatedRows()
    {
        // The two values of x differ by 1e-12. With 99 copies of the second, x is closer to a constant than the tolerance.
        var close = Gaussian(Line(1, 1 + 1e-12), [1, 2]);
        int[] unequal = [1, 99];
        var expected = Assert.IsType<RankDeficient>(GeneralizedLinearModel.Fit(close.SelectRows(Repeat(unequal)), Token).Value);
        var failure = Assert.IsType<ExtendedGlmResult.Failure>(Glm.Fit(GlmSpec.From(close, ObservationWeights.Frequency(unequal))));
        Assert.Equal((ExtendedGlmError.RankDeficient, "x"), (failure.Error, failure.AliasedColumn!.DisplayName));
        Assert.Equal("x", expected.AliasedColumn!.DisplayName);
        Assert.IsType<GaussianFit>(GeneralizedLinearModel.Fit(close, Token).Value);
        Assert.IsType<ExtendedGlmResult.Fitted>(Glm.Fit(GlmSpec.From(close, ObservationWeights.Frequency([1, 1]))));

        // A precision does not repeat a row, so it leaves the rank as it is.
        Assert.IsType<ExtendedGlmResult.Fitted>(Glm.Fit(GlmSpec.From(close, ObservationWeights.Precision([1d, 99]))));

        var counts = new RegressionSpec(Line(0, 1), Response.Poisson([2, 3]), Link.Log);
        var options = new CountFitOptions { RankTolerance = 0.1 };
        Assert.IsType<RankDeficient>(
            GeneralizedLinearModel.FitPoisson(counts.SelectRows(Repeat(unequal)), options, Token).Result.Value);
        failure = Assert.IsType<ExtendedGlmResult.Failure>(
            Glm.Fit(GlmSpec.From(counts, ObservationWeights.Frequency(unequal)), options, Token));
        Assert.Equal(ExtendedGlmError.RankDeficient, failure.Error);
        Assert.IsType<ExtendedGlmResult.Fitted>(
            Glm.Fit(GlmSpec.From(counts, ObservationWeights.Frequency([1, 1])), options, Token));
    }

    [Fact]
    public void AnOverflowOfAMeanNamesItsRow()
    {
        // The middle rows give a slope of 2e300. The last is far outside, and too imprecise to change that.
        var spec = Gaussian(Column(0, 1, 1, 1e10), [0, 1e300, 3e300, 0]);
        var error = Assert.Throws<OverflowException>(() => Fit(spec, ObservationWeights.Combine(
            ObservationWeights.Frequency([0, 1, 1, 1]), ObservationWeights.Precision([1, 1, 1, 1e-300]))));
        Assert.Contains("row 3", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARowWithoutObservationsCannotStopAFitByOverflow()
    {
        // Each case has a last row far outside the others. Its predictor, mean or both are too large for a double.
        int[] used = [0, 1, 2];
        static DesignMatrix Line(double last) => new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, last]).Build();
        (RegressionSpec Spec, double Mean)[] cases =
        [
            (new(Line(2000), Response.Poisson([2, 5, 9, 1]), Link.Log), double.PositiveInfinity),
            (new(Line(-1.5e308), Response.Poisson([2, 9, 90, 1]), Link.Log), 0),
            (new(Line(1.5e308), Response.Binomial([1, 6, 9, 5], 10), Link.Logit), 1),
            (new(Line(-1.5e308), Response.Binomial([1, 6, 9, 5], 10), Link.Logit), 0),
            (Gaussian(Line(1.5e308), [1, 21, 40, 7]), double.PositiveInfinity),
            (Gaussian(Line(-1.5e308), [1, 21, 40, 7]), double.NegativeInfinity),
        ];
        foreach (var (spec, mean) in cases)
        {
            var fit = Fit(spec, ObservationWeights.Frequency([3, 2, 1, 0]));
            var expected = Fit(spec.SelectRows(used), ObservationWeights.Frequency([3, 2, 1]));
            Assert.Equal(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
            Assert.Equal((expected.Covariance[0, 0], expected.Covariance[1, 1]), (fit.Covariance[0, 0], fit.Covariance[1, 1]));
            Assert.Equal((expected.Deviance, expected.LogLikelihood), (fit.Deviance, fit.LogLikelihood));
            Assert.Equal(expected.FittedValues, fit.FittedValues[..3]);
            Assert.Equal(expected.Residuals, fit.Residuals[..3]);
            Assert.Equal(mean, fit.FittedValues[3]);
            if (double.IsInfinity(mean))
            {
                Assert.Equal(-mean, fit.Residuals[3]);
            }

            // A prediction for new rows still names the row.
            var error = Assert.Throws<OverflowException>(() => fit.PredictMean(spec.Design));
            Assert.Contains("row 3", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TermsThatOverflowCanCancelInARowWithoutObservations()
    {
        // The slopes are 20 and -20. In the last row each term is beyond the range of a double, and they leave 20 × 5e306, which fits.
        var design = new DesignMatrixBuilder().Continuous("a", [1d, 0, 1, 1e308]).Continuous("b", [0d, 1, 1, 0.95e308]).Build();
        var weights = ObservationWeights.Frequency([1, 1, 1, 0]);
        Assert.Equal(1, Fit(Gaussian(design, [20, -20, 0, 0]), weights).FittedValues[3] / 20 / (1e308 - 0.95e308), 1e-14);

        // An offset can cancel a term too. The coefficient is 2.
        var one = Gaussian(Column(1, 2, 1e308), [2, 4, 0], [0, 0, -1.5e308]);
        Assert.Equal(1, Fit(one, ObservationWeights.Frequency([1, 1, 0])).FittedValues[2] / 0.5e308, 1e-14);
    }
}
