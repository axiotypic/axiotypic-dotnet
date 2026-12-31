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
}
