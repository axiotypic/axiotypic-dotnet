// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics;

/// <summary>Regressions whose terms are so large that rounding the coefficients could change a test.</summary>
/// <remarks>
/// The exact values come from rational arithmetic in Python on the same doubles. The solver stops when the fitted values are
/// within 1/1600 of a residual standard deviation, so an estimate may differ by 0.001 standard errors. The standard errors of
/// a trend over Unix times may differ by one part in a million, because the condition number of the design is about 10⁹.
/// </remarks>
public sealed class RegressionRoundingTests
{
    private const int Count = 40;
    private const double Origin = 1_750_000_000;

    // Three groups share a slope over 40 seconds, and the time is in Unix seconds. Without an intercept the solver cannot
    // subtract an origin, so the mean of a group is a coefficient of about -1.75e9 slopes.
    [Theory]
    [InlineData(5e3, 0.7592279515337108, 0.4517226089525241, 0.01607156918283265, 1.172618958224887, 93361979859.77403)]
    [InlineData(1e6, 0.7592279512375366, 0.4517226089238368, 0.016071569181811997, 1.172618958150418, 3734449942553946.5)]
    [InlineData(1e9, 0.7592278584590191, 0.45172268702733437, 0.016071571960609737, 1.1726191608979453, 3.7344485043217545e21)]
    [InlineData(1e14, 0.7290566004508312, 0.45071659880499243, 0.01603577694803134, 1.1700074737700845, 3.751139161031211e31)]
    public void ASteepTrendKeepsItsTests(double slope, double difference, double differenceError, double slopeError,
        double deviation, double joint)
    {
        var fit = Fit(Groups(Origin), Steep(slope), intercept: false);
        double[] weights = [-1, 1, 0, 0];
        Assert.Equal(difference, fit.EstimateLinearCombination(weights), 0.001 * differenceError);
        fit.ApplyCovarianceFactor(weights, weights);
        Relative(differenceError, TensorPrimitives.Norm<double>(weights));

        // The steepest slope has a t statistic of 6e15, so its double is up to a standard error from the exact value.
        var test = fit.GetCoefficientTest(3);
        Assert.Equal(slope, test.Estimate, 1.4 * slopeError + Math.BitIncrement(slope) - slope);
        Relative(slopeError, test.StandardError);
        Relative(slope / slopeError, test.Statistic, 1e-5);
        Relative(deviation, fit.ResidualStandardDeviation);
        Relative(joint, fit.FStatistic);
        Assert.InRange(fit.FProbability, 0, 1e-170);
    }

    [Fact]
    public void ACorrectedFitPredictsWithBothPartsOfItsWeights()
    {
        // The exact mean of the first group at second 20 is this far above 20 slopes. The coefficients are about 1e18.
        const double Expected = -0.25165765;
        double[] row = [1, 0, 0, Origin + 20];
        var fit = Fit(Groups(Origin), Steep(1e9), intercept: false);
        Assert.Equal(Expected, fit.Predict(row) - 20e9, 1e-4);
        Assert.Equal(Expected, fit.EstimateLinearCombination(row) - 20e9, 1e-4);
        for (var i = 0; i < Count; i++)
        {
            // Doubles near the largest response are 8e-6 apart.
            Assert.Equal(fit.FittedValues[i], fit.Predict(Groups(Origin).AsSpan(4 * i, 4)), 1e-5);
        }
    }

    [Fact]
    public void PredictorsThatNearlyRepeatEachOtherKeepTheirTests()
    {
        // The terms are about 1e15 times the noise, and cancel even with an intercept.
        var x = Pairs(1e-10);
        var noise = Steep(0);
        var y = noise.Select((value, i) => 1e14 * (x[2 * i + 1] - x[2 * i]) + value).ToArray();
        var fit = Fit(x, y, intercept: true);

        // The condition number of these columns is about 10¹², which allows an error of about 10⁻⁴.
        Relative(1.2601701844911843, fit.ResidualStandardDeviation);
        Relative(0.5205263790681061, fit.StandardErrors[0], 1e-3);
        Relative(6818981404.061481, fit.StandardErrors[2], 1e-3);
        Assert.Equal(-0.46982991357495596, fit.GetCoefficientTest(0).Statistic, 1e-3);
        Relative(14665.481404445982, fit.GetCoefficientTest(2).Statistic, 1e-3);
        Relative(107568322.466377, fit.FStatistic);
    }

