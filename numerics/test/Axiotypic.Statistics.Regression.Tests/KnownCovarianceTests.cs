// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

/// <summary>Checks <see cref="GeneralizedLeastSquares"/> with the 60-digit results in known_covariance.json, exact fractions
/// and other fits.</summary>
/// <remarks>Each tolerance was set before the first comparison.</remarks>
public sealed class KnownCovarianceTests
{
    private const string TimeStamps = "time stamps";
    private const string NearlySingular = "nearly singular";

    private static readonly JsonElement s_cases = ReferenceFile.Load("known_covariance.json").GetProperty("cases");

    // The covariance is not the same from both ends, so a factor with its triangles exchanged gives another answer.
    private static readonly double[][] s_small = [[4, 2, 0, 0], [2, 5, 2, 0], [0, 2, 2, 1], [0, 0, 1, 3]];

    // The last two cases have tests of their own, whose tolerances are in standard errors.
    public static TheoryData<string> Names => [.. s_cases.EnumerateArray().Select(item => item.GetProperty("name").GetString()!)
        .Where(name => !name.StartsWith(TimeStamps, StringComparison.Ordinal) && name != NearlySingular)];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ObservationCovariance Full(double[][] rows) =>
        ObservationCovariance.Full(new NumericMatrix<double>(rows).AsReadOnlyTensorSpan());

    private static RegressionSpec Line(double[] x, double[] y, double[]? offset = null) => new(
        new DesignMatrixBuilder().Intercept().Continuous("x", x).Build(), Response.Gaussian(y), Link.Identity,
        offset is null ? null : Offset.Fixed(offset));

    private static RegressionSpec Small() => Line([0, 1, 2, 4], [1, 4, 4, 9], [0, 1, 0, 2]);

    private static GeneralizedLeastSquaresFit Fit(RegressionSpec spec, ObservationCovariance covariance,
        CovarianceScale scale = CovarianceScale.Known) =>
        GeneralizedLeastSquares.Fit(spec, covariance, scale, Token).GetFitOrThrow();

    private static (JsonElement Reference, RegressionSpec Spec, ObservationCovariance Covariance) Read(string name)
    {
        var reference = ReferenceFile.Find(s_cases, name);
        var data = reference.GetProperty("data");
        var builder = new DesignMatrixBuilder();
        if (!data.TryGetProperty("intercept", out var intercept) || intercept.GetBoolean())
        {
            builder = builder.Intercept();
        }

        var columns = 0;
        foreach (var column in data.GetProperty("predictors").EnumerateArray())
        {
            builder = builder.Continuous($"x{++columns}", ReferenceFile.Doubles(column));
        }

        var offset = data.TryGetProperty("offset", out var shifts) ? Offset.Fixed(ReferenceFile.Doubles(shifts)) : null;
        var spec = new RegressionSpec(builder.Build(), Response.Gaussian(ReferenceFile.Doubles(data.GetProperty("response"))),
            Link.Identity, offset);
        return (reference, spec, Full([.. data.GetProperty("covariance").EnumerateArray().Select(ReferenceFile.Doubles)]));
    }

