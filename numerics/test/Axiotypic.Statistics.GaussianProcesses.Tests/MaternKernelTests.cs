// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.Statistics.GaussianProcesses.GaussianProcessKernel;

namespace Axiotypic.Statistics.GaussianProcesses;

// Unless a comment says otherwise, mpmath 1.4 gave each expected value from the formula with at least 120 digits.
public sealed class MaternKernelTests
{
    private static Kernel Create(GaussianProcessKernel family, double variance, double lengthScale) => family == Matern32
        ? Kernels.Matern32(variance, lengthScale) : Kernels.Matern52(variance, lengthScale);

    // The formula has about ten roundings in each program. They change t by up to three units of 2^-52 as well, and the
    // covariance by that times t.
    private static double Tolerance(double t, double covariance) => (10 + 3 * t) * Math.ScaleB(covariance, -52);

    [Theory]
    [InlineData(Matern32, 0.27946270038462934)]
    [InlineData(Matern52, 0.27732043827700855)]
    public void TheDistanceCoversAllFeatures(GaussianProcessKernel family, double expected)
    {
        // The rows are 5 apart, which is two length scales.
        double[] rows = [0, 0, 3, 4];
        var kernel = family == Matern32
            ? Kernels.Matern32(variance: 2, lengthScale: 2.5) : Kernels.Matern52(variance: 2, lengthScale: 2.5);
        var matrix = new double[4];
        kernel.Symmetric(new(rows, [2, 2]), matrix);
        Assert.Equal<double[]>([2, 2], [matrix[0], matrix[3]]);
        Assert.Equal(expected, matrix[1], Tolerance(5, expected));
        Assert.Equal(matrix[1], matrix[2]);
        Assert.Equal(expected, kernel.ExactCovariance([0, 0], [3, 4]).GetSum());
    }

