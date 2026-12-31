// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.GaussianProcesses;

public sealed class KernelPlanTests
{
    // Each squaring doubles the number of factors, while adding just one operation.
    private static Kernel SquareRepeatedly(Kernel kernel, int count)
    {
        for (var i = 0; i < count; i++)
        {
            kernel *= kernel;
        }

        return kernel;
    }

    [Fact]
    public void ASharedFactorKeepsTheBitsLostByRoundingItsSquare()
    {
        var unit = SquareRepeatedly(Kernels.Constant(1), 40);
        var factor = Kernels.Constant(0.1);
        var square = factor * factor;
        var expected = ExactProductSum.FromFixedPoint(1, 0);
        for (var i = 0; i < 4; i++)
        {
            expected.Multiply(0.1);
        }

        var rounded = square.Evaluate([0], [1]);
        Assert.NotEqual(rounded * rounded, expected.GetSum());
        Assert.Equal(expected.GetSum(), (unit * square * square).Evaluate([0], [1]));
        Assert.Equal(expected.GetSum(), (unit * (factor * (factor * square))).Evaluate([0], [1]));
    }

    [Fact]
    public void OppositeExponentsCanExceedTheRangeOfAnInteger()
    {
        var large = SquareRepeatedly(Kernels.Constant(2), 40);
        var small = SquareRepeatedly(Kernels.Constant(0.5), 40);
        var unit = small * large;
        Assert.Equal(1, unit.Evaluate([0], [1]));
        Assert.Equal(1, unit.ExactCovariance([0], [1]).GetSum());
        Assert.True(unit.TryGetVariance(out var variance));
        Assert.Equal(1, variance.GetSum());
        Assert.Equal(0, small.Evaluate([0], [1]));
        Assert.Throws<OverflowException>(() => large.Diagonal(new([1], [1, 1]), new double[1]));
        Assert.Equal(0, (large * Kernels.Constant(0)).Evaluate([0], [1]));
        var outside = SquareRepeatedly(Kernels.Constant(2), 31);
        Assert.Throws<OverflowException>(() => outside.ExactCovariance([0], [1]));
    }

    [Fact]
    public void RegroupingKeepsAUnitAfterCancellationAcrossAWideExponentGap()
    {
        var unit = Kernels.Constant(1);
        // Check the allocation cost at a smaller gap before trying an exponent
        // beyond the range of an int.
        foreach (var count in new[] { 22, 40 })
        {
            var large = SquareRepeatedly(Kernels.Constant(2), count);
            var negative = large * Kernels.Linear(1);
            var shared = negative + unit;
            var result = new double[1];
            foreach (var kernel in new[] { (large + negative) + unit, large + shared, (unit + large) + negative })
            {
                var bytes = AllocationCounter.Allocated(() =>
                {
                    kernel.Cross(new([1], [1, 1]), new([-1], [1, 1]), result);
                    return result;
                });

                Assert.Equal(1, result[0]);
                Assert.InRange(bytes, 0, 128 * 1024);
                Assert.Equal(1, kernel.ExactCovariance([1], [-1]).GetSum());
            }

            Assert.True((large + negative).IsZero([1], [-1]));
            // One use of the shared sum must not change the other.
            Assert.Equal(2, ((large + shared) + shared + large).Evaluate([1], [-1]));
        }
    }

    [Fact]
    public void ADiscardedTermCanDecideAMidpointInEitherDirection()
    {
        var small = SquareRepeatedly(Kernels.Constant(0.5), 40);
        var half = Kernels.Constant(double.Epsilon) * Kernels.Constant(0.5);
        var negative = small * Kernels.Linear(1);
        Assert.Equal(double.Epsilon, (half + small).Evaluate([1], [-1]));
        Assert.Equal(0, (half + negative).Evaluate([1], [-1]));

        var midpoint = Kernels.Constant(1) + Kernels.Constant(Math.ScaleB(1, -53));
        Assert.Equal(Math.BitIncrement(1), (midpoint + small).Evaluate([1], [-1]));
        Assert.Equal(1, (midpoint + negative).Evaluate([1], [-1]));
    }

    [Fact]
    public void RaisingANearUnitCorrelationToALargePowerRecoversTheDecay()
    {
        var exponential = SquareRepeatedly(Kernels.Exponential(1, 1), 80);
        Assert.Equal(Math.Exp(-1), exponential.Evaluate([0], [Math.ScaleB(1, -80)]));
    }