    private static void Relative(double expected, double actual, double tolerance) =>
        Assert.True(Math.Abs(actual - expected) <= tolerance * Math.Abs(expected), $"Expected {expected:R}, got {actual:R}.");

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryNumberAgreesWithMpmath(string name)
    {
        var (reference, spec, covariance) = Read(name);
        var coefficients = ReferenceFile.Doubles(reference.GetProperty("coefficients"));
        var errors = ReferenceFile.Doubles(reference.GetProperty("standardErrors"));
        var known = Fit(spec, covariance);
        var estimated = Fit(spec, covariance, CovarianceScale.Estimated);
        var hasScale = reference.GetProperty("scale").ValueKind != JsonValueKind.Null;
        var scale = hasScale ? reference.GetProperty("scale").GetDouble() : double.NaN;
        foreach (var fit in new[] { known, estimated })
        {
            Near(ReferenceFile.Doubles(reference.GetProperty("fittedValues")), fit.FittedValues);
            Near(ReferenceFile.Doubles(reference.GetProperty("residuals")), fit.Residuals);
            Near(ReferenceFile.Doubles(reference.GetProperty("whitenedResiduals")), fit.WhitenedResiduals);
            Near(reference.GetProperty("sumOfSquares").GetDouble(), fit.SumOfSquares);
            for (var j = 0; j < coefficients.Length; j++)
            {
                // Some variances are near 1e-8, so an absolute tolerance could hide an error.
                Relative(coefficients[j], fit.Coefficients[j], 1e-8);
            }
        }

        Near(reference.GetProperty("logLikelihoodKnown").GetDouble(), known.LogLikelihood);
        Assert.Equal(1, known.Scale);
        var inverse = reference.GetProperty("inverseInformation");
        for (var i = 0; i < errors.Length; i++)
        {
            Relative(errors[i], known.StandardErrors[i], 1e-8);
            for (var j = 0; j < errors.Length; j++)
            {
                var size = errors[i] * errors[j];
                Assert.Equal(inverse[i][j].GetDouble() / size, known.Covariance[i, j] / size, 1e-8);
                if (hasScale)
                {
                    Assert.Equal(inverse[i][j].GetDouble() / size, estimated.Covariance[i, j] / scale / size, 1e-8);
                }
            }

            if (hasScale)
            {
                Relative(errors[i] * Math.Sqrt(scale), estimated.StandardErrors[i], 1e-8);
            }
        }

        if (hasScale)
        {
            Relative(scale, estimated.Scale!.Value, 1e-8);
            Near(reference.GetProperty("logLikelihoodEstimated").GetDouble(), estimated.LogLikelihood);
        }
    }

