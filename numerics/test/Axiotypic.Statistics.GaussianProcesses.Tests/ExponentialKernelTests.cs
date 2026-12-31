// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.GaussianProcesses;

public sealed class ExponentialKernelTests
{
    // Expected covariances come from the formulas, worked out to 60 digits outside .NET.
    [Theory]
    [InlineData(2, 3, 3, 0.735758882342884643191)]
    [InlineData(3, 2, 3, 0.6693904804452894868)]
    [InlineData(1.47, 1.9115, 0.5, 1.13166242165385463689)]
    [InlineData(1.47, 1.9115, 5, 0.107476356523646884365)]
    public void BothKernelsGiveTheCovarianceForTheNamedParameters(double variance, double lengthScale, double distance,
        double expected)
    {
        var kernel = Kernels.Exponential(variance: variance, lengthScale: lengthScale);
        var stationary = new StationaryCovariance(lengthScale: lengthScale, variance: variance,
            GaussianProcessKernel.Exponential);
        double[] inputs = [0, distance];
        var matrix = new double[4];
        var filled = new double[4];
        var diagonal = new double[2];
        kernel.Symmetric(new(inputs, [2, 1]), matrix);
        kernel.Diagonal(new(inputs, [2, 1]), diagonal);
        stationary.Fill(inputs, new TensorSpan<double>(filled, [2, 2]));

        Assert.Equal<double[]>([variance, variance], [matrix[0], matrix[3]]);
        Assert.Equal<double[]>([variance, variance], diagonal);
        Assert.Equal(expected, matrix[1], 1e-15);
        Assert.Equal(matrix[1], matrix[2]);
        Assert.Equal(matrix, filled);
        Assert.Equal(expected, stationary.Evaluate(distance, 0), 1e-15);
    }

    [Fact]
    public void ThePositionalParametersKeepTheirPublishedOrders()
    {
        var kernel = Kernels.Exponential(2, 3);
        var stationary = new StationaryCovariance(3, 2, GaussianProcessKernel.Exponential);
        var result = new double[1];
        kernel.Cross(new([0], [1, 1]), new([3], [1, 1]), result);

        Assert.Equal(2 * Math.Exp(-1), result[0]);
        Assert.Equal(result[0], stationary.Evaluate(0, 3));
        Assert.Equal((3, 2), (stationary.LengthScale, stationary.Variance));
    }

