// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.Intrinsics;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.GaussianProcesses;

public sealed class KernelTests
{
    [Fact]
    public void ConstantPlusLinearUsesAllColumnsAndMirrorsPairs()
    {
        var kernel = Kernels.Constant(2) + Kernels.Linear(0.5);
        double[] values = [1, -1, 0, 2, 3, -2];
        var features = new ReadOnlyTensorSpan<double>(values, [3, 2], [1, 3]);
        var matrix = new double[9];
        var diagonal = new double[3];
        kernel.Symmetric(features, matrix);
        kernel.Diagonal(features, diagonal);

        Assert.Equal(new double[] { 4.5, 4.5, 0, 4.5, 7, -1, 0, -1, 4 }, matrix);
        Assert.Equal(new double[] { 4.5, 7, 4 }, diagonal);
        var cross = new double[9];
        Kernels.Sum(Kernels.Constant(2), Kernels.Linear(0.5)).Cross(features, features, cross);
        Assert.Equal(matrix, cross);
    }

    [Theory]
    [InlineData(436)]
    [InlineData(512)]
    public void GroupedLinearSumsAgreeWithTheEquivalentSingleKernel(int count)
    {
        var (left, right) = GroupedSums(Kernels.Linear(1), count);
        var x = new ReadOnlyTensorSpan<double>([1, 0.9], [2, 1]);
        var reversed = new ReadOnlyTensorSpan<double>([0.9, double.NaN, 1, double.NaN], [2, 1], [2, 0]);
        var expected = new double[4];
        var actual = new double[4];
        Kernels.Linear(count).Symmetric(x, expected);
        left.Symmetric(x, actual);
        Assert.Equal(expected, actual);
        right.Cross(x, x, actual);
        Assert.Equal(expected, actual);
        right.Symmetric(reversed, actual);
        Assert.Equal<double[]>([expected[3], expected[2], expected[1], expected[0]], actual);
    }

    [Theory]
    [InlineData(436, 1, 1.005e-155, 0.9 * 1.005e-155)]
    [InlineData(512, 1, 1.005e-155, 0.9 * 1.005e-155)]
    [InlineData(436, double.Epsilon, 4_000_003.25, 4_000_000.75)]
    [InlineData(512, double.Epsilon, 4_000_003.25, 4_000_000.75)]
    public void SubnormalTermsRetainPrecisionWhenTheirSumIsNormal(int count, double variance, double a, double b)
    {
        var (left, right) = GroupedSums(Kernels.Linear(variance), count);
        var x = new ReadOnlyTensorSpan<double>([a, b], [2, 1]);
        var expected = new double[4];
        var actual = new double[4];
        Kernels.Linear(count * variance).Symmetric(x, expected);
        left.Symmetric(x, actual);
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.True(double.IsNormal(actual[i]));
            Assert.InRange(actual[i], Math.BitDecrement(expected[i]), Math.BitIncrement(expected[i]));
        }