    [Fact]
    public void ColumnsThatNearlyDependOnEachOtherHaveNoTests()
    {
        // The terms are not large here, but the standard errors depend on the small difference of two columns. For the first
        // response, the exact standard error is 0.577 and the solver finds 0.477. For the second, the exact F statistic is
        // 21.2, with a p-value of 0.045, and the solver finds 14.6 and 0.064.
        IsRefused(Fit([1, 9e14, 1, 9e14 + 1, 1, 9e14 + 2], [0, 1, 0], intercept: false), "nearly depend on each other");
        IsRefused(Fit([1, 8e14, 1, 8e14 + 1, 1, 8e14 + 2, 1, 8e14 + 3], [5, 4, 1, -3], intercept: false), "nearly depend on each other");
    }

    [Theory]
    [InlineData(200)]
    [InlineData(-200)]
    [InlineData(300)]
    [InlineData(-300)]
    public void ACorrectionHoldsForAResponseOfAnyUsualSize(int exponent)
    {
        // The second numbers have a fixed scale. Beyond 2 to the power of 256 they could be out of range, so the solver does not
        // correct such a fit, and it has no tests.
        var y = Steep(1e6).Select(value => Math.ScaleB(value, exponent)).ToArray();
        var fit = Fit(Groups(Origin), y, intercept: false);
        if (Math.Abs(exponent) > 256)
        {
            IsRefused(fit, "larger than the residuals");
            return;
        }

        var unscaled = Fit(Groups(Origin), Steep(1e6), intercept: false);
        Assert.Equal(unscaled.FStatistic, fit.FStatistic);
        Assert.Equal(unscaled.GetCoefficientTest(3).Statistic, fit.GetCoefficientTest(3).Statistic);
    }

    [Fact]
    public void PredictorsThatRepeatEachOtherTooCloselyHaveNoTests() =>
        // The rank check already rejects such columns if there are more rows.
        IsRefused(Fit(Pairs(1e-13)[..16], Steep(0)[..8], intercept: true), "nearly depend on each other");

