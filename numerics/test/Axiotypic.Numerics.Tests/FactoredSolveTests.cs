// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public sealed class FactoredSolveTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SolveKeepsATinyIntermediateAcrossBothFactors(bool cholesky)
    {
        // The second numerator is -2⁻¹⁶²⁰. The lower solve gives -2⁻¹¹²⁰ for Cholesky and -2⁻¹⁶²⁰ for LU.
        var small = Math.ScaleB(1, -810);
        var matrix = new ReadOnlyTensorSpan<double>([1, small, small, Math.ScaleB(1, -1000)], [2, 2]);
        double[] rhs = [small, 0];
        var solution = cholesky ? CholeskyFactorization.Create(matrix).Solve(rhs)
            : LuFactorization.Create(matrix).Solve(rhs);

        Assert.Equal<double[]>([small, Math.ScaleB(-1, -620)], solution);
    }

    [Fact]
    public void LuSolveKeepsATinyComponentUntilTheUpperSolveFinishes()
    {
        // The second component rounds to zero, but multiplying it by -2⁸⁰⁰ gives a normal first component.
        var lu = LuFactorization.Create(new ReadOnlyTensorSpan<double>(
            [Math.ScaleB(1, -900), Math.ScaleB(1, -100), 0, Math.ScaleB(1, 500)], [2, 2]));
        double[] storage = [0, Math.ScaleB(1, -600), 1];
        lu.Solve(storage.AsSpan(0, 2), storage.AsSpan(1));
        Assert.Equal<double[]>([0, Math.ScaleB(-1, -300), 0], storage);
    }

    [Fact]
    public void CholeskySolveAllowsALargeIntermediateInPlace()
    {
        // L has rows [4, 0] and [-5, 2]. With two entries of size b, the second entry of L⁻¹b is 9b/8.
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([16, -20, -20, 29], [2, 2]));
        var b = Math.ScaleB(1.875, 1023);
        double[] rhs = [b, b];
        factor.Solve(rhs, rhs);
        Assert.Equal<double[]>([b * (49.0 / 64), b * (9.0 / 16)], rhs);
    }

    [Fact]
    public void LuSolveReordersTheRightHandSideBeforeRecoveringAnOverflow()
    {
        // The row swap puts 2 on the first pivot. The multiplier is -1/2, so the second numerator is 9b/4.
        var lu = LuFactorization.Create(new ReadOnlyTensorSpan<double>([-1, 2, 2, 0], [2, 2]));
        var b = Math.ScaleB(1, 1023);
        Assert.Equal<double[]>([b / 2, 1.125 * b], lu.Solve([1.75 * b, b]));

        const int count = SolvePanels.MaxWidth + 1;
        var rhs = new TensorSpan<double>(new double[2 * count], [2, count], [1, 2]);
        for (var j = 0; j < count; j++)
        {
            var scale = j % SolvePanels.MaxWidth == 0 ? b : j;
            rhs[0, j] = 1.75 * scale;
            rhs[1, j] = scale;
        }

        lu.SolveMany(rhs, rhs);
        for (var j = 0; j < count; j++)
        {
            var scale = j % SolvePanels.MaxWidth == 0 ? b : j;
            Assert.Equal(scale / 2, rhs[0, j]);
            Assert.Equal(1.125 * scale, rhs[1, j]);
        }
    }

    [Fact]
    public void CholeskySolveManyRestoresOnlyColumnsThatLoseRange()
    {
        var small = Math.ScaleB(1, -810);
        var diagonal = Math.ScaleB(1, -1000);
        var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>([1, small, small, diagonal], [2, 2]));
        double[] rhs = [small, 0, -small, 0, diagonal, 0];
        var solution = new double[rhs.Length];
        factor.SolveMany(new ReadOnlyTensorSpan<double>(rhs, [2, 3]), new TensorSpan<double>(solution, [2, 3]));

        // The second column gives [-small, 1]. The other columns need the same recovery as the vector solve.
        var magnitude = Math.ScaleB(1, -620);
        Assert.Equal<double[]>([small, -small, -small, -magnitude, 1, magnitude], solution);
    }

    [Fact]
    public void LuSolveRejectsAnOverflowingFinalComponent()
    {
        // Both triangular systems give twice the largest double as their last entry.
        var lu = LuFactorization.Create(new ReadOnlyTensorSpan<double>([1, 0, -1, 1], [2, 2]));
        double[] rhs = [double.MaxValue, double.MaxValue];
        Assert.Throws<OverflowException>(() => lu.Solve(rhs));
        Assert.Throws<OverflowException>(() => lu.SolveMany(new ReadOnlyTensorSpan<double>(rhs, [2, 1]),
            new TensorSpan<double>(new double[2], [2, 1])));
    }

    [Fact]
    public void LuSolveRoundsASubnormalQuotientOnlyOnce()
    {
        // At the first row the exact quotient is 2⁻¹⁰²³ + 5/8 of the smallest double. Rounding to 53 bits first
        // would put it on the midpoint, where rounding again to a subnormal would choose the lower neighbor.
        var lu = LuFactorization.Create(new ReadOnlyTensorSpan<double>([2, -double.Epsilon, 0, 1], [2, 2]));
        double[] rhs = [Math.BitIncrement(Math.ScaleB(1, -1022)), 0.25];
        var expected = Math.BitIncrement(Math.ScaleB(1, -1023));
        Assert.Equal(expected, lu.Solve(rhs)[0]);
        var batch = new TensorSpan<double>(rhs, [2, 1]);
        lu.SolveMany(batch, batch);
        Assert.Equal(expected, rhs[0]);
    }

    [Fact]
    public void SolvingOrdinarySystemsReusesTheWorkspace()
    {
        var matrix = new ReadOnlyTensorSpan<double>([4, 2, 2, 5], [2, 2]);
        var lu = LuFactorization.Create(matrix);
        var cholesky = CholeskyFactorization.Create(matrix);
        double[] rhs = [8, 12, 16, 24];
        var destination = new double[rhs.Length];

        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            lu.Solve(rhs.AsSpan(0, 2), destination);
            cholesky.Solve(rhs.AsSpan(0, 2), destination);
            var input = new ReadOnlyTensorSpan<double>(rhs, [2, 2], [1, 2]);
            var output = new TensorSpan<double>(destination, [2, 2], [1, 2]);
            lu.SolveMany(input, output);
            cholesky.SolveMany(input, output);
            return destination;
        }));
        Assert.Equal<double[]>([1, 2, 2, 4], destination);
    }
}