    [Fact]
    public void ZeroVarianceGivesNoCovarianceAndAnInvalidParameterIsNamed()
    {
        double[] matrix = [1, 1, 1, 1];
        Kernels.Exponential(variance: 0, lengthScale: 3).Symmetric(new([0, 3], [2, 1]), matrix);
        Assert.Equal<double[]>([0, 0, 0, 0], matrix);

        foreach (var invalid in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("variance", () => Kernels.Exponential(invalid, 1));
            Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Kernels.Exponential(1, invalid));
        }

        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Kernels.Exponential(1, 0));
    }

    [Fact]
    public void RepeatedRowsHaveTheSameCovariances()
    {
        // The second and the last row are equal.
        double[] values = [0, 3, 4, 0, 4, 3, 4, 0];
        var rows = new ReadOnlyTensorSpan<double>(values, [4, 2]);
        var matrix = new double[16];
        Kernels.Exponential(variance: 1.47, lengthScale: 1.9115).Symmetric(rows, matrix);

        Assert.Equal(matrix[4..8], matrix[12..16]);
        Assert.Equal(1.47, matrix[7]);
        Assert.Equal(0.107476356523646884365, matrix[1], 1e-15);
    }

    [Fact]
    public void TheOrderOfTheFeaturesDoesNotMatter()
    {
        double[] x = [1e8, -0.3, 1e-9, 2, 0.7];
        double[] y = [1e8 + 1, 0.4, -1e-9, 1.5, 0.7];
        int[][] orders = [[1, 2, 3, 4, 0], [4, 3, 2, 1, 0], [2, 0, 4, 1, 3]];
        var kernel = Kernels.Exponential(variance: 2.5, lengthScale: 0.8);
        var expected = kernel.Evaluate(x, y);
        var exact = kernel.ExactCovariance(x, y).GetSum();
        Assert.Equal(expected, exact, 1e-15);

        foreach (var order in orders)
        {
            double[] first = [.. order.Select(j => x[j])];
            double[] second = [.. order.Select(j => y[j])];
            Assert.Equal(expected, kernel.Evaluate(first, second), 1e-15);
            Assert.Equal(exact, kernel.ExactCovariance(first, second).GetSum());
        }
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e200)]
    [InlineData(double.MaxValue)]
    public void TheScaledDistanceFitsWhenTheFeaturesAreExtreme(double scale)
    {
        // Without scaling first, the difference overflows for the largest scale. Its square overflows or rounds to zero
        // for the others.
        var rows = new ReadOnlyTensorSpan<double>([-scale, 0, scale, 0], [2, 2]);
        var matrix = new double[4];
        Kernels.Exponential(variance: 3, lengthScale: scale).Symmetric(rows, matrix);
        Assert.Equal(3 * Math.Exp(-2), matrix[1], 1e-15);
        Assert.Equal<double[]>([3, 3], [matrix[0], matrix[3]]);
    }

    [Fact]
    public void ASmallVarianceScalesTheExponentialBeforeRounding()
    {
        // Both exponents give about 1.2 units of 2^-1074. Half that rounds up to one unit.
        var result = new double[1];
        Kernels.Exponential(0.5, 1).Cross(new([0], [1, 1]), new([744.25], [1, 1]), result);
        Assert.Equal(double.Epsilon, result[0]);
        Kernels.SquaredExponential(0.5, 1).Cross(new([0], [1, 1]), new([38.58], [1, 1]), result);
        Assert.Equal(double.Epsilon, result[0]);
    }

    [Fact]
    public void AVeryLongOrShortRangeGivesFullOrNoCorrelation()
    {
        double[] inputs = [0, 1];
        var matrix = new double[4];
        Kernels.Exponential(variance: 3, lengthScale: 1e300).Symmetric(new(inputs, [2, 1]), matrix);
        Assert.All(matrix, value => Assert.Equal(3, value));
        Kernels.Exponential(variance: 3, lengthScale: 1e-300).Symmetric(new(inputs, [2, 1]), matrix);
        Assert.Equal<double[]>([3, 0, 0, 3], matrix);

        // Doubles cannot show how far a correlation of a very long range is below 1. The exact covariance can.
        var kernel = Kernels.Exponential(variance: Math.ScaleB(1, 900), lengthScale: Math.ScaleB(1, 900));
        var difference = kernel.ExactCovariance([0], [1]);
        difference.AddProduct(-1, Math.ScaleB(1, 900));
        Assert.Equal(-1, difference.GetSum());
    }

    [Theory]
    [InlineData(1e300, 900, 1.36447721236568283334e-91)]
    [InlineData(1e308, 1000, 5.07595889754945682102e-127)]
    // Here the exponential alone is not zero, but has lost many of its digits.
    [InlineData(1e308, 744.25, 5.9749165432958853421e-16)]
    public void ALargeVarianceKeepsTheCovarianceOfDistantRows(double variance, double scaledDistance, double expected)
    {
        // Rounding an exponent of up to about 1,000 can change its exponential by a few parts in 10^13.
        const double Tolerance = 1e-12;
        const double LengthScale = 0.25;
        var kernel = Kernels.Exponential(variance, LengthScale);
        var rows = new ReadOnlyTensorSpan<double>([0, scaledDistance * LengthScale], [2, 1]);
        var matrix = new double[4];
        kernel.Symmetric(rows, matrix);
        Assert.InRange(matrix[1] / expected, 1 - Tolerance, 1 + Tolerance);
        Assert.Equal(expected, kernel.ExactCovariance(rows, 0, rows, 1).GetSum());
    }

    [Theory]
    [InlineData(1, 60, 60, 0.36787944117144232176)]
    [InlineData(2, 500, 500, 0.13533528323661269189)]
    [InlineData(2, 1074, 1023, 6.0100938997381755111e-17)]
    [InlineData(700, 980, 980, 9.8596765437597708567e-305)]
    [InlineData(745, 200, 600, 7.2880148296796569193e-204)]
    public void ADifferenceTooSmallForADoubleSurvives(int query, int shift, int power, double expected)
    {
        // High-precision reference for 2^power (exp(δ - q) - exp(-q)) with δ = 2^-shift. Both distances round to q.
        var kernel = Kernels.Exponential(Math.ScaleB(1, power), 1);
        var difference = kernel.ExactCovariance([query], [Math.ScaleB(1, -shift)]);
        var other = kernel.ExactCovariance([query], [0]);
        Assert.Equal(difference.GetSum(), other.GetSum());
        other.Multiply(-1);
        difference.Add(other);
        Assert.Equal(expected, difference.GetSum());
    }

    [Theory]
    [InlineData(2, 600, 1200, -0.033833820809153172973)]
    [InlineData(3, 40, 80, -0.0082978447279773238299)]
    public void ADisplacementInAnOrthogonalFeatureSurvives(int query, int shift, int weightPower, double expected)
    {
        // Moving a point by δ = 2^-shift in a second feature changes the distance q by about δ² / (2q). High-precision
        // reference for 2^weightPower (exp(-√(q² + δ²)) - exp(-q)).
        var kernel = Kernels.Exponential(1, 1);
        var difference = kernel.ExactCovariance([query, 0], [0, Math.ScaleB(1, -shift)], weightPower);
        var other = kernel.ExactCovariance([query, 0], [0, 0], weightPower);
        other.Multiply(-1);
        difference.Add(other);
        difference.Multiply(1, weightPower);
        Assert.Equal(expected, difference.GetSum());
    }

    [Fact]
    public void TheCovarianceHasACuspWhereInputsCoincide()
    {
        // The slope is -variance / lengthScale on one side and its opposite on the other. The step is 2^-20 length
        // scales, and the slope then differs from its limit by about half of that.
        const double Variance = 3;
        const double LengthScale = 0.5;
        var step = Math.ScaleB(LengthScale, -20);
        var stationary = new StationaryCovariance(LengthScale, Variance, GaussianProcessKernel.Exponential);
        Assert.Equal(-Variance / LengthScale, (stationary.Evaluate(1, 1 + step) - Variance) / step, 1e-5);
        Assert.Equal(Variance / LengthScale, (Variance - stationary.Evaluate(1, 1 - step)) / step, 1e-5);

        // A squared exponential is flat there.
        var smooth = new StationaryCovariance(LengthScale, Variance);
        Assert.Equal(0, (smooth.Evaluate(1, 1 + step) - Variance) / step, 1e-5);
    }

    [Theory]
    [InlineData(GaussianProcessKernel.SquaredExponential)]
    [InlineData(GaussianProcessKernel.Matern32)]
    [InlineData(GaussianProcessKernel.Matern52)]
    [InlineData(GaussianProcessKernel.Exponential)]
    public void ParameterDerivativesMatchFiniteDifferences(GaussianProcessKernel family)
    {
        // A central difference with this step has a truncation error and a rounding error of about 1e-10.
        const double Step = 1e-5;
        const double Tolerance = 1e-8;
        const double LengthScale = 0.7;
        const double Variance = 2.3;
        foreach (var distance in new[] { 0, 1e-3, 0.4, 0.7, 2.5, 9 })
        {
            double Covariance(double logScale, double logVariance) =>
                new StationaryCovariance(Math.Exp(logScale), Math.Exp(logVariance), family).Evaluate(-1, distance - 1);

            var (scale, variance) = (Math.Log(LengthScale), Math.Log(Variance));
            var correlation = StationaryCovariance.Correlation(family, -1, distance - 1, LengthScale, out var slope);
            Assert.Equal((Covariance(scale + Step, variance) - Covariance(scale - Step, variance)) / (2 * Step),
                Variance * slope, Tolerance);
            Assert.Equal((Covariance(scale, variance + Step) - Covariance(scale, variance - Step)) / (2 * Step),
                Variance * correlation, Tolerance);
        }
    }

    [Fact]
    public void EquallySpacedInputsGiveAStationaryFirstOrderAutoregression()
    {
        // x[t] = α x[t-1] + e[t] with α = exp(-spacing / range), innovation variance v (1 - α²) and starting variance v.
        // Build the covariance of the path from that recursion.
        const int Points = 31;
        const double Spacing = 0.5;
        const double Range = 1.7;
        const double Variance = 2.4;
        var alpha = Math.Exp(-Spacing / Range);
        var innovation = Variance * (1 - alpha * alpha);
        var expected = new double[Points * Points];
        for (var i = 0; i < Points; i++)
        {
            for (var j = 0; j < i; j++)
            {
                expected[i * Points + j] = expected[j * Points + i] = alpha * expected[(i - 1) * Points + j];
            }

            expected[i * (Points + 1)] = i == 0 ? Variance
                : alpha * alpha * expected[(i - 1) * (Points + 1)] + innovation;
        }

        double[] times = [.. Enumerable.Range(0, Points).Select(i => Spacing * i)];
        var filled = new double[expected.Length];
        var matrix = new double[expected.Length];
        new StationaryCovariance(Range, Variance, GaussianProcessKernel.Exponential)
            .Fill(times, new TensorSpan<double>(filled, [Points, Points]));
        Kernels.Exponential(Variance, Range).Symmetric(new(times, [Points, 1]), matrix);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], filled[i], 1e-12);
            Assert.Equal(expected[i], matrix[i], 1e-12);
        }
    }

    [Fact]
    public void AFourthSiteWithAKnownMeanMatchesAnIndependentSolve()
    {
        // The distances of Section 16.9 in van Oijen (2024), Bayesian Compendium, second edition,
        // https://doi.org/10.1007/978-3-031-66085-6. The query is 3, 4 and 5 from the three sites.
        const double Mean = 2;
        const double Tolerance = 1e-6;
        double[] sites = [0, 3, 4, 0, 4, 3];
        double[] observed = [0.7, 3.1, 2.2];
        var kernel = Kernels.Exponential(variance: 1.47, lengthScale: 1.9115);
        var training = new double[9];
        var cross = new double[3];
        var prior = new double[1];
        kernel.Symmetric(new(sites, [3, 2]), training);
        kernel.Cross(new([0, 0], [1, 2]), new(sites, [3, 2]), cross);
        kernel.Diagonal(new([0, 0], [1, 2]), prior);

        // Cramer's rule for A w = c, without any solver from the library.
        var determinant = Determinant(training);
        var weights = new double[3];
        for (var j = 0; j < 3; j++)
        {
            var replaced = training.ToArray();
            for (var i = 0; i < 3; i++)
            {
                replaced[i * 3 + j] = cross[i];
            }

            weights[j] = Determinant(replaced) / determinant;
        }

        var mean = Mean + weights.Zip(observed, (weight, value) => weight * (value - Mean)).Sum();
        var variance = prior[0] - weights.Zip(cross, (weight, value) => weight * value).Sum();
        Assert.Equal(1.862632, mean, Tolerance);
        Assert.Equal(1.387985, variance, Tolerance);

        static double Determinant(double[] a) =>
            a[0] * (a[4] * a[8] - a[5] * a[7]) - a[1] * (a[3] * a[8] - a[5] * a[6]) + a[2] * (a[3] * a[7] - a[4] * a[6]);
    }

    [Fact]
    public void ASumKeepsTheRemainderNearFullCorrelation()
    {
        // With t = 2^-55 the correlation rounds to 1. The linear term takes away 1 and the constant returns t, which
        // leaves t² / 2.
        var variance = Math.ScaleB(1, 110);
        var exponential = Kernels.Exponential(variance, Math.ScaleB(1, 56));
        var kernel = exponential + Kernels.Linear(variance) + Kernels.Constant(Math.ScaleB(1, 55));
        var result = new double[1];
        kernel.Cross(new([1], [1, 1]), new([-1], [1, 1]), result);
        Assert.Equal(0.5, result[0]);
    }

    [Fact]
    public void AProductWithWeightsRecoversCancelingCovariances()
    {
        // As above with δ = 2^-60, now through the cross-covariance product that predictions use.
        var kernel = Kernels.Exponential(Math.ScaleB(1, 60), 1);
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]))
            .SolveScaled([1, -1]);
        var cross = new double[2];
        var product = new double[1];
        kernel.CrossAndMultiply(new([1], [1, 1]), new([Math.ScaleB(1, -60), 0], [2, 1]), weights, cross, product);
        Assert.Equal(cross[0], cross[1]);
        Assert.Equal(0.36787944117144232176, product[0]);
    }
}