    [Fact]
    public void ResidualsFarSmallerThanTheirTermsHaveNoTests()
    {
        // The terms of a row are about one, and the residuals of two rows are 1e-33. A compensated sum keeps about 32 digits, so
        // it can give zero for those two. The last column would then have a t statistic of 17.3 instead of 0.173.
        var d = Math.ScaleB(1, -54);
        double[] unit = [1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0];
        double[] x = [.. unit, 1, d, 1e-33, -d, 0, 1, d, -1e-33, -d, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
        var fit = Fit(x, [1, 1, 1, 1, 1, 1, 9e-35, 11e-35], intercept: false);
        IsRefused(fit, "larger than the residuals");
        Assert.Equal(1, fit.Coefficients[0]);
    }

    [Fact]
    public void AnExactFitWithoutExactCoefficientsHasNoTests()
    {
        // Every response is a third of its predictor, and no double is a third. All of the residuals are rounding.
        var fit = Fit([3, 6, 12, 21], [1, 2, 4, 7], intercept: false);
        IsRefused(fit, "almost exactly");
        Assert.Equal(1.0 / 3, fit.Coefficients[0]);
        Assert.InRange(fit.ResidualStandardDeviation, 0, 1e-15);

        // The same line with a slope that is a double has a residual of zero, and its tests have defined limits.
        var half = Fit([3, 6, 12, 21], [1.5, 3, 6, 10.5], intercept: false);
        Assert.Equal(double.PositiveInfinity, half.FStatistic);
        Assert.Equal(0, half.GetCoefficientTest(0).PValue);
    }

    [Theory]
    [InlineData(300, 39, 1.25)]
    [InlineData(1000, 37, 1.25)]
    [InlineData(5000, 33, 1.25)]
    [InlineData(5000, 33, 37.5)]
    [InlineData(100_000, 27, 37.5)]
    public void ALongColumnThatRepeatsAValueKeepsItsTests(int n, int power, double first)
    {
        // Every rounding of a repeated value goes the same way, so a plain sum over a column loses digits with each row. The
        // standard errors were wrong by up to 4.5%, and the estimates by up to 0.35 standard errors.
        var gap = Math.ScaleB(1, -power);
        double[] y = [first, .. Enumerable.Range(1, n - 1).Select(i => (double)(i / 2 % 2))];
        var fit = Fit([.. Enumerable.Range(0, n).SelectMany(i => new[] { 1, i == 0 ? 1 - gap : 1 })], y, intercept: false);

        // The first row has a value of its own, so its residual is zero. The slope is the difference from the other rows.
        var mean = y.Skip(1).Average();
        var deviation = Math.Sqrt(y.Skip(1).Sum(value => (value - mean) * (value - mean)) / (n - 2));
        var error = deviation * Math.Sqrt(1 + 1.0 / (n - 1)) / gap;
        var test = fit.GetCoefficientTest(1);

        // This is twice the part that the fit reports for the rounding of its covariance factor, which is at most 0.0021 here.
        Relative(error, test.StandardError, 4 * Math.Sqrt(n) / gap * RegressionRounding.UnitRoundoff);
        Assert.Equal((mean - first) / gap / error, test.Estimate / error, 0.002);
    }

    [Theory]
    [InlineData(103, 1.625, 41, 1.49, 0.05267037)]
    [InlineData(60, 66.10414903941756, 36, 1.25, double.NaN)]
    [InlineData(100, 51.83736937485513, 36, 1.25, double.NaN)]
    public void AShortColumnThatRepeatsAValueKeepsItsTests(int n, double value, int power, double first, double probability)
    {
        // Each product of a repeated value rounds the same way in every row, so the standard error was wrong by up to 4.6%. The
        // design is close to the limit of what a fit accepts.
        var other = value - Math.ScaleB(1, -power);
        double[] y = [first, .. Enumerable.Range(1, n - 1).Select(i => (double)(i / 2 % 2))];
        var fit = Fit([.. Enumerable.Range(0, n).SelectMany(i => new[] { value, i == 0 ? other : value })], y, intercept: false);

        // The first row has a value of its own, so its residual is zero.
        var mean = y.Skip(1).Average();
        var deviation = Math.Sqrt(y.Skip(1).Sum(value => (value - mean) * (value - mean)) / (n - 2));
        var error = deviation * Math.Sqrt(1 + 1.0 / (n - 1)) / (value - other);
        var test = fit.GetCoefficientTest(1);
        Relative(error, test.StandardError);
        Assert.Equal((mean - first) / (value - other) / error, test.Statistic, 0.006);
        if (!double.IsNaN(probability))
        {
            Assert.Equal(probability, test.PValue, 1e-3);
        }
    }

    [Theory]
    [InlineData(300, 38)]
    [InlineData(5000, 32)]
    [InlineData(100_000, 24)]
    public void PredictorsThatDifferInOneOfManyRowsKeepTheirTests(int n, int power)
    {
        // The model with the difference of the predictors in place of the second one has the same last coefficient, and its
        // columns do not nearly depend on each other.
        var expected = Fit(Rows(0), Response(), intercept: true).GetCoefficientTest(2);
        var actual = Fit(Rows(1), Response(), intercept: true).GetCoefficientTest(2);
        Relative(expected.StandardError, actual.StandardError, 8 * Math.Sqrt(n) * Math.ScaleB(1, power) * RegressionRounding.UnitRoundoff);
        Assert.Equal(expected.Statistic, actual.Statistic, 0.002 + 0.005 * Math.Abs(expected.Statistic));

        double[] Rows(double repeat) => [.. Enumerable.Range(0, n).SelectMany(i =>
        {
            var x = 1.0 + i / 3 % 2;
            return new[] { x, repeat * x - (i == 0 ? Math.ScaleB(1, -power) : 0) };
        })];

        double[] Response() => [2.25, .. Enumerable.Range(1, n - 1).Select(i => (double)(i / 2 % 2))];
    }

    private static void IsRefused(MultipleLinearRegressionResult fit, string reason)
    {
        Assert.Contains(reason, Assert.Throws<InvalidOperationException>(() => fit.GetCoefficientTest(0)).Message,
            StringComparison.Ordinal);
        var row = new double[fit.Rank];
        Assert.Throws<InvalidOperationException>(() => fit.ApplyCovarianceFactor(row, row));
        Assert.True(double.IsNaN(fit.FStatistic));
        Assert.True(double.IsNaN(fit.FProbability));

        // The estimates are still there, and an index that is out of range is still the first error.
        Assert.True(TensorPrimitives.IsFiniteAll(fit.Coefficients));
        Assert.True(double.IsFinite(fit.EstimateLinearCombination(row)));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => fit.GetCoefficientTest(fit.Rank));
    }

    private static void Relative(double expected, double actual, double tolerance = 1e-6) =>
        Assert.Equal(1, actual / expected, tolerance);

    private static double[] Steep(double slope)
    {
        var y = new double[Count];
        for (var i = 0; i < Count; i++)
        {
            y[i] = slope * i + (4 * (i * 0.7548776662466927 % 1) - 2 + 0.5 * (i % 3));
        }

        return y;
    }

    private static double[] Groups(double origin) =>
        [.. Enumerable.Range(0, Count).SelectMany(i => new[] { i % 3 == 0 ? 1.0 : 0, i % 3 == 1 ? 1 : 0, i % 3 == 2 ? 1 : 0, origin + i })];

    private static double[] Pairs(double gap) =>
        [.. Enumerable.Range(0, Count).SelectMany(i => new[] { i, i + gap * (i * 0.5698402909980532 % 1) })];

    private static MultipleLinearRegressionResult Fit(double[] x, double[] y, bool intercept) =>
        MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(x, [y.Length, x.Length / y.Length]), y, intercept);
}
