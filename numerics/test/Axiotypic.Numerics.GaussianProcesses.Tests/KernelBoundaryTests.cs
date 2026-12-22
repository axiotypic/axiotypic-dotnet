// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.GaussianProcesses;

public sealed class KernelBoundaryTests
{
    private const double Max = double.MaxValue;
    private static readonly double HalfSpacing = Math.ScaleB(1, 970);

    [Theory]
    [InlineData(-8)]
    [InlineData(-1074)]
    public void PositiveCorrelationMovesOnlyTheNegativeOverflowMidpointInward(int lengthPower)
    {
        var linear = Kernels.Linear(Max) + Kernels.Linear(HalfSpacing);
        var exponential = Kernels.SquaredExponential(1, Math.ScaleB(1, lengthPower));
        var cross = new double[1];
        double Cross(Kernel kernel)
        {
            kernel.Cross(new([1], [1, 1]), new([-1], [1, 1]), cross);
            return cross[0];
        }

        Assert.Throws<OverflowException>(() => Cross(linear));
        Assert.Equal(-Max, Cross(linear + exponential));
        Assert.Throws<OverflowException>(() => Cross(linear + exponential + Kernels.Linear(double.Epsilon)));
        Assert.Throws<OverflowException>(() => Cross(Kernels.Constant(Max) + Kernels.Constant(HalfSpacing)
            + exponential));
    }

    [Theory]
    [InlineData(-8)]
    [InlineData(-1074)]
    public void ProjectionIsSubtractedBeforeRoundingThePositiveTail(int lengthPower)
    {
        var exponential = Kernels.SquaredExponential(1, Math.ScaleB(1, lengthPower));
        double Residual(double sign) => exponential.CovarianceResidual(new([1, -1], [2, 1]), 0, 1,
            [Max, HalfSpacing], [sign, sign]);

        Assert.Equal(-Max, Residual(1));
        Assert.Throws<OverflowException>(() => Residual(-1));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(1, -2)]
    [InlineData(1024, 1)]
    [InlineData(1024, -1)]
    public void SignedProductUsesTheUnroundedCovarianceAtTheOverflowMidpoint(int power, int target)
    {
        // The second pair of solves needs weights outside the range of double.
        var kernel = Kernels.Linear(Math.ScaleB(Max, -power)) + Kernels.Linear(Math.ScaleB(HalfSpacing, -power))
            + Kernels.SquaredExponential(1, Math.ScaleB(1, -8));
        var diagonal = new ReadOnlyTensorSpan<double>([Math.ScaleB(Math.Abs(target), -power)], [1, 1]);
        var weights = CholeskyFactorization.Create(diagonal).SolveScaled([target]);
        var cross = new double[1];
        var product = new double[1];
        kernel.CrossAndMultiply(new([1], [1, 1]), new([-1], [1, 1]), weights, cross, product);
        Assert.Equal(Math.CopySign(Max, -target), product[0]);
        // The same correlation moves the matrix entry off a finite midpoint.
        Assert.Equal(-Math.ScaleB(Max, -power), cross[0]);
    }

    [Theory]
    [InlineData(-8)]
    [InlineData(-1074)]
    public void EqualWeightedCorrelationsCancelAtTheOverflowMidpoint(int lengthPower)
    {
        // The distances to −1 and 3 from 1 are equal. Moving either point
        // along an orthogonal axis changes only the exponential.
        var kernel = Kernels.Linear(Max / 4) + Kernels.Linear(HalfSpacing / 4)
            + Kernels.SquaredExponential(1, Math.ScaleB(1, lengthPower));
        var weights = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]))
            .SolveScaled([1, -1]);
        var product = new double[1];
        double Product(double a, double b)
        {
            kernel.CrossAndMultiply(new([1, 0], [1, 2]), new([-1, a, 3, b], [2, 2]), weights, new double[2], product);
            return product[0];
        }

        Assert.Equal(-Max, Product(0, double.Epsilon));
        Assert.Throws<OverflowException>(() => Product(0, 0));
        Assert.Throws<OverflowException>(() => Product(double.Epsilon, 0));
    }

    [Fact]
    public void OmittedAndRetainedCorrelationsCanReverseTheRoundingInEitherDirection()
    {
        // The first two arguments straddle the cutoff at 16384. The omitted
        // first term outweighs the retained second term by a factor close to 3.
        // The last column contributes the negative midpoint plus 2 exp(−32768).
        var kernel = Kernels.Linear(Max / 2) + Kernels.Linear(HalfSpacing / 2)
            + Kernels.SquaredExponential(1, Math.ScaleB(1, -7));
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, 0, 0, 1, 0, 0, 0, 1], [3, 3]));
        var product = new double[1];
        double Product(int sign)
        {
            var weights = factor.SolveScaled([3 * sign, -sign, 2]);
            kernel.CrossAndMultiply(new([1, 0], [1, 2]), new([0, 1, 0, Math.BitDecrement(1), -1, 0], [3, 2]),
                weights, new double[3], product);
            return product[0];
        }

        Assert.Equal(-Max, Product(1));
        Assert.Throws<OverflowException>(() => Product(-1));
    }
}