    [Theory]
    [InlineData(Matern32)]
    [InlineData(Matern52)]
    public void OneFeatureGivesTheStationaryCovariance(GaussianProcessKernel family)
    {
        // The distances run from far below to far above the length scales. The variances include extremes.
        double[] inputs = [-3, -3, -1, 0, 1e-12, 1e-6, 0.01, 0.5, 2, 7.25, 40, 300];
        var n = inputs.Length;
        var rows = new ReadOnlyTensorSpan<double>(inputs, [n, 1]);
        foreach (var variance in new[] { 1e-290, 0.3, 1, 2.7, 1e300 })
        {
            foreach (var lengthScale in new[] { 0.5, 1, 1.9115, 30, 1e250 })
            {
                var kernel = Create(family, variance, lengthScale);
                var symmetric = new double[n * n];
                var expected = new double[n * n];
                kernel.Symmetric(rows, symmetric);
                new StationaryCovariance(lengthScale, variance, family)
                    .Fill(inputs, new TensorSpan<double>(expected, [n, n]));
                for (var i = 0; i < n; i++)
                {
                    for (var j = 0; j < n; j++)
                    {
                        var k = i * n + j;
                        var t = Math.Sqrt(5) * Math.Abs(inputs[i] - inputs[j]) / lengthScale;
                        // A covariance below the normal range is a whole number of units, and each program rounds once.
                        Assert.Equal(expected[k], symmetric[k], Tolerance(t, expected[k]) + 2 * double.Epsilon);
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(Matern32)]
    [InlineData(Matern52)]
    public void SymmetricCrossAndDiagonalAgree(GaussianProcessKernel family)
    {
        const int rows = 11;
        const int width = 3;
        var random = new Philox(1789);
        var values = Enumerable.Range(0, rows * width).Select(_ => 4 * random.NextDouble()).ToArray();
        // Repeat the first row.
        values.AsSpan(0, width).CopyTo(values.AsSpan(7 * width));
        var x = new ReadOnlyTensorSpan<double>(values, [rows, width]);
        var single = Create(family, 1.7, 0.9);
        Kernel[] kernels = [single, single.OnColumns([2, 0]), single + Kernels.Linear(0.4), single * Kernels.Exponential(2, 3)];
        foreach (var kernel in kernels)
        {
            var symmetric = new double[rows * rows];
            var cross = new double[rows * rows];
            var diagonal = new double[rows];
            kernel.Symmetric(x, symmetric);
            kernel.Cross(x, x, cross);
            kernel.Diagonal(x, diagonal);
            Assert.Equal(symmetric, cross);
            for (var i = 0; i < rows; i++)
            {
                Assert.Equal(diagonal[i], symmetric[i * (rows + 1)]);
                Assert.Equal(symmetric[i], symmetric[7 * rows + i]);
                for (var j = 0; j < i; j++)
                {
                    Assert.Equal(symmetric[i * rows + j], symmetric[j * rows + i]);
                }
            }
        }
    }

    [Theory]
    [InlineData(Matern32)]
    [InlineData(Matern52)]
    public void TheOrderOfTheFeaturesDoesNotMatter(GaussianProcessKernel family)
    {
        double[] x = [1e8, -0.3, 1e-9, 2, 0.7];
        double[] y = [1e8 + 1, 0.4, -1e-9, 1.5, 0.7];
        int[][] orders = [[1, 2, 3, 4, 0], [4, 3, 2, 1, 0], [2, 0, 4, 1, 3]];
        var kernel = Create(family, 2.5, 0.8);
        var exact = kernel.ExactCovariance(x, y).GetSum();
        // The distance is about 1.3, so t is below 4.
        Assert.Equal(exact, kernel.Evaluate(x, y), Tolerance(4, exact));
        foreach (var order in orders)
        {
            double[] first = [.. order.Select(j => x[j])];
            double[] second = [.. order.Select(j => y[j])];
            Assert.Equal(exact, kernel.Evaluate(first, second), Tolerance(4, exact));
            Assert.Equal(exact, kernel.ExactCovariance(first, second).GetSum());

            // A selection that puts the features back in order changes nothing at all.
            var inverse = Enumerable.Range(0, order.Length).Select(j => Array.IndexOf(order, j)).ToArray();
            Assert.Equal(kernel.Evaluate(x, y), kernel.OnColumns(inverse).Evaluate(first, second));
        }
    }

    [Theory]
    [InlineData(Matern32, 30, 1.49999999838690198351)]
    [InlineData(Matern32, 400, 1.5)]
    [InlineData(Matern52, 30, 0.83333333333333333243)]
    [InlineData(Matern52, 400, 0.833333333333333333333)]
    public void RowsCloseTogetherKeepTheirDistanceFromFullCorrelation(GaussianProcessKernel family, int shift,
        double expected)
    {
        // At distance r = 2^-shift the correlation rounds to 1. One minus it is about 3r²/2 or 5r²/6.
        var kernel = Create(family, 1, 1);
        var distance = Math.ScaleB(1, -shift);
        Assert.Equal(1, kernel.Evaluate([0], [distance]));
        var difference = kernel.ExactCovariance([0], [distance]);
        difference.AddProduct(-1, 1);
        difference.Multiply(-1, 2 * shift);
        Assert.Equal(expected, difference.GetSum());
    }

    [Fact]
    public void TheFirstOddPowerOfATinyDistanceSurvives()
    {
        // At r = 2^-600 take away the even powers of r that come first. Matérn 3/2 leaves √3 r³. Matérn 5/2, times 24 to
        // avoid fractions, leaves -40√5 r⁵/3.
        var r = Math.ScaleB(1, -600);
        var first = Kernels.Matern32(1, 1).ExactCovariance([0], [r]);
        first.AddProduct(-1, 1);
        first.AddProduct(1.5 * r, 1, -600);
        first.Multiply(1, 1800);
        Assert.Equal(1.73205080756887729353, first.GetSum());

        var second = Kernels.Matern52(1, 1).ExactCovariance([0], [r]);
        second.Multiply(24);
        second.AddProduct(-24, 1);
        second.AddProduct(20 * r, 1, -600);
        second.AddProduct(-25, 1, -2400);
        second.Multiply(1, 3000);
        Assert.Equal(-29.8142396999971959521, second.GetSum());
    }

    [Theory]
    [InlineData(Matern32, 1, 60, 60, 0.530763618953292613929)]
    [InlineData(Matern32, 2, 1074, 1023, 8.34029198902174560873e-17)]
    [InlineData(Matern52, 1, 60, 60, 0.576440387885295653923)]
    [InlineData(Matern52, 2, 1074, 1023, 9.25298541719133936651e-17)]
    public void ADisplacementTooSmallForADoubleSurvives(GaussianProcessKernel family, int query, int shift, int power,
        double expected)
    {
        // The expected value is 2^power (k(q - δ) - k(q)) with δ = 2^-shift. Both distances round to q.
        var kernel = Create(family, Math.ScaleB(1, power), 1);
        var difference = kernel.ExactCovariance([query], [Math.ScaleB(1, -shift)]);
        var other = kernel.ExactCovariance([query], [0]);
        Assert.Equal(difference.GetSum(), other.GetSum());
        other.Multiply(-1);
        difference.Add(other);
        Assert.Equal(expected, difference.GetSum());
    }

    [Theory]
    [InlineData(Matern32, -0.0469516698673993330489)]
    [InlineData(Matern52, -0.0520896770961594368047)]
    public void ADisplacementInAnOrthogonalFeatureSurvives(GaussianProcessKernel family, double expected)
    {
        // The expected value is 2^1200 (k(√(4 + δ²)) - k(2)) with δ = 2^-600.
        const int WeightPower = 1200;
        var kernel = Create(family, 1, 1);
        var difference = kernel.ExactCovariance([2, 0], [0, Math.ScaleB(1, -600)], WeightPower);
        var other = kernel.ExactCovariance([2, 0], [0, 0], WeightPower);
        other.Multiply(-1);
        difference.Add(other);
        difference.Multiply(1, WeightPower);
        Assert.Equal(expected, difference.GetSum());
    }

    [Theory]
    [InlineData(Matern32, 0.530763618953292613929)]
    [InlineData(Matern52, 0.576440387885295653923)]
    public void AProductWithWeightsRecoversCancelingCovariances(GaussianProcessKernel family, double expected)
    {
        // The displacement of 2^-60 again, now through the cross-covariance product that predictions use.
        var kernel = Create(family, Math.ScaleB(1, 60), 1);
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]))
            .SolveScaled([1, -1]);
        var cross = new double[2];
        var product = new double[1];
        kernel.CrossAndMultiply(new([1], [1, 1]), new([Math.ScaleB(1, -60), 0], [2, 1]), weights, cross, product);
        Assert.Equal(cross[0], cross[1]);
        Assert.Equal(expected, product[0]);
    }

    [Fact]
    public void ASumKeepsTheRemainderNearFullCorrelation()
    {
        // The rows are 2 apart, and the linear term takes away the variance v. For Matérn 3/2 the constant returns
        // v t²/2, which leaves about v t³/3.
        var variance = Math.ScaleB(1, 165);
        var rough = Kernels.Matern32(variance, Math.ScaleB(1, 56));
        Assert.Equal(1.7320508075688772623, Cross(rough, variance, Math.ScaleB(6, 53)));

        // For Matérn 5/2 it returns v t²/6, which leaves about v t⁴/24. A variance of 3 × 2^119 makes the constant exact.
        variance = Math.ScaleB(3, 119);
        var smooth = Kernels.Matern52(variance, Math.ScaleB(1, 30));
        Assert.Equal(24.9999999444666511171, Cross(smooth, variance, Math.ScaleB(10, 59)));

        static double Cross(Kernel kernel, double slope, double constant)
        {
            var result = new double[1];
            (kernel + Kernels.Linear(slope) + Kernels.Constant(constant)).Cross(new([1], [1, 1]), new([-1], [1, 1]), result);
            return result[0];
        }
    }

    [Theory]
    [InlineData(Matern32, 1e308, 500, 6.72942211176095424961e-66)]
    [InlineData(Matern32, 1e308, 700, 3.387981635067758959046e-216)]
    [InlineData(Matern32, double.MaxValue, 820, 3.86284309559335912243e-306)]
    [InlineData(Matern52, 1e308, 332.5, 2.35748339901387032197e-10)]
    [InlineData(Matern52, 1e308, 500, 1.161346130263288297811e-172)]
    [InlineData(Matern52, double.MaxValue, 640, 3.78586158893901058856e-308)]
    public void ALargeVarianceKeepsTheCovarianceOfDistantRows(GaussianProcessKernel family, double variance,
        double scaledDistance, double expected)
    {
        // Rounding an exponent of up to about 1,430 can change its exponential by a few parts in 10^13.
        const double Relative = 1e-12;
        const double LengthScale = 0.25;
        var kernel = Create(family, variance, LengthScale);
        var rows = new ReadOnlyTensorSpan<double>([0, scaledDistance * LengthScale], [2, 1]);
        var matrix = new double[4];
        kernel.Symmetric(rows, matrix);
        Assert.Equal(1, matrix[1] / expected, Relative);
        Assert.Equal(expected, kernel.ExactCovariance(rows, 0, rows, 1).GetSum());
    }

    // The correlations are about 2e-336 and 1e-383, which round to zero. The second expected value is 2^400 times each
    // one, and the third 2^512 times.
    [Theory]
    [InlineData(Matern32, 450, 6.38674539033726944716e-216, 3.3161878026509995602e-182)]
    [InlineData(Matern52, 400, 2.48101469187623959489e-263, 1.28821647906077521774e-229)]
    public void ACovarianceTooSmallForADoubleCanStillMatter(GaussianProcessKernel family, double distance, double lifted,
        double scaled)
    {
        const double Relative = 1e-12;
        var kernel = Create(family, 1, 1);
        double[] x = [0];
        double[] y = [distance];
        Assert.Equal(0, kernel.Evaluate(x, y));
        Assert.False(kernel.IsZero(x, y));
        Assert.Equal(1, kernel.EvaluateScaled(x, y) / scaled, Relative);
        var (significand, exponent) = kernel.EvaluateWide(x, y);
        Assert.InRange(significand, 1, 2);
        Assert.Equal(1, Math.ScaleB(significand, exponent + 512) / scaled, Relative);

        var constant = Kernels.Constant(Math.ScaleB(1, 400));
        Kernel[] groupings = [kernel * constant, constant * kernel, (kernel + Kernels.Constant(0)) * constant];
        foreach (var product in groupings)
        {
            var result = new double[1];
            product.Cross(new(x, [1, 1]), new(y, [1, 1]), result);
            Assert.Equal(1, result[0] / lifted, Relative);
            Assert.Equal(lifted, product.ExactCovariance(x, y).GetSum());
        }
    }

    [Theory]
    [InlineData(Matern32, 1320, 3.30193688207535107214e-87)]
    [InlineData(Matern52, 1025, 8.79161012863007999678e-87)]
    public void ALinearFactorCanLiftADistantCovarianceAboveTheCutoff(GaussianProcessKernel family, double distance,
        double expected)
    {
        // The linear factor is 2^3000. Alone, the kernel treats these covariances as zero.
        var large = Math.ScaleB(1, 1000);
        var decay = Create(family, 1, 1).OnColumns([0]);
        double[] x = [0, large];
        double[] y = [distance, large];
        Assert.True(decay.IsZero(x, y));
        Assert.Equal(0, decay.EvaluateWide(x, y).Significand);
        var result = new double[1];
        (decay * Kernels.Linear(large).OnColumns([1])).Cross(new(x, [1, 2]), new(y, [1, 2]), result);
        Assert.Equal(1, result[0] / expected, 1e-12);
    }

    [Theory]
    [InlineData(Matern32)]
    [InlineData(Matern52)]
    public void CovariancesAtTheEdgeOfTheDoubleRangeMatchTheExactOnes(GaussianProcessKernel family)
    {
        foreach (var variance in new[] { double.Epsilon, 3e-320, 1e-310, 2.3e-308, 1, 1e150, double.MaxValue })
        {
            var kernel = Create(family, variance, 1);
            foreach (var distance in new[] { 0.1, 0.7, 3, 150, 310, 314.5, 330, 405, 420, 635, 645, 820, 835 })
            {
                var exact = kernel.ExactCovariance([0], [distance]).GetSum();
                var t = Math.Sqrt(5) * distance;
                Assert.Equal(exact, kernel.Evaluate([0], [distance]), Tolerance(t, exact) + 2 * double.Epsilon);
            }
        }
    }

    [Theory]
    [InlineData(Matern32)]
    [InlineData(Matern52)]
    public void ACovarianceNeverExceedsTheVariance(GaussianProcessKernel family)
    {
        // Rounding matters only at distances this small.
        var kernel = Create(family, double.MaxValue, 1);
        var inputs = Enumerable.Range(0, 10_000).Select(i => 1e-12 * i).ToArray();
        var row = new double[inputs.Length];
        kernel.Cross(new([0], [1, 1]), new(inputs, [inputs.Length, 1]), row);
        Assert.All(row, covariance => Assert.InRange(covariance, 0.999 * double.MaxValue, double.MaxValue));
    }

    [Theory]
    [InlineData(Matern32, 1e-300)]
    [InlineData(Matern32, 1e200)]
    [InlineData(Matern32, double.MaxValue)]
    [InlineData(Matern52, 1e-300)]
    [InlineData(Matern52, 1e200)]
    [InlineData(Matern52, double.MaxValue)]
    public void TheScaledDistanceFitsWhenTheFeaturesAreExtreme(GaussianProcessKernel family, double scale)
    {
        // The rows are two length scales apart, as in the first test, and the variance is half as large again.
        var expected = 1.5 * (family == Matern32 ? 0.27946270038462934 : 0.27732043827700855);
        var rows = new ReadOnlyTensorSpan<double>([-scale, 0, scale, 0], [2, 2]);
        var matrix = new double[4];
        Create(family, variance: 3, lengthScale: scale).Symmetric(rows, matrix);
        Assert.Equal(expected, matrix[1], Tolerance(5, expected));
        Assert.Equal<double[]>([3, 3], [matrix[0], matrix[3]]);
    }

    [Theory]
    [InlineData(Matern32)]
    [InlineData(Matern52)]
    public void AVeryLongOrShortLengthScaleGivesFullOrNoCorrelation(GaussianProcessKernel family)
    {
        double[] inputs = [0, 1];
        var matrix = new double[4];
        Create(family, 3, 1e300).Symmetric(new(inputs, [2, 1]), matrix);
        Assert.All(matrix, value => Assert.Equal(3, value));
        Create(family, 3, 1e-300).Symmetric(new(inputs, [2, 1]), matrix);
        Assert.Equal<double[]>([3, 0, 0, 3], matrix);

        // Here the scaled distance itself is infinite, and then the exponential times the polynomial has no value.
        var kernel = Create(family, double.MaxValue, 1e-300);
        Assert.Equal(0, kernel.Evaluate([0], [1e10]));
        Assert.Equal(0, kernel.EvaluateScaled([0], [1e10]));
        Assert.Equal(0, kernel.EvaluateWide([0], [1e10]).Significand);
        Assert.Equal(0, kernel.ExactCovariance([0], [1e10]).Sign);
    }

    [Theory]
    [InlineData(Matern32, 0.223507415389822104923)]
    [InlineData(Matern52, 0.434598495827996904549)]
    public void AHighPowerDoesNotDependOnItsGrouping(GaussianProcessKernel family, double expected)
    {
        // At a distance of 2^-10 the correlation is almost 1. Take it to the power 2^20.
        var squared = Create(family, 1, 1);
        for (var i = 0; i < 20; i++)
        {
            squared *= squared;
        }

        double[] y = [Math.ScaleB(1, -10)];
        Assert.Equal(expected, squared.Evaluate([0], y));
        Assert.Equal(expected, squared.ExactCovariance([0], y).GetSum());
    }

    [Theory]
    [InlineData(Matern32)]
    [InlineData(Matern52)]
    public void LongSumsAndProductsDoNotDependOnTheirGrouping(GaussianProcessKernel family)
    {
        // More than 1,024 terms need an evaluation plan.
        const int Count = 2048;
        double[] x = [0, 1];
        double[] y = [0.001, 3];
        var term = Create(family, 1, 1).OnColumns([0]);
        foreach (var product in new[] { true, false })
        {
            var (chain, doubled) = (term, term);
            for (var i = 1; i < Count; i++)
            {
                chain = product ? chain * term : chain + term;
            }

            for (var i = 1; i < Count; i *= 2)
            {
                doubled = product ? doubled * doubled : doubled + doubled;
            }

            var exact = doubled.ExactCovariance(x, y).GetSum();
            Assert.Equal(exact, doubled.Evaluate(x, y));
            Assert.Equal(exact, chain.Evaluate(x, y));
        }
    }

    [Fact]
    public void OrdinaryCovariancesAllocateNothing()
    {
        var kernel = Kernels.Matern32(1.5, 2).OnColumns([0, 1]) * Kernels.Matern52(1, 3).OnColumns([2])
            + Kernels.Constant(0.5);
        var rows = Enumerable.Range(0, 30).Select(i => Math.Sin(i)).ToArray();
        var matrix = new double[100];
        var bytes = AllocationCounter.Allocated(() =>
        {
            kernel.Symmetric(new(rows, [10, 3]), matrix);
            return matrix;
        });
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void ThePositionalParametersTakeTheVarianceFirst()
    {
        foreach (var family in new[] { Matern32, Matern52 })
        {
            var result = new double[1];
            Create(family, 2, 3).Diagonal(new([5], [1, 1]), result);
            Assert.Equal(2, result[0]);
            var expected = new StationaryCovariance(lengthScale: 3, variance: 2, family).Evaluate(0, 3);
            Create(family, 2, 3).Cross(new([0], [1, 1]), new([3], [1, 1]), result);
            Assert.Equal(expected, result[0], Tolerance(3, expected));
        }
    }

    [Fact]
    public void ZeroVarianceGivesNoCovarianceAndAnInvalidParameterIsNamed()
    {
        foreach (var family in new[] { Matern32, Matern52 })
        {
            double[] matrix = [1, 1, 1, 1];
            Create(family, 0, 3).Symmetric(new([0, 3], [2, 1]), matrix);
            Assert.Equal<double[]>([0, 0, 0, 0], matrix);

            foreach (var invalid in new[] { -1, double.NaN, double.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>("variance", () => Create(family, invalid, 1));
                Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Create(family, 1, invalid));
            }

            Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Create(family, 1, 0));
        }
    }
}