    [Fact]
    public void CorrelatedErrorsChangeTheSlope()
    {
        // Worked by hand in fractions. The offset is part of the mean, so it must be whitened with the response.
        var spec = Small();
        var fit = Fit(spec, Full(s_small));
        Near([13 / 17d, 134 / 85d], fit.Coefficients.AsReadOnlySpan());
        Near(11 / 85d, fit.SumOfSquares);
        Near(36 / 17d, fit.Covariance[0, 0]);
        Near(-10 / 17d, fit.Covariance[0, 1]);
        Near(29 / 85d, fit.Covariance[1, 1]);
        Near(-(4 * Math.Log(2 * Math.PI) + Math.Log(32) + 11 / 85d) / 2, fit.LogLikelihood);
        Near([13 / 17d, 284 / 85d, 333 / 85d, 771 / 85d], fit.FittedValues);
        Assert.Equal((2, 4, 2), (fit.Rank, fit.ObservationCount, fit.DegreesOfFreedom));

        // Other standard errors for the ordinary fit do not change its slope, 51/35.
        var ordinary = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        Near(51 / 35d, ordinary.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0)).GetCoefficientTest(1).Estimate);
    }

    [Fact]
    public void AnIdentityHasTheErrorsOfAnOrdinaryFitOnlyIfTheScaleIsEstimated()
    {
        var spec = Small();
        var ordinary = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var identity = Full([[1, 0, 0, 0], [0, 1, 0, 0], [0, 0, 1, 0], [0, 0, 0, 1]]);
        foreach (var covariance in new[] { identity, ObservationCovariance.Diagonal([1, 1, 1, 1]) })
        {
            var estimated = Fit(spec, covariance, CovarianceScale.Estimated);
            Near(ordinary.Coefficients.AsReadOnlySpan(), estimated.Coefficients.AsReadOnlySpan());
            Near(ordinary.Covariance, estimated.Covariance);
            Near(ordinary.ResidualVariance, estimated.Scale!.Value);
            Near(ordinary.LogLikelihood, estimated.LogLikelihood);
            Near(ordinary.FittedValues, estimated.FittedValues);
            Near(ordinary.Residuals, estimated.WhitenedResiduals);

            // The residual variance is 3/35, so errors with a variance of 1 are much larger.
            var known = Fit(spec, covariance);
            Near(ordinary.Coefficients.AsReadOnlySpan(), known.Coefficients.AsReadOnlySpan());
            Near(ordinary.Covariance, known.Covariance, 35 / 3d);
        }
    }

    [Fact]
    public void IndependentErrorsAgreeWithPrecisions()
    {
        var spec = Small();
        double[] variances = [4, 0.5, 2, 9];
        var weights = ObservationWeights.Precision([.. variances.Select(variance => 1 / variance)]);
        var expected = Glm.Fit(GlmSpec.From(spec, weights)).GetFitOrThrow();
        var matrix = Full([[4, 0, 0, 0], [0, 0.5, 0, 0], [0, 0, 2, 0], [0, 0, 0, 9]]);
        foreach (var covariance in new[] { matrix, ObservationCovariance.Diagonal(variances) })
        {
            var fit = Fit(spec, covariance, CovarianceScale.Estimated);
            Near(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
            Near(expected.Covariance, fit.Covariance);
            Near(expected.Deviance, fit.SumOfSquares);
            Near(expected.Dispersion!.Value, fit.Scale!.Value);
            Near(expected.LogLikelihood!.Value, fit.LogLikelihood);
            Near(expected.Residuals, fit.Residuals);

            // Weights leave the scale open. If it is known, the covariance does not have the dispersion as a factor.
            Near(expected.Covariance, Fit(spec, covariance).Covariance, 1 / expected.Dispersion.Value);
        }
    }

    [Fact]
    public void ACommonFactorChangesTheErrorsOnlyIfTheScaleIsKnown()
    {
        var spec = Small();
        double[][] larger = [.. s_small.Select(row => Array.ConvertAll(row, value => 7 * value))];
        var (known, estimated) = (Fit(spec, Full(s_small)), Fit(spec, Full(s_small), CovarianceScale.Estimated));
        var (knownLarger, estimatedLarger) = (Fit(spec, Full(larger)), Fit(spec, Full(larger), CovarianceScale.Estimated));
        Near(known.Covariance, knownLarger.Covariance, 7);
        Near(estimated.Covariance, estimatedLarger.Covariance);
        Near(known.Coefficients.AsReadOnlySpan(), knownLarger.Coefficients.AsReadOnlySpan());
        Near(known.SumOfSquares / 7, knownLarger.SumOfSquares);
        Near(estimated.Scale!.Value / 7, estimatedLarger.Scale!.Value);
        Near(estimated.LogLikelihood, estimatedLarger.LogLikelihood);
        Near(11 / 170d, estimated.Scale.Value);
        Assert.Equal((CovarianceScale.Known, CovarianceScale.Estimated), (known.CovarianceScale, estimated.CovarianceScale));
    }

    [Fact]
    public void TimeStampsKeepTheirDigits()
    {
        // The times are near 1.7e9 and the errors near 1e-6. Allow 1e-10 standard errors in a coefficient, and a share of 1e-10
        // in a standard error and in what a second predictor takes off the sum of squares.
        var (reference, spec, covariance) = Read(TimeStamps);
        var (smaller, reduced, _) = Read("time stamps without the second predictor");
        foreach (var (expected, model) in new[] { (reference, spec), (smaller, reduced) })
        {
            var fit = Fit(model, covariance);
            var coefficients = ReferenceFile.Doubles(expected.GetProperty("coefficients"));
            var errors = ReferenceFile.Doubles(expected.GetProperty("standardErrors"));
            for (var j = 0; j < errors.Length; j++)
            {
                Assert.InRange(Math.Abs(fit.Coefficients[j] - coefficients[j]) / errors[j], 0, 1e-10);
                Relative(errors[j], fit.StandardErrors[j], 1e-10);
            }

            Relative(expected.GetProperty("sumOfSquares").GetDouble(), fit.SumOfSquares, 1e-10);
        }

        var drop = smaller.GetProperty("sumOfSquares").GetDouble() - reference.GetProperty("sumOfSquares").GetDouble();
        var (full, small) = (Fit(spec, covariance), Fit(reduced, covariance));
        Relative(drop, small.SumOfSquares - full.SumOfSquares, 1e-10);

        // The change of the whitened residuals is orthogonal to those of the larger model.
        var change = 0.0;
        for (var i = 0; i < full.ObservationCount; i++)
        {
            change += Math.Pow(small.WhitenedResiduals[i] - full.WhitenedResiduals[i], 2);
        }

        Relative(drop, change, 1e-10);
    }

    [Fact]
    public void ACovarianceJustAboveTheLimitGivesAUsefulFit()
    {
        // Allow a thousandth of a standard error. A test elsewhere in this library allows a hundredth.
        var (reference, spec, covariance) = Read(NearlySingular);
        Assert.InRange(reference.GetProperty("reciprocalCondition").GetDouble(), 1e-10, 3e-10);
        var fit = Fit(spec, covariance);
        var coefficients = ReferenceFile.Doubles(reference.GetProperty("coefficients"));
        var errors = ReferenceFile.Doubles(reference.GetProperty("standardErrors"));
        for (var j = 0; j < errors.Length; j++)
        {
            Assert.InRange(Math.Abs(fit.Coefficients[j] - coefficients[j]) / errors[j], 0, 1e-3);
            Relative(errors[j], fit.StandardErrors[j], 1e-3);
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1e-6, 1e8)]
    [InlineData(1e150, 1e-150)]
    public void TheLimitDoesNotDependOnUnits(double first, double second)
    {
        // For two errors with the correlation 1 - d, the reciprocal condition number is d / (2 - d), or about d / 2.
        Assert.Equal(2, Create(2.4e-10).RowCount);
        var error = Assert.Throws<ArgumentException>("matrix", () => Create(1.6e-10));
        Assert.Contains("too close to a singular one", error.Message, StringComparison.Ordinal);

        ObservationCovariance Create(double d)
        {
            var product = first * second * (1 - d);
            return Full([[first * first, product], [product, second * second]]);
        }
    }

    [Fact]
    public void ACurveThatIsTooSmoothIsRefused()
    {
        // The reciprocal condition number is 6.6e-11. The reference case has a width of 80 in place of 90.
        double[][] rows = [.. Enumerable.Range(0, 12).Select(i =>
            Enumerable.Range(0, 12).Select(j => 1 / (1 + (i - j) * (i - j) / 90d)).ToArray())];
        Assert.Throws<ArgumentException>("matrix", () => Full(rows));
    }

    public static TheoryData<string, double[][]> InvalidMatrices => new()
    {
        { "symmetric", [[2, 1], [1.0000000000000002, 2]] },
        { "positive definite", [[1, 2], [2, 1]] },
        { "positive definite", [[1, 1], [1, 1]] },
        { "positive definite", [[1, 1e300], [1e300, 1]] },
        { "variance of observation 1", [[1, 0], [0, 0]] },
        { "variance of observation 0", [[-1, 0], [0, 1]] },
        { "finite", [[1, double.NaN], [double.NaN, 1]] },
        { "finite", [[double.PositiveInfinity, 0], [0, 1]] },
        { "square", [[1, 0]] },
    };

    [Theory]
    [MemberData(nameof(InvalidMatrices))]
    public void AnInvalidMatrixIsRefused(string reason, double[][] rows)
    {
        var error = Assert.ThrowsAny<ArgumentException>(() => Full(rows));
        Assert.Equal("matrix", error.ParamName);
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData]
    [InlineData(1d, 0d)]
    [InlineData(1d, -2d)]
    [InlineData(1d, double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AnInvalidVarianceIsRefused(params double[] variances) =>
        Assert.Throws<ArgumentException>(nameof(variances), () => ObservationCovariance.Diagonal(variances));

    [Fact]
    public void OneTriangleIsEnough()
    {
        double[][] lower = [.. s_small.Select((row, i) => row.Select((value, j) => j > i ? double.NaN : value).ToArray())];
        double[][] upper = [.. s_small.Select((row, i) => row.Select((value, j) => j < i ? double.NaN : value).ToArray())];
        foreach (var (rows, triangle) in new[] { (lower, Triangle.Lower), (upper, Triangle.Upper) })
        {
            var matrix = new NumericMatrix<double>(rows);
            var covariance = ObservationCovariance.Full(matrix.AsReadOnlyTensorSpan(), triangle);
            Near(134 / 85d, Fit(Small(), covariance).Coefficients[1]);
            Assert.Throws<ArgumentOutOfRangeException>("triangle",
                () => ObservationCovariance.Full(matrix.AsReadOnlyTensorSpan(), (Triangle)2));
        }
    }

    [Fact]
    public void TheCovarianceIsACopy()
    {
        var matrix = new NumericMatrix<double>(s_small);
        double[] variances = [1, 2, 3, 4];
        var covariance = ObservationCovariance.Full(matrix.AsReadOnlyTensorSpan());
        var diagonal = ObservationCovariance.Diagonal(variances);
        var expected = Fit(Small(), diagonal).Coefficients[1];
        matrix[0, 0] = 100;
        variances[0] = 100;
        Near(134 / 85d, Fit(Small(), covariance).Coefficients[1]);
        Assert.Equal(expected, Fit(Small(), diagonal).Coefficients[1]);
    }

    [Fact]
    public void RowsAreMatchedByPositionOnly()
    {
        var spec = Small();
        int[] order = [2, 0, 3, 1];
        double[][] moved = [.. order.Select(i => order.Select(j => s_small[i][j]).ToArray())];

        // The same change of order in both changes nothing.
        var expected = Fit(spec, Full(s_small));
        var fit = Fit(spec.SelectRows(order), Full(moved));
        Near(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Near(expected.Covariance, fit.Covariance);
        Near(expected.SumOfSquares, fit.SumOfSquares);
        Near(expected.LogLikelihood, fit.LogLikelihood);
        for (var i = 0; i < order.Length; i++)
        {
            Near(expected.Residuals[order[i]], fit.Residuals[i]);
        }

        // Moving only the covariance gives another slope and no error, as the documentation warns.
        Assert.Equal(1.46134, Fit(spec, Full(moved)).Coefficients[1], 1e-5);
    }

    [Fact]
    public void AFitWithoutFreedomNeedsAKnownScale()
    {
        var spec = Line([0, 1], [1, 3]);
        var covariance = Full([[4, 2], [2, 5]]);
        var known = Fit(spec, covariance);

        // The intercept is the first error and the slope is the difference between the two.
        Near(new ReadOnlyTensorSpan<double>([4, -2, -2, 5], [2, 2]), known.Covariance);
        Near([2, Math.Sqrt(5)], known.StandardErrors);
        Near(-(2 * Math.Log(2 * Math.PI) + Math.Log(16)) / 2, known.LogLikelihood);
        var estimated = Fit(spec, covariance, CovarianceScale.Estimated);
        Near([1, 2], estimated.Coefficients.AsReadOnlySpan());
        Assert.Null(estimated.Scale);
        Assert.Equal(double.PositiveInfinity, estimated.LogLikelihood);
        Assert.Throws<InvalidOperationException>(() => estimated.StandardErrors.Length);
        Assert.Throws<InvalidOperationException>(() => estimated.Covariance.Rank);
    }

    [Theory]
    [InlineData(-450, 0)]
    [InlineData(450, 0)]
    [InlineData(450, -300)]
    [InlineData(0, 450)]
    public void VeryLargeAndSmallUnitsChangeNothing(int response, int predictor)
    {
        // Multiplying by a power of two is exact, so every digit must stay.
        double[] Scale(double[] values, int exponent) => Array.ConvertAll(values, value => Math.ScaleB(value, exponent));
        var expected = Fit(Small(), Full(s_small));
        var spec = Line(Scale([0, 1, 2, 4], predictor), Scale([1, 4, 4, 9], response), Scale([0, 1, 0, 2], response));
        var fit = Fit(spec, Full([.. s_small.Select(row => Scale(row, 2 * response))]));
        Assert.Equal(Math.ScaleB(expected.Coefficients[0], response), fit.Coefficients[0]);
        Assert.Equal(Math.ScaleB(expected.Coefficients[1], response - predictor), fit.Coefficients[1]);
        Assert.Equal(Math.ScaleB(expected.StandardErrors[1], response - predictor), fit.StandardErrors[1]);
        Assert.Equal(expected.SumOfSquares, fit.SumOfSquares);
        Assert.Equal<double>(expected.WhitenedResiduals.ToArray(), fit.WhitenedResiduals.ToArray());
        Near(expected.LogLikelihood - 4 * response * Math.Log(2), fit.LogLikelihood);
    }

    [Fact]
    public void AnExactLineIsFound()
    {
        var fit = Fit(Line([0, 1, 2, 4], [1, 3, 5, 9]), Full(s_small));
        Near([1, 2], fit.Coefficients.AsReadOnlySpan());
        Assert.InRange(fit.SumOfSquares, 0, 1e-24);
        Near(Math.Sqrt(29 / 85d), fit.StandardErrors[1]);
    }

    [Fact]
    public void ManyCorrelatedRowsAgreeWithDifferences()
    {
        // If the correlation is 0.75 between neighbors and falls by that factor for each further row, subtracting 0.75 times the
        // row before leaves independent errors with a variance of 1 - 0.75². So ordinary least squares on the differences is
        // an independent check, and it needs no factor of the matrix.
        const int Rows = 600;
        const double Correlation = 0.75;
        var root = Math.Sqrt(1 - Correlation * Correlation);
        double[] x = [.. Enumerable.Range(0, Rows).Select(i => Math.Sin(i * i))];
        double[] y = [.. Enumerable.Range(0, Rows).Select(i => 3 - 2 * x[i] + Math.Cos(0.1 * i))];
        double[] Difference(double[] values) =>
            [.. values.Select((value, i) => i == 0 ? value : (value - Correlation * values[i - 1]) / root)];
        var design = new DesignMatrixBuilder().Continuous("ones", Difference([.. Enumerable.Repeat(1d, Rows)]))
            .Continuous("x", Difference(x)).Build();
        var expected = GeneralizedLinearModel.FitGaussian(
            new RegressionSpec(design, Response.Gaussian(Difference(y)), Link.Identity)).GetFitOrThrow();
        double[][] rows = [.. Enumerable.Range(0, Rows).Select(i =>
            Enumerable.Range(0, Rows).Select(j => Math.Pow(Correlation, Math.Abs(i - j))).ToArray())];
        var fit = Fit(Line(x, y), Full(rows), CovarianceScale.Estimated);
        Near(expected.Coefficients.AsReadOnlySpan(), fit.Coefficients.AsReadOnlySpan());
        Near(expected.Covariance, fit.Covariance);
        Near(expected.ResidualVariance, fit.Scale!.Value);
        Near(expected.Residuals, fit.WhitenedResiduals);

        // The determinant of the correlations is (1 - 0.75²) to the power of one less than the number of rows.
        Near(expected.LogLikelihood - (Rows - 1) * Math.Log(root), fit.LogLikelihood);
    }

    [Theory]
    [InlineData(5, 4, 9)]
    [InlineData(7, 1, 1)]
    public void AnExactFitHasNoResiduals(double last, double second, double third)
    {
        // The last line has a slope that no double equals, so the rounded line misses the points by a little.
        CheckExact([0, 1, last], [1, 2, last + 1], [0, 0, 0], [1, 1]);
        CheckExact([0, 3, last], [1, 4, last + 1], [0, 0, 0], [1, 1]);
        CheckExact([0, 3, last], [1.5, 3, last + 4], [0.5, -1, 3], [1, 1]);
        CheckExact([0, 3, 3 * last], [0, 1, last], [0, 0, 0], [0, 1 / 3d]);

        void CheckExact(double[] x, double[] y, double[] offset, double[] line)
        {
            foreach (var (spec, covariance, _) in Arrange([Ones(3), x], y, [1, second, third], offset))
            {
                foreach (var scale in Enum.GetValues<CovarianceScale>())
                {
                    var fit = Fit(spec, covariance, scale);
                    Near(line, fit.Coefficients.AsReadOnlySpan());
                    Assert.Equal(0, fit.SumOfSquares);
                    Assert.Equal<double>([0, 0, 0], fit.Residuals.ToArray());
                    Assert.Equal<double>([0, 0, 0], fit.WhitenedResiduals.ToArray());
                    Assert.Equal(scale == CovarianceScale.Estimated, double.IsPositiveInfinity(fit.LogLikelihood));
                    Assert.Equal(scale == CovarianceScale.Estimated ? 0 : 1, fit.Scale);
                }
            }
        }
    }

    [Fact]
    public void AColumnWithValuesOfVeryDifferentSizeGivesNoWrongEstimate()
    {
        // The second column is minus the response, so the coefficients are 0 and -1. The rounding of one row hides the first
        // coefficient unless zero is tried.
        double[] x = [-3.2e66, -2.2e82, 1.2e55];
        foreach (var (spec, covariance, _) in Arrange([[1, 1.75, 0], x], [3.2e66, 2.2e82, -1.2e55], [1, 4, 9]))
        {
            Assert.Equal<double>([0, -1], Fit(spec, covariance).Coefficients.AsReadOnlySpan().ToArray());
        }

        // Here the first coefficient is 1/3, which cannot be found next to a response of 1e82.
        foreach (var (spec, covariance, _) in Arrange([[3, 3, 0], x], [3.2e66, 2.2e82, 1], [1, 4, 9]))
        {
            Assert.IsType<NotConverged>(GeneralizedLeastSquares.Fit(spec, covariance, CovarianceScale.Known, Token).Value);
        }
    }

    [Fact]
    public void AnExactFitWithNearlyRepeatedColumnsHasNoResiduals()
    {
        // The columns differ by about 1e-10 and the response is their sum. Their coefficients lose ten digits in the solver, so
        // only the whole numbers 0, 1 and 1 show that the fit is exact.
        double[] x = [0, 1, 2, 5];
        double[] z = [.. x.Select((value, i) => value + Math.ScaleB(new double[] { 1, 0, 3, 1 }[i], -33))];
        double[] y = [.. x.Select((value, i) => value + z[i])];
        foreach (var (spec, covariance, _) in Arrange([Ones(4), x, z], y, [1, 4, 9, 2]))
        {
            var fit = Fit(spec, covariance);
            Assert.Equal<double>([0, 1, 1], fit.Coefficients.AsReadOnlySpan().ToArray());
            Assert.Equal(0, fit.SumOfSquares);
        }
    }

    [Fact]
    public void ASmallResidualIsNotTakenForRounding()
    {
        // The last response is one rounding step above the line. The residuals are 1/6, -1/3 and 1/6 of that step.
        var step = Math.BitIncrement(3d) - 3;
        foreach (var (spec, covariance, _) in Arrange([Ones(3), [0, 1, 2]], [1, 2, 3 + step], [1, 1, 1]))
        {
            Relative(step * step / 6, Fit(spec, covariance, CovarianceScale.Estimated).SumOfSquares, 1e-10);
        }
    }

    [Fact]
    public void ARowThatAloneSeparatesTwoColumnsKeepsItsDigits()
    {
        // The other two rows are far more precise and say nothing about the difference between the columns. So the second
        // coefficient is y[0] / 1e-11, with a standard error of 1e11, and the two coefficients add up to the mean of the
        // others, which is zero.
        foreach (var (spec, covariance, _) in Arrange([[0, 1, 1], [1e-11, 1, 1]], [0, 1e-4, -1e-4], [1, 1e-8, 1e-8]))
        {
            var fit = Fit(spec, covariance);
            Relative(1 / 1e-11, fit.StandardErrors[0], 1e-10);
            Relative(1 / 1e-11, fit.StandardErrors[1], 1e-10);
            Assert.InRange(Math.Abs(fit.Coefficients[0]) / 1e11, 0, 1e-10);
            Assert.InRange(Math.Abs(fit.Coefficients[1]) / 1e11, 0, 1e-10);
            Near(2, fit.SumOfSquares);
        }
    }

    [Fact]
    public void ALargeResidualDoesNotMoveTheEstimates()
    {
        // The two rows at 1 miss their mean by 5e17 standard deviations. The line still goes through 0 and that mean.
        foreach (var (spec, covariance, _) in Arrange([Ones(3), [0, 1, 1]], [0, 1, 2], [1, 1e-36, 1e-36]))
        {
            foreach (var scale in Enum.GetValues<CovarianceScale>())
            {
                var fit = Fit(spec, covariance, scale);
                Near([0, 1.5], fit.Coefficients.AsReadOnlySpan());
                Relative(5e35, fit.SumOfSquares, 1e-10);
            }

            Near([1, 1], Fit(spec, covariance).StandardErrors);
        }
    }

    [Fact]
    public void ASmallResponseCountsIfItIsPrecise()
    {
        // The rows are 1e330 apart, but each response less its offset is 1e30 or 1 standard deviations. Only the first has a predictor.
        foreach (var (spec, covariance, order) in Arrange([[1, 0]], [1e180, 2e-150], [1e300, 1e-300],
            [0, 1e-150]))
        {
            var fit = Fit(spec, covariance, CovarianceScale.Estimated);
            Relative(1e180, fit.Coefficients[0], 1e-10);
            Relative(1e150, fit.StandardErrors[0], 1e-10);
            Near(1, fit.SumOfSquares);
            Near(1, fit.Scale!.Value);
            Relative(1e-150, fit.Residuals[Array.IndexOf(order, 1)], 1e-10);
            Near(1, fit.WhitenedResiduals[Array.IndexOf(order, 1)]);
        }
    }

    [Fact]
    public void ASmallPredictorCountsIfItsRowIsPrecise()
    {
        // In standard deviations, the rows are x = 1, y = 1 and x = 1, y = 3. So the slope is 2 and the sum of squares is 2.
        foreach (var (spec, covariance, _) in Arrange([[1e150, 1e-160]], [1e150, 3e-160], [1e300, 1e-320]))
        {
            // The last variance is so small that it has only a few digits.
            var fit = Fit(spec, covariance);
            Assert.Equal(2, fit.Coefficients[0], 1e-3);
            Assert.Equal(2, fit.SumOfSquares, 1e-3);
        }
    }

    private static double[] Ones(int count) => [.. Enumerable.Repeat(1d, count)];

    // Gives the same data in every order of the rows, with the variances as a list and as a matrix.
    private static IEnumerable<(RegressionSpec Spec, ObservationCovariance Covariance, int[] Order)> Arrange(
        double[][] columns, double[] response, double[] variances, double[]? offset = null)
    {
        foreach (var order in Permute([.. Enumerable.Range(0, response.Length)]))
        {
            double[] Pick(double[] values) => [.. order.Select(i => values[i])];
            var hasIntercept = columns[0].AsSpan().IndexOfAnyExcept(1) < 0;
            var builder = hasIntercept ? new DesignMatrixBuilder().Intercept() : new DesignMatrixBuilder();
            for (var j = hasIntercept ? 1 : 0; j < columns.Length; j++)
            {
                builder = builder.Continuous($"x{j}", Pick(columns[j]));
            }

            var spec = new RegressionSpec(builder.Build(), Response.Gaussian(Pick(response)), Link.Identity,
                offset is null ? null : Offset.Fixed(Pick(offset)));
            var picked = Pick(variances);
            yield return (spec, ObservationCovariance.Diagonal(picked), order);
            yield return (spec, Full([.. picked.Select((v, i) => picked.Select((_, j) => i == j ? v : 0).ToArray())]), order);
        }
    }

    private static IEnumerable<int[]> Permute(int[] items) => items.Length < 2 ? [items]
        : items.SelectMany((item, i) => Permute([.. items[..i], .. items[(i + 1)..]]).Select(rest => (int[])[item, .. rest]));

    [Fact]
    public void ProblemsWithTheDataGiveAReason()
    {
        var covariance = Full(s_small);
        FitResult<GeneralizedLeastSquaresFit> Run(RegressionSpec spec) =>
            GeneralizedLeastSquares.Fit(spec, covariance, CovarianceScale.Known, Token);

        var missing = Assert.IsType<MissingData>(Run(Line([0, 1, 2, 4], [1, double.NaN, 4, 9])).Value);
        Assert.Equal(1, Assert.Single(missing.Observations).Row);

        var repeated = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1, 2, 4]).Continuous("twice", [0d, 2, 4, 8]);
        var aliased = Assert.IsType<RankDeficient>(
            Run(new RegressionSpec(repeated.Build(), Response.Gaussian([1d, 4, 4, 9]), Link.Identity)).Value);
        Assert.Equal("twice", aliased.AliasedColumn!.DisplayName);

        var wide = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 1]).Continuous("z", [0d, 3]).Build();
        var result = GeneralizedLeastSquares.Fit(new RegressionSpec(wide, Response.Gaussian([1d, 4]), Link.Identity),
            ObservationCovariance.Diagonal([1, 1]), CovarianceScale.Known, Token);
        Assert.IsType<RankDeficient>(result.Value);
    }

    [Fact]
    public void MistakesInTheArgumentsThrow()
    {
        var spec = Small();
        var covariance = Full(s_small);
        var shorter = ObservationCovariance.Diagonal([1, 1, 1]);
        Assert.Throws<ArgumentException>("covariance", () => Fit(spec, shorter));
        Assert.Throws<ArgumentNullException>("covariance", () => Fit(spec, null!));
        Assert.Throws<ArgumentNullException>("spec", () => Fit(null!, covariance));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => Fit(spec, covariance, (CovarianceScale)2));
        var counts = new RegressionSpec(spec.Design, Response.Poisson([1, 2, 3, 4]), Link.Log);
        Assert.Throws<ArgumentException>("spec", () => Fit(counts, covariance));
        var groups = GroupIndex.Create(Series.Create(["a", "a", "b", "b"], name: "g"), ["a", "b"]);
        var varying = spec.WithVarying(groups, new DesignMatrixBuilder(4).Intercept().Build());
        Assert.Throws<ArgumentException>("spec", () => Fit(varying, covariance));
        Assert.Throws<OperationCanceledException>(() =>
            GeneralizedLeastSquares.Fit(spec, covariance, CovarianceScale.Known, new CancellationToken(canceled: true)));
    }
}