    [Fact]
    public void AProductCanAmplifyTheDifferenceOfTwoNearlyEqualCorrelations()
    {
        // The first distance in length-scale units is 1 - 2^-1200 and the second is 1.
        // Subtract the correlations and multiply by 2^1200. The result rounds to exp(-1).
        var scale = Math.ScaleB(1, 600);
        var a = Kernels.Exponential(1, scale).OnColumns([0]);
        var b = Kernels.Exponential(1, scale).OnColumns([1]) * Kernels.Linear(1).OnColumns([2]);
        var unit = SquareRepeatedly(Kernels.Constant(1), 20);
        var factor = Kernels.Constant(scale);
        var kernel = (a + b) * factor * factor * unit;
        Assert.Equal(Math.Exp(-1), kernel.Evaluate([scale, scale, 1], [Math.ScaleB(1, -600), 0, -1]));
    }

    [Fact]
    public void RegroupingASumPreservesTheLastBitAfterCancellation()
    {
        var unit = SquareRepeatedly(Kernels.Constant(1), 20);
        var positive = Kernels.Constant(double.MaxValue);
        var negative = Kernels.Linear(double.MaxValue) * unit;
        var tiny = Kernels.Constant(double.Epsilon);
        var half = tiny * Kernels.Constant(0.5);
        var a = positive + (tiny + half) + negative;
        var b = positive + (tiny + (half + negative));
        Assert.Equal(2 * double.Epsilon, a.Evaluate([1], [-1]));
        Assert.Equal(2 * double.Epsilon, b.Evaluate([1], [-1]));
        Assert.Equal(0, (positive + half + negative).Evaluate([1], [-1]));
    }

    [Fact]
    public void SharingDependsOnTheEffectiveOrderOfColumns()
    {
        var kernel = Kernels.Linear(1).OnColumns([0]);
        for (var i = 0; i < 35; i++)
        {
            kernel = kernel.OnColumns([1, 0]) + kernel.OnColumns([0, 1]);
        }

        var scale = Math.ScaleB(1, 34);
        var features = new ReadOnlyTensorSpan<double>([2, 3, -1, 4], [2, 2]);
        var matrix = new double[4];
        kernel.Symmetric(features, matrix);
        Assert.Equal<double[]>([13 * scale, 10 * scale, 10 * scale, 17 * scale], matrix);
        Assert.True(kernel.CanBeNegative);
        Assert.False(kernel.TryGetVariance(out _));
        Assert.True(kernel.IsZero([1, 1], [1, -1]));
    }