        var cross = new double[4];
        right.Cross(x, x, cross);
        Assert.Equal(actual, cross);
        var diagonal = new double[2];
        right.Diagonal(new([b, double.NaN, a], [2, 1], [2, 0]), diagonal);
        Assert.Equal<double[]>([actual[3], actual[0]], diagonal);
    }

    [Theory]
    [InlineData(0.5, 2)]
    [InlineData(-0.5, 0)]
    public void HalfASubnormalUnitRoundsWithTheRestOfTheSum(double slope, double units)
    {
        // In units of the smallest double, the nearest even neighbors of 1 ± 1/2 are 2 and 0.
        var kernel = Kernels.Constant(double.Epsilon) + Kernels.Linear(1);
        var result = new double[1];
        kernel.Cross(new([slope], [1, 1]), new([double.Epsilon], [1, 1]), result);
        Assert.Equal(units * double.Epsilon, result[0]);
    }

    [Theory]
    [InlineData(0.5, 2)]
    [InlineData(-0.5, 0)]
    [InlineData(0.25, 1)]
    [InlineData(0.75, 2)]
    public void ASubnormalCorrectionCanDecideRoundingAboveTheSmallestNormal(double slope, int units)
    {
        var minimum = Math.ScaleB(1, -1022);
        var kernel = Kernels.Constant(Math.BitIncrement(minimum)) + Kernels.Linear(1);
        var result = new double[1];
        kernel.Cross(new([slope], [1, 1]), new([double.Epsilon], [1, 1]), result);
        Assert.Equal(minimum + units * double.Epsilon, result[0]);
    }

    [Fact]
    public void AQuarterUnitDoesNotRequireAnExactExpansion()
    {
        var minimum = Math.ScaleB(1, -1022);
        var kernel = Kernels.Constant(Math.BitIncrement(minimum)) + Kernels.Linear(1);
        double[] x = [0.25];
        double[] y = [double.Epsilon];
        var result = new double[1];
        var bytes = AllocationCounter.Allocated(() =>
        {
            kernel.Cross(new(x, [1, 1]), new(y, [1, 1]), result);
            return result;
        });

        Assert.Equal(Math.BitIncrement(minimum), result[0]);
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void AProductErrorAndAConstantTogetherRoundANormalSumUp()
    {
        // In units of 2^-980 the square contributes 1 + 2^-26 + 2^-54 and the constant adds 2^-53.
        var x = Math.ScaleB(1 + Math.ScaleB(1, -27), -490);
        var kernel = Kernels.Constant(Math.ScaleB(1, -1033)) + Kernels.Linear(1);
        var result = new double[1];
        kernel.Diagonal(new([x], [1, 1]), result);
        Assert.Equal(Math.BitIncrement(Math.ScaleB(1 + Math.ScaleB(1, -26), -980)), result[0]);
    }

    [Fact]
    public void ASlopeThatRoundsToOneKeepsItsErrorInBothRowOrders()
    {
        // The dot product is −2^-51. The slope is halfway between 1 and its next neighbor.
        var slope = Kernels.Linear(1) + Kernels.Linear(Math.ScaleB(1, -53));
        var kernel = slope + Kernels.Constant(Math.ScaleB(1, -51) + Math.ScaleB(1, -75));
        var x = new ReadOnlyTensorSpan<double>([double.Epsilon], [1, 1]);
        var y = new ReadOnlyTensorSpan<double>([-Math.ScaleB(1, 1023)], [1, 1]);
        var expected = Math.ScaleB(1, -75) - Math.ScaleB(1, -104);
        var result = new double[1];
        kernel.Cross(x, y, result);
        Assert.Equal(expected, result[0]);
        kernel.Cross(y, x, result);
        Assert.Equal(expected, result[0]);
    }

    [Fact]
    public void TermsBelowTheDoubleRangeSurviveSummationAndCancellation()
    {
        // Each product is 2^-1080. All 64 together reach the smallest subnormal.
        var (left, right) = GroupedSums(Kernels.Linear(1), 64);
        var x = new ReadOnlyTensorSpan<double>([Math.ScaleB(1, -540)], [1, 1]);
        var result = new double[1];
        left.Diagonal(x, result);
        Assert.Equal(double.Epsilon, result[0]);

        var y = new ReadOnlyTensorSpan<double>([-Math.ScaleB(1, -540)], [1, 1]);
        var positive = Kernels.Constant(Math.ScaleB(1, -80));
        var negative = Kernels.Linear(Math.ScaleB(1, 1000));
        (positive + right + negative).Cross(x, y, result);
        Assert.Equal(-double.Epsilon, result[0]);
    }

    [Fact]
    public void SumsOfExponentialsBelowTheNormalRangeRoundOnce()
    {
        // Each covariance is 0.6065 × 2^-1074 and rounds up. The sum of 256 such errors
        // would raise it to the variance and make the matrix singular.
        var x = new ReadOnlyTensorSpan<double>([0, 1], [2, 1]);
        var (left, right) = GroupedSums(Kernels.SquaredExponential(double.Epsilon, 1), 256);
        AssertUnits([256, 155, 155, 256], left, x);
        AssertUnits([256, 155, 155, 256], right, x);

        // Each covariance is 0.0439 × 2^-1074 and rounds to zero.
        var (small, _) = GroupedSums(Kernels.SquaredExponential(double.Epsilon, 0.4), 40);
        AssertUnits([40, 2, 2, 40], small, x);

        // The two terms are 0.5588 and 0.5016 times 2^-1074. Rounding each one up gives 2.
        var mixed = Kernels.Linear(double.Epsilon) + Kernels.SquaredExponential(double.Epsilon, 1);
        AssertUnits([2, 1, 1, 2], mixed, new([0.95, 0.5873, 0.95, -0.5873], [2, 2]));

        static void AssertUnits(double[] expected, Kernel kernel, in ReadOnlyTensorSpan<double> features)
        {
            var actual = new double[4];
            kernel.Symmetric(features, actual);
            Assert.Equal(expected, Array.ConvertAll(actual, value => value / double.Epsilon));
        }
    }

    private static (Kernel Left, Kernel Right) GroupedSums(Kernel term, int count)
    {
        var left = term;
        var right = term;
        for (var i = 1; i < count; i++)
        {
            left += term;
            right = term + right;
        }

        return (left, right);
    }

    [Fact]
    public void MixedKernelSumsKeepSmallTermsAcrossGroupingsAndDeepNesting()
    {
        var positive = Kernels.Constant(1e16);
        var negative = Kernels.Linear(1e16);
        var unit = Kernels.Constant(1);
        var x = new ReadOnlyTensorSpan<double>([1], [1, 1]);
        var y = new ReadOnlyTensorSpan<double>([-1], [1, 1]);
        var result = new double[1];
        (positive + (unit + negative)).Cross(x, y, result);
        Assert.Equal(1, result[0]);
        ((positive + unit) + negative).Cross(x, y, result);
        Assert.Equal(1, result[0]);

        var deep = positive;
        for (var i = 0; i < 20_000; i++)
        {
            deep += unit;
        }

        (deep + negative).Cross(x, y, result);
        Assert.Equal(20_000, result[0]);
    }

    [Fact]
    public void AffineParametersCombineLinearAndConstantVariancesAcrossGroupings()
    {
        var linear = Kernels.Linear(3);
        Assert.True(linear.TryGetAffineParameters(out var slope, out var intercept));
        Assert.Equal(3, slope);
        Assert.Equal(0, intercept);
        var sum = Kernels.Constant(5) + (linear + Kernels.Linear(2)) + Kernels.Constant(6);
        Assert.True(sum.TryGetAffineParameters(out slope, out intercept));
        Assert.Equal(5, slope);
        Assert.Equal(11, intercept);
        Assert.True((sum + Kernels.SquaredExponential(0, 2)).TryGetAffineParameters(out _, out _));
        Assert.False((sum + Kernels.SquaredExponential(1, 2)).TryGetAffineParameters(out _, out _));
        var large = Kernels.Linear(double.MaxValue);
        Assert.False((large + large).TryGetAffineParameters(out _, out _));
    }

    [Fact]
    public void KernelSumsCancelOverflowingPartialSumsAndTermsInAnyOrder()
    {
        const double max = double.MaxValue;
        var constant = Kernels.Constant(max);
        var linear = Kernels.Linear(max);
        var x = new ReadOnlyTensorSpan<double>([1], [1, 1]);
        var y = new ReadOnlyTensorSpan<double>([-1, -1.5, -2], [3, 1]);
        var result = new double[3];
        var sum = constant + constant + linear;
        foreach (var kernel in new[] { sum, constant + (constant + linear),
            constant + linear + constant, linear + (constant + constant) })
        {
            // At -1 the two constants can overflow first. At -1.5 and -2
            // even the linear covariance alone exceeds the range of double.
            kernel.Cross(x, y, result);
            Assert.Equal<double[]>([max, max / 2, 0], result);
        }

        (sum + Kernels.Constant(double.Epsilon)).Cross(x, new([-2], [1, 1]), result.AsSpan(0, 1));
        Assert.Equal(double.Epsilon, result[0]);
        Assert.Throws<OverflowException>(() =>
            sum.Cross(new([1], [1, 1]), new([Math.BitIncrement(-1)], [1, 1]), result.AsSpan(0, 1)));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-3)]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(100_000_001)]
    public void KernelSumsRecoverResidualsLostWhenRoundingTheLinearTerm(double residual)
    {
        // At 1e16 the spacing is 2. Rounding the dot product first erases
        // the unit terms and changes the other odd residuals by one.
        var constant = Kernels.Constant(1e16);
        var linear = Kernels.Linear(1);
        var x = new ReadOnlyTensorSpan<double>([1e8, 1], [1, 2]);
        var y = new ReadOnlyTensorSpan<double>([-1e8, residual], [1, 2]);
        var result = new double[1];
        (constant + linear).Cross(x, y, result);
        Assert.Equal(residual, result[0]);
        (linear + constant).Cross(x, y, result);
        Assert.Equal(residual, result[0]);
    }

    [Fact]
    public void KernelSumChecksTheUnroundedCrossEntryEvenWithZeroWeight()
    {
        // The first product is MaxValue. The second and the constant each
        // add 2^969 at the midpoint, but the linear covariance rounds to MaxValue.
        var kernel = Kernels.Linear(1) + Kernels.Constant(Math.ScaleB(1, 969));
        var root = Math.ScaleB(1, 512);
        var boundary = Math.ScaleB(1, 484);
        double[] x = [Math.BitDecrement(root), Math.BitDecrement(boundary)];
        double[] y = [root, Math.ScaleB(1, 485)];
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1], [1, 1])).SolveScaled([0]);
        var cross = new double[1];
        var product = new double[1];
        kernel.CrossAndMultiply(new(x, [1, 2]), new(y, [1, 2]), weights, cross, product);
        Assert.Equal(double.MaxValue, cross[0]);
        Assert.Equal(0, product[0]);

        x[1] = boundary;
        Assert.Throws<OverflowException>(() => kernel.Cross(new(x, [1, 2]), new(y, [1, 2]), cross));
        Assert.Throws<OverflowException>(() =>
            kernel.CrossAndMultiply(new(x, [1, 2]), new(y, [1, 2]), weights, cross, product));
    }

    [Fact]
    public void KernelSumChecksTheUnroundedDiagonalForOverflow()
    {
        // The first three squares total MaxValue + 2^918. The last square
        // and the constant add 2^970, taking the result past the midpoint.
        var kernel = Kernels.Linear(1) + Kernels.Constant(Math.ScaleB(3, 968));
        var a = Math.ScaleB(1, 485);
        double[] x = [Math.BitDecrement(Math.ScaleB(1, 512)), a, a, a / 2];
        var result = new double[1];
        kernel.Diagonal(new(x, [1, 3]), result);
        Assert.Equal(double.MaxValue, result[0]);
        Assert.Throws<OverflowException>(() => kernel.Diagonal(new(x, [1, 4]), result));
        Assert.Throws<OverflowException>(() => kernel.Symmetric(new(x, [1, 4]), result));
    }

    [Fact]
    public void KernelSumsKeepTheSquaredExponentialRemainderNearUnitCorrelation()
    {
        var x = new ReadOnlyTensorSpan<double>([1], [1, 1]);
        var y = new ReadOnlyTensorSpan<double>([-1], [1, 1]);
        var result = new double[1];
        // exp(-2^-55) rounds to 1. The scaled difference from 1 rounds to -1.
        var variance = Math.ScaleB(1, 55);
        var exponential = Kernels.SquaredExponential(variance, Math.ScaleB(1, 28));
        var linear = Kernels.Linear(variance);
        (exponential + linear).Cross(x, y, result);
        Assert.Equal(-1, result[0]);
        (linear + exponential).Cross(y, x, result);
        Assert.Equal(-1, result[0]);
        Assert.Equal(-1, exponential.CovarianceResidual(new([1, -1], [2, 1]), 0, 1,
            [Math.ScaleB(1, 27)], [Math.ScaleB(1, 28)]));

        // Even if the exponential rounds below 1, its low bits matter after subtraction.
        variance = Math.ScaleB(1, 31);
        exponential = Kernels.SquaredExponential(variance, Math.ScaleB(1, 16));
        (exponential + Kernels.Linear(variance)).Cross(x, y, result);
        Assert.Equal(-1 + Math.ScaleB(1, -32), result[0]);
    }

    [Fact]
    public void KernelSumsRecoverTheExponentialRemainderBeyondOneLengthScale()
    {
        // The exact difference between exp(-2) and its nearest double.
        const double rounded = 0.1353352832366127;
        const double expected = -1.042381423288669e-17;
        var mixed = Kernels.SquaredExponential(1, 1) + Kernels.Linear(rounded);
        var result = new double[1];
        mixed.Cross(new([1], [1, 1]), new([-1], [1, 1]), result);
        Assert.Equal(expected, result[0]);

        // The same separation in length-scale units, but x-y overflows.
        var scale = double.MaxValue;
        var rows = new ReadOnlyTensorSpan<double>([-scale, scale], [2, 1]);
        Assert.Equal(expected, Kernels.SquaredExponential(1, scale).CovarianceResidual(
            rows, 0, 1, [rounded], [1]));

        // Even after variance scaling a separation this large contributes zero.
        Assert.Equal(-1, Kernels.SquaredExponential(scale, double.Epsilon).CovarianceResidual(
            rows, 0, 1, [1], [1]));
    }

    [Theory]
    [InlineData(-1, 60, 60, -0.6065306597126334)]
    [InlineData(1, 60, 60, 0.6065306597126334)]
    [InlineData(2, 60, 60, 0.2706705664732254)]
    [InlineData(2, 500, 500, 0.2706705664732254)]
    [InlineData(2, 1074, 1023, 1.2020187799476352e-16)]
    [InlineData(15, 65, 65, 2.079514940461756e-48)]
    [InlineData(37, 220, 220, 1.9662052948481797e-296)]
    [InlineData(38, 250, 250, 1.04512361874e-312)]
    [InlineData(40, 200, 600, 3.7885474791323615e-226)]
    public void ExponentialDifferencesSurviveRangeReduction(int query, int shift, int power, double expected)
    {
        // High-precision reference for 2^power exp(-q²/2) (exp(qδ - δ²/2) - 1)
        // with δ = 2^-shift. The two distances round to the same double.
        var kernel = Kernels.SquaredExponential(Math.ScaleB(1, power), 1);
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]))
            .SolveScaled([1, -1]);
        var queryRow = new ReadOnlyTensorSpan<double>([query], [1, 1]);
        var points = new ReadOnlyTensorSpan<double>([Math.ScaleB(1, -shift), 0], [2, 1]);
        var cross = new double[2];
        var product = new double[1];
        kernel.CrossAndMultiply(queryRow, points, weights, cross, product);
        Assert.Equal(cross[0], cross[1]);
        Assert.Equal(expected, product[0]);
    }

    [Fact]
    public void ScaledWeightsRecoverAnExponentialDifferenceBelowTheSubnormalRange()
    {
        // δ = 2^-1200 in length-scale units. The weighted difference
        // exp(-2) (exp(2δ - δ²/2) - 1) / δ rounds to 2 exp(-2).
        var lengthScale = Math.ScaleB(1, 600);
        var kernel = Kernels.SquaredExponential(1, lengthScale);
        var query = new ReadOnlyTensorSpan<double>([2 * lengthScale], [1, 1]);
        var points = new ReadOnlyTensorSpan<double>([Math.ScaleB(1, -600), 0], [2, 1]);
        var diagonal = Math.ScaleB(1, -1000);
        var rhs = Math.ScaleB(1, 200);
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([diagonal, 0, 0, diagonal], [2, 2]))
            .SolveScaled([rhs, -rhs]);
        var cross = new double[2];
        var product = new double[1];
        kernel.CrossAndMultiply(query, points, weights, cross, product);
        Assert.Equal(cross[0], cross[1]);
        Assert.Equal(0.2706705664732254, product[0]);
    }

    [Theory]
    [InlineData(1500)]
    [InlineData(1330)]
    public void SummedKernelRecoversAnAmplifiedDifferenceInAnOrthogonalCoordinate(int weightPower)
    {
        // Here the displacement enters only as δ². The weighted difference
        // rounds to -exp(-2) 2^(weightPower - 2401), possibly subnormal.
        var lengthScale = Math.ScaleB(1, 600);
        var kernel = Kernels.Constant(1) + Kernels.SquaredExponential(1, lengthScale);
        var query = new ReadOnlyTensorSpan<double>([2 * lengthScale, 0], [1, 2]);
        var points = new ReadOnlyTensorSpan<double>([0, Math.ScaleB(1, -600), 0, 0], [2, 2]);
        var diagonal = Math.ScaleB(1, -1000);
        var rhs = Math.ScaleB(1, weightPower - 1000);
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([diagonal, 0, 0, diagonal], [2, 2]))
            .SolveScaled([rhs, -rhs]);
        var cross = new double[2];
        var product = new double[1];
        kernel.CrossAndMultiply(query, points, weights, cross, product);
        Assert.Equal(cross[0], cross[1]);
        Assert.Equal(Math.ScaleB(-0.1353352832366127, weightPower - 2401), product[0]);
    }

    [Fact]
    public void KernelSumsKeepTheQuadraticTermWhenTheLeadingExponentialCorrectionAlsoCancels()
    {
        // With t = 2^-55, (exp(-t) - 1 + t) / t² rounds to 1/2.
        var variance = Math.ScaleB(1, 110);
        var exponential = Kernels.SquaredExponential(variance, Math.ScaleB(1, 28));
        var kernel = exponential + Kernels.Linear(variance) + Kernels.Constant(Math.ScaleB(1, 55));
        var result = new double[1];
        kernel.Cross(new([1], [1, 1]), new([-1], [1, 1]), result);
        Assert.Equal(0.5, result[0]);
    }

    [Fact]
    public void ExponentialCorrectionIncludesSquaresLostInARescaledDistance()
    {
        // The displacement is (3,4) and the length scale is 5 × 2^27.
        // Rounding 3/5 and 4/5 before squaring changes the surviving residual.
        var variance = Math.ScaleB(1, 110);
        var exponential = Kernels.SquaredExponential(variance, Math.ScaleB(5, 27));
        var kernel = exponential + Kernels.Linear(variance / 2) + Kernels.Constant(Math.ScaleB(1, 55));
        var result = new double[1];
        kernel.Cross(new([1, 0], [1, 2]), new([-2, -4], [1, 2]), result);
        Assert.Equal(0.5, result[0]);
    }

    [Theory]
    [InlineData(10, 40.49994206434744)]
    [InlineData(17, 40.499999996463885)]
    [InlineData(26, 40.499999999999986)]
    [InlineData(27, 40.5)]
    [InlineData(28, 40.5)]
    public void KernelSumsRecoverTheQuadraticExponentialCorrectionAcrossScales(int power, double expected)
    {
        // For q = 2^(2p+1), the sum is q²(exp(-9/q) - 1 + 9/q).
        // Reference values use the series 81/2 - 729/(6q) + 6561/(24q²) - ...
        var q = Math.ScaleB(1, 2 * power + 1);
        var exponential = Kernels.SquaredExponential(q * q, Math.ScaleB(1, power));
        var linear = Kernels.Linear(q * q / 2);
        var constant = Kernels.Constant(9 * q);
        var result = new double[1];
        (exponential + linear + constant).Cross(new([1], [1, 1]), new([-2], [1, 1]), result);
        Assert.Equal(expected, result[0]);
        (constant + (linear + exponential)).Cross(new([-2], [1, 1]), new([1], [1, 1]), result);
        Assert.Equal(expected, result[0]);
    }

    [Theory]
    [InlineData(28)]
    [InlineData(170)]
    public void KernelSumsRetainTheCubicTermAfterQuadraticCancellation(int power)
    {
        // q³(exp(-1/q) - 1 + 1/q - 1/(2q²)) rounds to -1/6 at both scales.
        var q = Math.ScaleB(1, 2 * power - 1);
        var variance = q * q * q;
        var exponential = Kernels.SquaredExponential(variance, Math.ScaleB(1, power));
        var kernel = exponential + Kernels.Linear(variance) + Kernels.Constant(q * q) + Kernels.Linear(q / 2);
        var result = new double[1];
        kernel.Cross(new([1], [1, 1]), new([-1], [1, 1]), result);
        Assert.Equal(-1.0 / 6, result[0]);
    }

    [Fact]
    public void KernelSumsRetainAnExponentialCorrectionWhenTheSquaredDistanceUnderflows()
    {
        // The squared distance 2^-1100 underflows. Scaling by the variance
        // makes the leading exponential correction representable.
        var variance = Math.ScaleB(1, 1000);
        var exponential = Kernels.SquaredExponential(variance, Math.ScaleB(1, 551));
        var result = new double[1];
        (exponential + Kernels.Linear(variance)).Cross(new([1], [1, 1]), new([-1], [1, 1]), result);
        Assert.Equal(-Math.ScaleB(1, -101), result[0]);
    }

    [Fact]
    public void KernelSumsWithModerateCancellationAllocateNothingAfterFlattening()
    {
        var kernel = Kernels.Constant(1e16) + Kernels.Linear(1);
        var x = new ReadOnlyTensorSpan<double>([1e8, 1], [1, 2]);
        var y = new ReadOnlyTensorSpan<double>([-1e8, 4e8, -5e7, 1], [2, 2]);
        var result = new double[2];
        kernel.Cross(x, y, result);

        var before = AllocationCounter.Start();
        for (var i = 0; i < 10; i++)
        {
            kernel.Cross(x, y, result);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal<double[]>([4e8, 5e15 + 1], result);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(200)]
    public void SumsWithSquaredExponentialsAllocateNothingAtAnyDistance(double range)
    {
        // Exact arithmetic allocates. Neither ties in the last place nor correlations
        // that round to zero or a subnormal value may require it.
        const int count = 64;
        var values = new double[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = range * i / count;
        }

        var kernel = Kernels.Constant(1) + Kernels.Linear(0.3) + Kernels.SquaredExponential(0.7, 0.9);
        var features = new ReadOnlyTensorSpan<double>(values, [count, 1]);
        var result = new double[count * count];
        kernel.Symmetric(features, result);

        var before = AllocationCounter.Start();
        kernel.Symmetric(features, result);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < count; j++)
            {
                var difference = (values[i] - values[j]) / 0.9;
                var expected = 1 + 0.3 * values[i] * values[j] + 0.7 * Math.Exp(-0.5 * difference * difference);
                Assert.Equal(expected, result[i * count + j], 1e-15 * expected);
            }
        }
    }

    [Fact]
    public void ACancelingAffinePartAllocatesNothingBesideALargerExponential()
    {
        // The rows of a two-level design give 1 + dot(x, y) = 0 exactly. The squared
        // exponential is far larger than any rounding error in that zero.
        var kernel = Kernels.Constant(1) + Kernels.Linear(1) + Kernels.SquaredExponential(1, 1);
        var x = new ReadOnlyTensorSpan<double>([1, 1, 1], [1, 3]);
        var y = new ReadOnlyTensorSpan<double>([1, -1, -1], [1, 3]);
        var result = new double[1];
        kernel.Cross(x, y, result);

        var before = AllocationCounter.Start();
        kernel.Cross(x, y, result);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(Math.Exp(-4), result[0]);
    }

    [Fact]
    public void ConstantPlusLinearRoundsTheSumOnce()
    {
        // The dot product alone rounds to 1 and loses nearly 2^-53. With the constant the
        // excess over 1 is almost 1.5 × 2^-53, which is nearer to the next double.
        var kernel = Kernels.Constant(Math.ScaleB(1, -54)) + Kernels.Linear(1);
        var x = new ReadOnlyTensorSpan<double>([1, 1], [1, 2]);
        var y = new ReadOnlyTensorSpan<double>([1, Math.ScaleB(1, -53) - Math.ScaleB(1, -80)], [1, 2]);
        var result = new double[1];
        kernel.Cross(x, y, result);
        Assert.Equal(Math.BitIncrement(1.0), result[0]);
    }

    [Fact]
    public void CancelingSumsOfSeveralVariancesKeepTheirRoundingErrors()
    {
        // Neither 0.1 + 0.2 nor the sum of the slopes is a double. After cancellation
        // the rounding error of that sum is millions of times the last place of the result.
        const double shrink = 1 - 1e-7;
        AssertNearest(Kernels.Constant(0.1) + Kernels.Constant(0.2) + Kernels.Linear(1), 1, -0.3 * shrink);
        AssertNearest(Kernels.Linear(0.1) + Kernels.Linear(0.2) + Kernels.Constant(0.3), 1, -shrink);

        static void AssertNearest(Kernel kernel, double x, double y)
        {
            var result = new double[1];
            kernel.Cross(new([x], [1, 1]), new([y], [1, 1]), result);
            // The residual accumulates the terms exactly and rounds once.
            Assert.Equal(kernel.CovarianceResidual(new([x, y], [2, 1]), 0, 1, [], []), result[0]);
        }
    }

    [Fact]
    public void AProductErrorSurvivesWhenTheScaledFeatureIsBarelyNormal()
    {
        // The variance times y is about 2^-1014. Its rounding error is subnormal,
        // but x is near 2^52 and lifts it back into view when the terms cancel.
        var kernel = Kernels.Constant(1.3012278260409784E-290) + Kernels.Linear(1.176313210826513);
        const double x = 3600056693920887;
        const double y = -3.072721398113007E-306;
        var result = new double[1];
        kernel.Cross(new([x], [1, 1]), new([y], [1, 1]), result);
        var exact = kernel.CovarianceResidual(new([x, y], [2, 1]), 0, 1, [], []);
        Assert.Equal(exact, result[0], 1e-15 * Math.Abs(exact));
    }

    [Fact]
    public void ASlopeErrorSurvivesWhenTheDotProductUnderflows()
    {
        // The slopes sum to 2^1023 + 2^970, which is not a double. The dot product is -2^-1075
        // and rounds to zero, but the lost part of the slope times it is -2^-105.
        var kernel = Kernels.Linear(Math.ScaleB(1, 1023)) + Kernels.Linear(Math.ScaleB(1, 970)) +
            Kernels.Constant(Math.ScaleB(1 + Math.ScaleB(1, -24), -52));
        var x = Math.ScaleB(1, -538);
        var y = -Math.ScaleB(1, -537);
        var result = new double[1];
        kernel.Cross(new([x], [1, 1]), new([y], [1, 1]), result);
        Assert.Equal(Math.ScaleB(1, -76) - Math.ScaleB(1, -105), result[0]);
        Assert.Equal(kernel.CovarianceResidual(new([x, y], [2, 1]), 0, 1, [], []), result[0]);
    }

    [Fact]
    public void ErrorsOfManyBarelyNormalProductsSurviveCancellation()
    {
        // Each product is close to 2^-1021 and loses 0.44 × 2^-1074. The last column cancels
        // all but about 2^-21 of the sum, which leaves the lost parts hundreds of units large.
        const int count = 1000;
        var x = new double[count + 1];
        var y = new double[count + 1];
        Array.Fill(x, Math.ScaleB(1 + Math.ScaleB(1, -30), -510));
        Array.Fill(y, Math.ScaleB(1 + Math.ScaleB(0.44, -22), -511));
        x[count] = -Math.ScaleB(count, -510);
        y[count] = Math.ScaleB(1 - Math.ScaleB(1, -21), -511);
        double[] features = [.. x, .. y];
        var kernel = Kernels.Linear(1);
        var result = new double[1];
        kernel.Cross(new(x, [1, count + 1]), new(y, [1, count + 1]), result);
        Assert.Equal(kernel.CovarianceResidual(new(features, [2, count + 1]), 0, 1, [], []), result[0]);
    }

    [Fact]
    public void GroupingAndTheOrderOfAffineTermsDoNotChangeASum()
    {
        // None of these variances, or their sums, is exact in binary.
        var constant = Kernels.Constant(0.1);
        var linear = Kernels.Linear(0.2);
        var smooth = Kernels.SquaredExponential(0.3, 0.7);
        var features = new ReadOnlyTensorSpan<double>([0.1, -0.4, 1.3, 2.9, -1.7, 0.6], [3, 2]);
        var expected = new double[9];
        var actual = new double[9];
        (constant + linear + smooth + constant + linear).Symmetric(features, expected);
        foreach (var kernel in new[]
        {
            constant + (linear + (smooth + (constant + linear))),
            (linear + constant) + smooth + (linear + constant),
            smooth + Kernels.Constant(0.2) + Kernels.Linear(0.4),
        })
        {
            kernel.Symmetric(features, actual);
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void WideLinearProductsAgreeAcrossDenseAndTransposedRows()
    {
        const int width = 436;
        var dense = new double[2 * width];
        var reversed = new double[2 * width];
        for (var i = 0; i < width; i++)
        {
            dense[i] = reversed[2 * i + 1] = 1;
            dense[width + i] = reversed[2 * i] = 0.9;
        }

        var kernel = Kernels.Linear(1);
        var x = new ReadOnlyTensorSpan<double>(dense, [2, width]);
        var y = new ReadOnlyTensorSpan<double>(reversed, [2, width], [1, 2]);
        var matrix = new double[4];
        var diagonal = new double[2];
        kernel.Symmetric(x, matrix);
        Assert.Equal<double[]>([width, width * 0.9, width * 0.9, 353.16], matrix);
        kernel.Diagonal(y, diagonal);
        Assert.Equal<double[]>([353.16, width], diagonal);
        kernel.Cross(x, y, matrix);
        Assert.Equal<double[]>([width * 0.9, width, 353.16, width * 0.9], matrix);
    }

    [Fact]
    public void LinearCompensatesForSummationAndBothProductRoundings()
    {
        var result = new double[1];
        var kernel = Kernels.Linear(1);
        kernel.Cross(new([1e16, 1, -1e16], [1, 3]), new([1, 1, 1], [1, 3]), result);
        Assert.Equal(1, result[0]);

        // (1 + d)(1 - d) rounds to 1, but the residual after subtracting 1 is representable.
        var d = Math.ScaleB(1, -27);
        kernel.Cross(new([1 + d, -1], [1, 2]), new([1 - d, 1], [1, 2]), result);
        Assert.Equal(-d * d, result[0]);

        // Scaling the first factor by the variance has the same rounding error.
        Kernels.Linear(1 + d).Cross(new([1 - d, 1, -1], [1, 3]), new([1, d, 1], [1, 3]), result);
        Assert.Equal(0, result[0]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.5)]
    [InlineData(double.Epsilon)]
    public void LinearRecoversResidualsLostWithinTheCompensation(double variance)
    {
        var linear = Kernels.Linear(variance);
        var x = new ReadOnlyTensorSpan<double>([1e40, 1e20, 1, -1e20, -1e40], [1, 5]);
        var y = new ReadOnlyTensorSpan<double>([1, 1, 1, 1, 1, 1, 1, -1, 1, 1], [2, 5]);
        var result = new double[2];
        linear.Cross(x, y, result);
        Assert.Equal<double[]>([variance, -variance], result);
        (linear + Kernels.Constant(0)).Cross(y, x, result);
        Assert.Equal<double[]>([variance, -variance], result);
    }

    [Fact]
    public void LinearRetriesEvenWhenTheCompensatedResidualIsNormal()
    {
        var result = new double[1];
        var x = new ReadOnlyTensorSpan<double>([1e40, 1e20, 1, -1e20, 3, -1e40], [1, 6]);
        Kernels.Linear(1).Cross(x, new([1, 1, 1, 1, 1, 1], [1, 6]), result);
        Assert.Equal(4, result[0]);
    }

    [Fact]
    public void LinearKeepsModerateCancellationAndSparseZerosAllocationFree()
    {
        var linear = Kernels.Linear(1);
        var x = new ReadOnlyTensorSpan<double>([1e8, 1, 0], [1, 3]);
        var y = new ReadOnlyTensorSpan<double>([1, -99_999_996, 0, 0, 0, 2], [2, 3]);
        var result = new double[2];
        linear.Cross(x, y, result);

        var before = AllocationCounter.Start();
        for (var i = 0; i < 10; i++)
        {
            linear.Cross(x, y, result);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal<double[]>([4, 0], result);
    }

    [Theory]
    [InlineData(1, 2, 1)]
    [InlineData(0.5, 4, 2)]
    [InlineData(2, 1, 0.5)]
    public void LinearCancelsOverflowingProductsInEitherFeatureOrder(double variance, double a, double b)
    {
        const double max = double.MaxValue;
        var x = new ReadOnlyTensorSpan<double>([max, -max, -max, max], [2, 2]);
        var y = new ReadOnlyTensorSpan<double>([a, b, b, a], [2, 2]);
        var result = new double[4];
        Kernels.Linear(variance).Cross(x, y, result);
        Assert.Equal<double[]>([max, -max, -max, max], result);
    }

    [Fact]
    public void LinearRetainsTinyTermsWhenOverflowingProductsCancel()
    {
        const double max = double.MaxValue;
        var result = new double[1];
        Kernels.Linear(2).Cross(new([double.Epsilon, max, -max], [1, 3]), new([0.5, max, max], [1, 3]), result);
        Assert.Equal(double.Epsilon, result[0]);
    }

    [Fact]
    public void LinearChecksTheCompleteSumForOverflow()
    {
        const double max = double.MaxValue;
        var kernel = Kernels.Linear(1);
        var result = new double[1];
        kernel.Cross(new([max, max, -max], [1, 3]), new([1, 1, 1], [1, 3]), result);
        Assert.Equal(max, result[0]);

        Assert.Throws<OverflowException>(() =>
            kernel.Cross(new([max, max, -max], [1, 3]), new([1, 1, 0.5], [1, 3]), result));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void LinearChecksForOverflowWhenTheCompensationLosesSmallTerms(double sign)
    {
        // Each t is lost when added to a separately. Together they bring
        // the four smaller terms to 2^970, the distance to the overflow midpoint.
        var a = Math.ScaleB(1, 969);
        var t = Math.ScaleB(1, 916);
        double[] x = [double.MaxValue, a, t, t, Math.BitDecrement(a - 2 * t)];
        double[] y = [sign, sign, sign, sign, sign];
        var kernel = Kernels.Linear(1);
        var result = new double[1];
        kernel.Cross(new(x, [1, 5]), new(y, [1, 5]), result);
        Assert.Equal(sign * double.MaxValue, result[0]);

        x[4] = a - 2 * t;
        Assert.Throws<OverflowException>(() => kernel.Cross(new(x, [1, 5]), new(y, [1, 5]), result));
    }

    [Fact]
    public void CrossUsesLogicalStridesAndRowMajorOutput()
    {
        double[] a = [0, 0, double.NaN, 3, 4, double.NaN];
        double[] b = [0, 3, 6, 0, 4, 8];
        var x = new ReadOnlyTensorSpan<double>(a, [2, 2], [3, 1]);
        var y = new ReadOnlyTensorSpan<double>(b, [3, 2], [1, 3]);
        var kernel = Kernels.SquaredExponential(variance: 3, lengthScale: 5);
        var cross = new double[6];
        kernel.Cross(x, y, cross);
        var near = 3 * Math.Exp(-0.5);
        var far = 3 * Math.Exp(-2);
        Assert.Equal(new double[] { 3, near, far, near, 3, near }, cross);
    }

    [Fact]
    public void SquaredExponentialTakesVarianceFirstAndStationaryCovarianceTakesLengthScaleFirst()
    {
        var kernel = Kernels.SquaredExponential(2, 3);
        var stationary = new StationaryCovariance(2, 3);
        var matrix = new double[4];
        kernel.Symmetric(new([0, 3], [2, 1]), matrix);

        Assert.Equal(2, matrix[0]);
        Assert.Equal(2 * Math.Exp(-0.5), matrix[1], 1e-15);
        Assert.Equal(3, stationary.Evaluate(0, 0));
        Assert.Equal(2, stationary.LengthScale);
    }

    [Fact]
    public void NamedArgumentsGiveBothSquaredExponentialKernelsTheSameCovariance()
    {
        var kernel = Kernels.SquaredExponential(variance: 2, lengthScale: 3);
        var stationary = new StationaryCovariance(lengthScale: 3, variance: 2);
        var matrix = new double[4];
        kernel.Symmetric(new([0, 3], [2, 1]), matrix);

        Assert.Equal(2, matrix[0]);
        Assert.Equal(matrix[0], stationary.Evaluate(0, 0));
        Assert.Equal(2 * Math.Exp(-0.5), matrix[1], 1e-15);
        Assert.Equal(matrix[1], stationary.Evaluate(0, 3), 1e-15);
    }

    [Fact]
    public void SquaredExponentialAllowsZeroVarianceAndStationaryCovarianceRejectsIt()
    {
        var kernel = Kernels.SquaredExponential(variance: 0, lengthScale: 3);
        double[] matrix = [1, 1, 1, 1];
        kernel.Symmetric(new([0, 3], [2, 1]), matrix);

        Assert.Equal<double[]>([0, 0, 0, 0], matrix);
        Assert.Throws<ArgumentOutOfRangeException>("variance",
            () => new StationaryCovariance(lengthScale: 3, variance: 0));
    }

    [Theory]
    [InlineData(1e-300)]
    [InlineData(1e200)]
    [InlineData(double.MaxValue)]
    public void SquaredExponentialScalesBeforeSquaring(double scale)
    {
        var features = new ReadOnlyTensorSpan<double>([-scale, scale], [2, 1]);
        var kernel = Kernels.SquaredExponential(variance: 2, lengthScale: scale);
        var covariance = new double[4];
        kernel.Symmetric(features, covariance);
        Assert.Equal(2 * Math.Exp(-2), covariance[1], 1e-15);
        Assert.Equal(covariance[1], covariance[2]);
        Assert.Equal(2, covariance[0]);
        Assert.Equal(2, covariance[3]);
    }

    [Theory]
    [InlineData(1, GaussianProcessKernel.SquaredExponential)]
    [InlineData(1, GaussianProcessKernel.Exponential)]
    [InlineData(1, GaussianProcessKernel.Matern32)]
    [InlineData(1, GaussianProcessKernel.Matern52)]
    [InlineData(3, GaussianProcessKernel.SquaredExponential)]
    [InlineData(3, GaussianProcessKernel.Exponential)]
    [InlineData(3, GaussianProcessKernel.Matern32)]
    [InlineData(3, GaussianProcessKernel.Matern52)]
    [InlineData(8, GaussianProcessKernel.SquaredExponential)]
    [InlineData(8, GaussianProcessKernel.Exponential)]
    [InlineData(8, GaussianProcessKernel.Matern32)]
    [InlineData(8, GaussianProcessKernel.Matern52)]
    [InlineData(9, GaussianProcessKernel.SquaredExponential)]
    [InlineData(9, GaussianProcessKernel.Exponential)]
    [InlineData(9, GaussianProcessKernel.Matern32)]
    [InlineData(9, GaussianProcessKernel.Matern52)]
    [InlineData(20, GaussianProcessKernel.SquaredExponential)]
    [InlineData(20, GaussianProcessKernel.Exponential)]
    [InlineData(20, GaussianProcessKernel.Matern32)]
    [InlineData(20, GaussianProcessKernel.Matern52)]
    public void ADistanceKernelGivesAPairTheSameBitsAloneAndInAMatrix(int width, GaussianProcessKernel family)
    {
        // No vector holds eleven rows exactly, so each matrix has rows of both kinds.
        const int rows = 11;
        var values = RandomRows(rows, width);
        var transposed = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            transposed[i % width * rows + i / width] = values[i];
        }

        var x = new ReadOnlyTensorSpan<double>(values, [rows, width]);
        var columns = new ReadOnlyTensorSpan<double>(transposed, [rows, width], width == 1 ? [1, 0] : [1, rows]);
        var kernel = new DistanceKernel(1.3, 0.7, family);
        var symmetric = new double[rows * rows];
        var cross = new double[rows * rows];
        var copied = new double[rows * rows];
        kernel.Symmetric(x, symmetric);
        kernel.Cross(x, x, cross);
        kernel.Cross(columns, columns, copied);
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < rows; j++)
            {
                var alone = kernel.Evaluate(values.AsSpan(i * width, width), values.AsSpan(j * width, width));
                Assert.Equal(alone, symmetric[i * rows + j]);
                Assert.Equal(alone, cross[i * rows + j]);
                Assert.Equal(alone, copied[i * rows + j]);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(20)]
    public void SquaredDistancesHaveTheSameBitsInVectorsOfEveryWidth(int width)
    {
        const int rows = 19;
        var values = RandomRows(rows, width);
        var kernel = new DistanceKernel(1, 0.7, GaussianProcessKernel.SquaredExponential);
        Check<Vector128<double>, Lanes128>(18);
        Check<Vector256<double>, Lanes256>(16);
        Check<Vector512<double>, Lanes512>(16);

        void Check<TVector, TLanes>(int count) where TVector : struct where TLanes : IDoubleLanes<TVector>
        {
            var x = values.AsSpan(0, width);
            var distances = new double[rows];
            Assert.Equal(count, kernel.SquaredDistances<TVector, TLanes>(x, values, distances));
            for (var j = 0; j < count; j++)
            {
                Assert.Equal(kernel.SquaredDistance(x, values.AsSpan(j * width, width)), distances[j]);
            }
        }
    }

    // The magnitudes vary, so that the sum of the squares loses digits and has to recover them.
    private static double[] RandomRows(int rows, int width)
    {
        var random = new Philox(17);
        var values = new double[rows * width];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (random.NextDouble() - 0.5) * Math.ScaleB(1, -4 * (i % 7));
        }

        return values;
    }

    [Fact]
    public void SquaredExponentialMeasuresOppositeExtremesInEveryLane()
    {
        // The difference overflows, but the two quotients by the length scale differ by 2.
        const int rows = 9;
        var values = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            values[i] = i % 3 == 0 ? double.MaxValue : -double.MaxValue;
        }

        var covariance = new double[rows * rows];
        Kernels.SquaredExponential(1, double.MaxValue).Symmetric(new(values, [rows, 1]), covariance);
        for (var i = 0; i < covariance.Length; i++)
        {
            Assert.Equal(values[i / rows] == values[i % rows] ? 1 : Math.Exp(-2), covariance[i]);
        }
    }

    [Fact]
    public void KernelScaleKeepsRepresentableCovariancesAtExtremeInputs()
    {
        var result = new double[1];
        Kernels.Linear(1e-200).Diagonal(new([1e200], [1, 1]), result);
        Assert.Equal(1, result[0] / 1e200, 1e-14);
        Kernels.Linear(1e200).Diagonal(new([1e-200], [1, 1]), result);
        Assert.Equal(1, result[0] / 1e-200, 1e-14);
        Kernels.SquaredExponential(1e300, 1).Cross(new([40], [1, 1]), new([0], [1, 1]), result);
        Assert.Equal(Math.Log(1e300) - 800, Math.Log(result[0]), 1e-12);
    }

    [Fact]
    public void SubnormalIntermediateDoesNotRoundAwayFeatureBits()
    {
        const double a = 100_000_000.25;
        const double b = 90_000_000;
        var kernel = Kernels.Linear(double.Epsilon);
        var x = new ReadOnlyTensorSpan<double>([a, b], [2, 1]);
        var y = new ReadOnlyTensorSpan<double>([b, a], [2, 1]);
        var aa = Math.ScaleB(a * a, -1074);
        var ab = Math.ScaleB(a * b, -1074);
        var bb = Math.ScaleB(b * b, -1074);
        var result = new double[4];
        kernel.Symmetric(x, result);
        Assert.Equal<double[]>([aa, ab, ab, bb], result);
        kernel.Cross(y, x, result);
        Assert.Equal<double[]>([ab, bb, aa, ab], result);

        // A subnormal feature can produce the same intermediate even for ordinary variance.
        var small = new ReadOnlyTensorSpan<double>([double.Epsilon], [1, 1]);
        var large = new ReadOnlyTensorSpan<double>([double.MaxValue], [1, 1]);
        var expected = (double.Epsilon * double.MaxValue) * 1.5;
        Kernels.Linear(1.5).Cross(small, large, result.AsSpan(0, 1));
        Kernels.Linear(1.5).Cross(large, small, result.AsSpan(1, 1));
        Assert.Equal(expected, result[0]);
        Assert.Equal(expected, result[1]);
    }

    [Fact]
    public void WideLinearDiagonalPreservesBitsBelowTheRangeOfAnIndividualProduct()
    {
        var result = new double[1];
        var kernel = Kernels.Linear(1);
        var value = 1 + Math.ScaleB(1, -23);
        var row = Enumerable.Repeat(Math.ScaleB(value, -515), 512).ToArray();
        kernel.Diagonal(new(row, [1, row.Length]), result);
        Assert.Equal(Math.ScaleB(value * value, -1021), result[0]);

        Array.Fill(row, Math.ScaleB(1, -540));
        kernel.Diagonal(new(row, [1, 64]), result);
        Assert.Equal(double.Epsilon, result[0]);
    }

    [Fact]
    public void AllowsEmptyRowsAndZeroVariance()
    {
        var empty = new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [0, 1]);
        var row = new ReadOnlyTensorSpan<double>([double.MaxValue], [1, 1]);
        var kernel = Kernels.Linear(0) + Kernels.SquaredExponential(0, 1);
        kernel.Symmetric(empty, []);
        kernel.Diagonal(empty, []);
        kernel.Cross(row, empty, []);
        var result = new double[1];
        kernel.Symmetric(row, result);
        Assert.Equal(0, result[0]);
        Assert.Throws<OverflowException>(() => Kernels.Linear(1).Symmetric(
            new ReadOnlyTensorSpan<double>([double.MaxValue], [1, 1]), result));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.PositiveInfinity)]
    public void RejectsInvalidParameters(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("variance", () => Kernels.Constant(value));
        Assert.Throws<ArgumentOutOfRangeException>("variance", () => Kernels.Linear(value));
        Assert.Throws<ArgumentOutOfRangeException>("variance", () => Kernels.SquaredExponential(value, 1));
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Kernels.SquaredExponential(1, value));
    }

    [Fact]
    public void RejectsIncompatibleInputsAndDestinations()
    {
        var kernel = Kernels.Constant(1);
        Assert.Throws<ArgumentNullException>("left", () => Kernels.Sum(null!, kernel));
        Assert.Throws<ArgumentNullException>("right", () => Kernels.Sum(kernel, null!));
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Kernels.SquaredExponential(1, 0));
        Assert.Throws<ArgumentException>("features", () => kernel.Symmetric(new([1], [1]), new double[1]));
        Assert.Throws<ArgumentException>("features", () =>
            kernel.Diagonal(new(Array.Empty<double>(), [2, 0]), new double[2]));
        Assert.Throws<ArgumentException>("y", () => kernel.Cross(new([1], [1, 1]), new([1, 2], [1, 2]), new double[1]));
        Assert.Throws<ArgumentException>("destination", () => kernel.Symmetric(new([1, 2], [2, 1]), new double[3]));
        Assert.Throws<ArgumentException>("destination", () => kernel.Diagonal(new([1, 2], [2, 1]), new double[3]));
        var error = Assert.Throws<ArgumentException>("y", () => kernel.Cross(
            new([1], [1, 1]), new([1, double.NaN], [2, 1]), new double[2]));
        Assert.Contains("[1, 0]", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CovarianceResidualCombinesProjectionsBeforeRounding()
    {
        var x = new ReadOnlyTensorSpan<double>([1e150, 1, double.NaN, 1e150, -2], [2, 2], [3, 1]);
        var kernel = Kernels.Linear(1) + Kernels.Constant(0.5);
        Assert.Equal(1.5, kernel.CovarianceResidual(x, 0, 0, [1e150], [1e150]));
        Assert.Equal(-1.5, kernel.CovarianceResidual(x, 0, 1, [1e150], [1e150]));
        Assert.Equal(-0.5, kernel.CovarianceResidual(x, 1, 0, [1e150, 1], [1e150, -1]));

        var root = Math.ScaleB(1, 512);
        var max = Kernels.Constant(double.MaxValue);
        // The signed residual is preserved. Only the model decides whether to clamp it.
        Assert.Equal(-Math.ScaleB(1, 971), max.CovarianceResidual(x, 0, 0, [root], [root]));
        Assert.Equal(-Math.ScaleB(1, 971) - Math.ScaleB(1, 1022),
            max.CovarianceResidual(x, 0, 0, [root, root / 2], [root, root / 2]));
        Assert.Throws<OverflowException>(() =>
            max.CovarianceResidual(new([1], [1, 1]), 0, 0, [root, root], [root, root]));
    }

    [Fact]
    public void CovarianceResidualValidatesTheSelectedRowsAndProjectionVectors()
    {
        var kernel = Kernels.Linear(1);
        Assert.Throws<ArgumentOutOfRangeException>("secondRow", () =>
            kernel.CovarianceResidual(new([1], [1, 1]), 0, 1, [1], [1]));
        var row = Assert.Throws<ArgumentOutOfRangeException>("firstRow", () =>
            kernel.CovarianceResidual(new([1], [1, 1]), -1, 0, [1], [1]));
        Assert.Equal(-1, row.ActualValue);
        var feature = Assert.Throws<ArgumentException>("features", () =>
            kernel.CovarianceResidual(new([1, 2, 3, double.NaN], [2, 2]), 0, 1, [1], [1]));
        Assert.Contains("[1, 1]", feature.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("secondProjection", () =>
            kernel.CovarianceResidual(new([1], [1, 1]), 0, 0, [1], [1, 2]));
        Assert.Throws<ArgumentException>("firstProjection", () =>
            kernel.CovarianceResidual(new([1], [1, 1]), 0, 0, [double.NaN], [1]));
        Assert.Throws<ArgumentException>("secondProjection", () =>
            kernel.CovarianceResidual(new([1], [1, 1]), 0, 0, [1], [double.PositiveInfinity]));
    }

    [Theory]
    [InlineData(0, -1)]
    [InlineData(-1040, -1)]
    [InlineData(512, -580)]
    public void CrossProductCombinesUnroundedTermsBeforeApplyingTheFinalScale(int variancePower, int targetPower)
    {
        var scale = Math.ScaleB(1, variancePower);
        var target = Math.ScaleB(1, targetPower);
        var matrix = new ReadOnlyTensorSpan<double>([scale, 0, 0, scale], [2, 2]);
        var weights = CholeskyFactorization.Create(matrix).SolveScaled([target, target]);
        var kernel = Kernels.Linear(scale);
        var x = new ReadOnlyTensorSpan<double>([1e16, 1, -1e16, 3, 0, 0, 1, 2], [4, 2]);
        var y = new ReadOnlyTensorSpan<double>([1, 1, -1, 1], [2, 2]);
        var rounded = new double[8];
        var cross = new double[8];
        var product = new double[4];
        kernel.Cross(x, y, rounded);
        kernel.CrossAndMultiply(x, y, weights, cross, product);

        // Each weight is target / scale. The first coordinates cancel and the
        // second ones survive, even when lost in the returned covariance matrix.
        Assert.Equal(rounded, cross);
        Assert.Equal<double[]>([2 * target, 6 * target, 0, 4 * target], product);
    }

    [Fact]
    public void OrdinaryCrossProductsReuseTheVectorizedDotProductWithoutAllocating()
    {
        var matrix = new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]);
        var weights = CholeskyFactorization.Create(matrix).SolveScaled([1, -1]);
        var kernel = Kernels.Linear(1);
        var x = new ReadOnlyTensorSpan<double>([1e8, 99_999_996, 3, 1], [2, 2]);
        var cross = new double[4];
        var product = new double[2];
        kernel.CrossAndMultiply(x, matrix, weights, cross, product);

        var before = AllocationCounter.Start();
        for (var i = 0; i < 10; i++)
        {
            kernel.CrossAndMultiply(x, matrix, weights, cross, product);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal<double[]>([4, 2], product);
    }

    // The last value is from arithmetic with 80 digits.
    [Theory]
    [InlineData(1, 23.1, 1, 1.8084240588695486e-117, 388, -20, 1.0872729680505103e-13)]
    [InlineData(4, 23.1, 1, 1.8084240588695486e-117, 388, -20, 1.0872729680505103e-13)]
    [InlineData(1, 0.3, 0.5, 2.3077991039663925, 0, -22, 8.198949947821768e-15)]
    public void CrossProductsAreExactWhereTheTermsOfACovarianceCancel(int count, double a, double t, double linear,
        int weightPower, int differencePower, double expected)
    {
        // The linear term cancels all but a small part of the squared exponential in each covariance, and rounding
        // changes that part. Swapping the first two features swaps the rows and leaves the query unchanged, so the
        // covariances are equal.
        var kernel = Enumerable.Repeat(Kernels.SquaredExponential(1.0 / count, 1), count)
            .Aggregate(Kernels.Linear(linear), (sum, term) => sum + term);
        var y = new ReadOnlyTensorSpan<double>([a, 0.1, t, 0.1, a, t], [2, 3]);
        var query = new ReadOnlyTensorSpan<double>([0, 0, -t], [1, 3]);
        var identity = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]));
        var weight = Math.ScaleB(1, weightPower);
        var cross = new double[2];
        var product = new double[1];
        kernel.CrossAndMultiply(query, y, identity.SolveScaled([weight, -weight]), cross, product);
        Assert.Equal(0, product[0]);

        var uneven = identity.SolveScaled([weight, -weight * (1 - Math.ScaleB(1, differencePower))]);
        kernel.CrossAndMultiply(query, y, uneven, cross, product);
        Assert.Equal(expected, product[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SmallDifferencesInManyFeaturesAreNotLostBesideALargeOne(bool largeFirst)
    {
        // Each small square is less than half the spacing of doubles at 32², but 65,536 of them add 25 × 2^-32.
        var x = new double[65537];
        Array.Fill(x, Math.ScaleB(5, -24));
        x[largeFirst ? 0 : ^1] = 32;
        var result = new double[1];
        Kernels.SquaredExponential(1, 1).Cross(new(x, [1, x.Length]), new(new double[x.Length], [1, x.Length]), result);

        // From arithmetic with 80 digits.
        const double Expected = 4.3774910243128756e-223;
        Assert.Equal(Expected, result[0], Expected * 1e-12);

        // An infinite distance is still a zero covariance.
        x[0] = 1e200;
        Kernels.SquaredExponential(1, 1).Cross(new(x, [1, x.Length]), new(new double[x.Length], [1, x.Length]), result);
        Assert.Equal(0, result[0]);
    }

    [Fact]
    public void CrossProductsDoNotDependOnTheOrderOfManyFeaturesWhereTermsCancel()
    {
        // The rows differ only in the order of their features, and the query treats those features alike.
        const int count = 4098;
        var small = Math.ScaleB(5, -24);
        var y = new double[2 * count];
        Array.Fill(y, small);
        (y[0], y[count - 1], y[^2], y[^1]) = (32, 1, 32, 1);
        var query = new double[count];
        query[^1] = -1;
        var kernel = Kernels.SquaredExponential(Math.Exp(514), 1) + Kernels.Linear(1 - Math.ScaleB(1, -10));
        var weight = Math.ScaleB(1, 26);
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]))
            .SolveScaled([weight, 2048 - weight]);
        var cross = new double[2];
        var product = new double[1];
        kernel.CrossAndMultiply(new(query, [1, count]), new(y, [2, count]), weights, cross, product);

        // From arithmetic with 80 digits. A product that is accepted without refinement can have an error of 2^-14.
        Assert.Equal(1.9999996274710519, product[0], 1e-4);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)] // Every product is tiny, but only because the query is far away.
    public void CrossProductsOfAMixedKernelAllocateNothingWithoutCancellation(double distance)
    {
        var identity = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]));
        var weights = identity.SolveScaled([1, 2]);
        var kernel = Kernels.SquaredExponential(1, 1) + Kernels.Linear(0.5);
        var x = new ReadOnlyTensorSpan<double>([distance == 0 ? -0.5 : 0, distance], [1, 2]);
        var y = new ReadOnlyTensorSpan<double>([1, 0, 0.5, 0], [2, 2]);
        var cross = new double[2];
        var product = new double[1];
        kernel.CrossAndMultiply(x, y, weights, cross, product);

        var before = AllocationCounter.Start();
        kernel.CrossAndMultiply(x, y, weights, cross, product);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        var expected = cross[0] + 2 * cross[1];
        Assert.True(expected > 0);
        Assert.Equal(expected, product[0], expected * 1e-15);
    }

    [Theory]
    [InlineData(8, 1e308, 0.75)]
    [InlineData(8, 1, 7.5e307)]
    [InlineData(1, 6, 1e308)] // One term is enough.
    public void CrossProductsOfAMixedKernelAllocateNothingNearTheLargestDouble(int count, double variance, double target)
    {
        // The terms of the product sum to more than the largest double, but the product does not.
        var identity = new double[count * count];
        var targets = new double[count];
        var rows = new double[count];
        Array.Fill(rows, 0.7);
        Array.Fill(targets, target);
        for (var i = 0; i < count; i++)
        {
            identity[i * count + i] = 1;
        }

        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(identity, [count, count]))
            .SolveScaled(targets);
        var kernel = Kernels.SquaredExponential(variance, 1) + Kernels.Linear(variance);
        var x = new ReadOnlyTensorSpan<double>([-0.7], [1, 1]);
        var y = new ReadOnlyTensorSpan<double>(rows, [count, 1]);
        var cross = new double[count];
        var product = new double[1];
        kernel.CrossAndMultiply(x, y, weights, cross, product);

        var before = AllocationCounter.Start();
        kernel.CrossAndMultiply(x, y, weights, cross, product);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(1, product[0] / target / (count * cross[0]), 1e-15);
    }

    [Fact]
    public void CrossProductsAllocateNothingWhenDistantTermsRoundToZero()
    {
        // Most pairs are over 40 length scales apart. Exact arithmetic allocates, and
        // terms this small cannot change the product.
        const int count = 32;
        var values = new double[count];
        var identity = new double[count * count];
        var targets = new double[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = 10 * i;
            identity[i * count + i] = 1;
            targets[i] = i + 1;
        }

        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(identity, [count, count]))
            .SolveScaled(targets);
        var kernel = Kernels.SquaredExponential(1, 1);
        var features = new ReadOnlyTensorSpan<double>(values, [count, 1]);
        var cross = new double[count * count];
        var product = new double[count];
        kernel.CrossAndMultiply(features, features, weights, cross, product);

        var before = AllocationCounter.Start();
        kernel.CrossAndMultiply(features, features, weights, cross, product);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(0, cross[count - 1]);
        // The nearest neighbors contribute exp(-50), which is below the rounding error.
        Assert.Equal(targets, product);
    }

    [Fact]
    public void CrossProductsAllocateNothingWhenOnlyTheWeightsAreSmall()
    {
        // Every covariance is exp(-512) and every product is normal, so nothing is lost.
        const int count = 32;
        var identity = new double[count * count];
        var targets = new double[count];
        var far = new double[count];
        Array.Fill(targets, Math.ScaleB(1, -281));
        Array.Fill(far, 32);
        for (var i = 0; i < count; i++)
        {
            identity[i * count + i] = 1;
        }

        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(identity, [count, count]))
            .SolveScaled(targets);
        var kernel = Kernels.SquaredExponential(1, 1);
        var x = new ReadOnlyTensorSpan<double>(new double[count], [count, 1]);
        var y = new ReadOnlyTensorSpan<double>(far, [count, 1]);
        var cross = new double[count * count];
        var product = new double[count];
        kernel.CrossAndMultiply(x, y, weights, cross, product);

        var before = AllocationCounter.Start();
        kernel.CrossAndMultiply(x, y, weights, cross, product);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        // Without SIMD the 32 terms are added one at a time, and each addition rounds.
        var expected = Math.ScaleB(Math.Exp(-512), 5 - 281);
        var tolerance = expected * count * Math.ScaleB(1, -53);
        Assert.All(product, value => Assert.Equal(expected, value, tolerance));
    }

    [Fact]
    public void CrossProductKeepsTheSumOfManyTermsBelowTheNormalRange()
    {
        // The 1,024 small terms add up to 621 × 2^-1074. A weight of 2^1023 makes that
        // visible beside the constant, although no term is as large as 2^-1074.
        var (terms, _) = GroupedSums(Kernels.SquaredExponential(double.Epsilon, 1), 1024);
        var kernel = Kernels.Constant(Math.ScaleB(1, -1019)) + terms;
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1], [1, 1]))
            .SolveScaled([Math.ScaleB(1, 1023)]);
        var cross = new double[1];
        var product = new double[1];
        kernel.CrossAndMultiply(new([0], [1, 1]), new([1], [1, 1]), weights, cross, product);
        Assert.Equal(16 + Math.ScaleB(Math.Exp(-0.5), -41), product[0]);
    }

    [Fact]
    public void CrossProductRestoresTheBitsOfSubnormalTermsUnderLargeWeights()
    {
        // The first entry, 1.25 × 2^-1074, rounds to 2^-1074. Weights of 2^900 make the lost
        // quarter visible beside the second term, although the rounded dot product is normal.
        var scale = Math.ScaleB(1, 900);
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]))
            .SolveScaled([scale, scale]);
        var x = new ReadOnlyTensorSpan<double>([Math.ScaleB(1.25, -537)], [1, 1]);
        var y = new ReadOnlyTensorSpan<double>([Math.ScaleB(1, -537), Math.ScaleB(1, -493)], [2, 1]);
        var cross = new double[2];
        var product = new double[1];
        Kernels.Linear(1).CrossAndMultiply(x, y, weights, cross, product);
        Assert.Equal<double[]>([double.Epsilon, Math.ScaleB(1.25, -1030)], cross);
        Assert.Equal(Math.ScaleB(1.25 + Math.ScaleB(1.25, -44), -130), product[0]);
    }

    [Fact]
    public void CrossProductCombinesBothExponentsAndPreservesTheStoredCovariance()
    {
        var scale = Math.ScaleB(1, -1060);
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([scale], [1, 1]));
        var weights = factor.SolveScaled([Math.ScaleB(1, -16)]);
        var x = new ReadOnlyTensorSpan<double>([1, double.NaN, -Math.ScaleB(1, -25), double.NaN], [2, 1], [2, 0]);
        var y = new ReadOnlyTensorSpan<double>([1], [1, 1]);
        var cross = new double[2];
        var product = new double[2];
        Kernels.Linear(scale).CrossAndMultiply(x, y, weights, cross, product);
        Assert.Equal<double[]>([scale, 0], cross);
        Assert.Equal<double[]>([Math.ScaleB(1, -16), -Math.ScaleB(1, -41)], product);
    }

    [Fact]
    public void CrossAndMultiplyRequiresTheRequestedCrossMatrixToBeRepresentable()
    {
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([4], [1, 1])).SolveScaled([1]);
        // The product 5e307 is finite, but the requested cross entry 2e308 is not.
        Assert.Throws<OverflowException>(() => Kernels.Linear(1).CrossAndMultiply(
            new([1e308], [1, 1]), new([2], [1, 1]), weights, new double[1], new double[1]));
    }

    [Fact]
    public void CrossProductValidatesBothBuffersAndWeightsBeforeWriting()
    {
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<int>([1], [1, 1])).SolveScaled([2]);
        var k = Kernels.Linear(1);
        double[] x = [1, 2], y = [3], cross = [-1, -1];
        Assert.Throws<ArgumentNullException>("weights", () =>
            k.CrossAndMultiply(new(x, [2, 1]), new(y, [1, 1]), null!, cross, new double[2]));
        Assert.Throws<ArgumentException>("weights", () =>
            k.CrossAndMultiply(new(y, [1, 1]), new(x, [2, 1]), weights, cross, new double[1]));
        Assert.Throws<ArgumentException>("product", () =>
            k.CrossAndMultiply(new(x, [2, 1]), new(y, [1, 1]), weights, cross, new double[1]));
        Assert.Throws<ArgumentException>("product", () =>
            k.CrossAndMultiply(new(x, [2, 1]), new(y, [1, 1]), weights, cross, cross));
        Assert.Throws<ArgumentException>("product", () =>
            k.CrossAndMultiply(new(x, [2, 1]), new(y, [1, 1]), weights, cross, x));
        Assert.Throws<ArgumentException>("product", () =>
            k.CrossAndMultiply(new(x, [1, 1]), new(y, [1, 1]), weights, cross.AsSpan(0, 1), y));
        Assert.Equal<double[]>([-1, -1], cross);
        Assert.Equal<double[]>([1, 2], x);
        Assert.Equal(3, y[0]);
    }

    [Fact]
    public void ChecksLogicalOverlapBeforeWritingAndAllowsPadding()
    {
        var kernel = Kernels.Linear(1);
        double[] values = [2, 0, 0, 3, 0, 0];
        Assert.Throws<ArgumentException>("destination", () =>
            kernel.Diagonal(new(values, [2, 1], [3, 0]), values.AsSpan(2, 2)));
        Assert.Throws<ArgumentException>("destination", () =>
            kernel.Cross(new([1], [1, 1]), new(values, [2, 1], [3, 0]), values.AsSpan(2, 2)));
        Assert.Equal(new double[] { 2, 0, 0, 3, 0, 0 }, values);
        kernel.Diagonal(new(values, [2, 1], [3, 0]), values.AsSpan(1, 2));
        Assert.Equal(new double[] { 2, 4, 9, 3, 0, 0 }, values);
    }
}