    [Fact]
    public void AWeightedRowRetainsDifferencesLostInTheCrossCovarianceMatrix()
    {
        var scale = Math.ScaleB(1, 600);
        var kernel = Kernels.SquaredExponential(1, scale) * SquareRepeatedly(Kernels.Constant(1), 20);
        var diagonal = Math.ScaleB(1, -1000);
        var rhs = Math.ScaleB(1, 200);
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([diagonal, 0, 0, diagonal], [2, 2]))
            .SolveScaled([rhs, -rhs]);
        var cross = new double[2];
        var product = new double[1];
        kernel.CrossAndMultiply(new([2 * scale], [1, 1]), new([Math.ScaleB(1, -600), 0], [2, 1]),
            weights, cross, product);
        Assert.Equal(cross[0], cross[1]);
        Assert.Equal(0.2706705664732254, product[0]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALongSequenceOfDistinctDistancesKeepsInputOrderAndReusesStorage(bool product)
    {
        var terms = Enumerable.Range(1, 2048).Select(i => Kernels.Exponential(1, i)).ToArray();
        Kernel Combine(Kernel a, Kernel b) => product ? a * b : a + b;

        var left = terms.Aggregate(Combine);
        var right = terms[^1];
        for (var i = terms.Length - 2; i >= 0; i--)
        {
            right = Combine(terms[i], right);
        }

        var x = new double[] { 0 };
        var y = new double[] { 1 };
        var result = new double[1];
        var bytes = AllocationCounter.Allocated(() =>
        {
            left.Cross(new(x, [1, 1]), new(y, [1, 1]), result);
            return result;
        });
        Assert.Equal(right.Evaluate(x, y), result[0]);
        var reference = product ? Math.Exp(-terms.Select((_, i) => 1.0 / (i + 1)).Sum())
            : terms.Select((_, i) => Math.Exp(-1.0 / (i + 1))).Sum();
        Assert.Equal(reference, result[0], reference * 1e-13);
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void AlternatingPositiveTermsKeepTheDirectResultWithoutAllocating()
    {
        var unit = Kernels.Constant(1);
        var kernel = Kernels.Exponential(1, 1);
        var expected = Math.Exp(-1);
        for (var i = 0; i < 32; i++)
        {
            kernel = (kernel + unit) * unit;
            expected += 1;
        }

        var x = new double[] { 0 };
        var y = new double[] { 1 };
        var result = new double[1];
        var bytes = AllocationCounter.Allocated(() =>
        {
            kernel.Cross(new(x, [1, 1]), new(y, [1, 1]), result);
            return result;
        });
        Assert.Equal(expected, result[0]);
        Assert.Equal(0, bytes);

        // Combining two affine terms first must not turn a regroupable sum into
        // a sequence with only one possible grouping.
        var small = Kernels.Constant(Math.ScaleB(1, -48));
        Assert.Equal(((kernel + small) + small).Evaluate(x, y), (kernel + (small + small)).Evaluate(x, y));
    }

    [Theory]
    [InlineData(false, false, false, 1.00001)]
    [InlineData(true, false, false, 1.00001)]
    [InlineData(false, false, true, 3)]
    [InlineData(false, true, true, 1.25)]
    [InlineData(true, true, true, 1.00390625)]
    public void RepeatedDistancesAvoidAllocatingWhenTheBoundsAgree(bool product, bool squared, bool selected, double y)
    {
        var term = squared ? Kernels.SquaredExponential(1, 1) : Kernels.Exponential(1, 1);
        var kernel = selected ? term.OnColumns([1]) : term;
        for (var i = 0; i < 16; i++)
        {
            kernel = product ? kernel * kernel : kernel + kernel;
        }

        double[] a = selected ? [7, 1] : [1];
        double[] b = selected ? [0, y] : [y];
        var expected = kernel.ExactCovariance(a, b).GetSum();
        var result = new double[1];
        var bytes = AllocationCounter.Allocated(() =>
        {
            kernel.Cross(new(a, [1, a.Length]), new(b, [1, b.Length]), result);
            return result;
        });

        Assert.Equal(expected, result[0]);
        Assert.Equal(0, bytes);
    }

    [Theory]
    [InlineData(false, 1, 1, 0.0048828125)] // exp(-5/1024) is close to a rounding midpoint.
    [InlineData(true, 1, 1, 0.0048828125)]
    [InlineData(true, 1, 3, 1)] // The division by the length scale rounds.
    [InlineData(false, 1.25, 1, 2)]
    [InlineData(true, 1, 1, 744)] // The result is subnormal.
    [InlineData(true, 2, 1, 1420)] // The variance rescales an exponential that would underflow.
    public void RepeatedDistancesRoundOnceAcrossGroupings(bool product, double variance, double lengthScale, double t)
    {
        const int Count = 2048;
        var term = Kernels.Exponential(variance, lengthScale);
        var doubled = term;
        for (var i = 1; i < Count; i *= 2)
        {
            doubled = product ? doubled * doubled : doubled + doubled;
        }

        var chain = term;
        for (var i = 1; i < Count; i++)
        {
            chain = product ? chain * term : chain + term;
        }

        double[] x = [0];
        double[] y = [product ? t / Count : t];
        var expected = doubled.ExactCovariance(x, y).GetSum();
        Assert.Equal(expected, doubled.Evaluate(x, y));
        Assert.Equal(expected, chain.Evaluate(x, y));
    }

    [Fact]
    public void ReusingASharedDiagonalDoesNotAllocate()
    {
        var kernel = SquareRepeatedly(Kernels.Exponential(1, 1), 40);
        var diagonal = new double[1];
        var input = new double[] { 3 };
        var bytes = AllocationCounter.Allocated(() =>
        {
            kernel.Diagonal(new(input, [1, 1]), diagonal);
            return diagonal;
        });
        Assert.Equal(1, diagonal[0]);
        Assert.Equal(0, bytes);
    }
}
