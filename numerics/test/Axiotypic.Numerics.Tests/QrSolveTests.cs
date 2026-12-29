// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

public sealed class QrSolveTests
{
    [Theory]
    [InlineData(-500)]
    [InlineData(-10)]
    public void AReflectorCanLoseTheNextEquationEvenWhenTheFirstResultIsNormal(int exponent)
    {
        // The second equation is d * (t * x[0] + x[1]) = 0. The update d * t / 32 rounds to zero.
        var d = Math.ScaleB(1, exponent);
        var t = Math.ScaleB(1, -1070 - exponent);
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([d, 0, d * t, d], [2, 2]));
        var x = qr.Solve([d / 32, 0]);
        Assert.Equal(1.0 / 32, x[0]);
        Assert.Equal(-t / 32, x[1]);
    }

    [Fact]
    public void ASubnormalLeadingResponseCanRoundAwayBesideAnIndependentEntry()
    {
        // For [d, 2d, 0] the coefficient is the first response divided by 5d.
        var d = Math.ScaleB(1, -1000);
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([d, 2 * d, 0], [3, 1]));
        var x = qr.Solve([double.Epsilon, 0, 1]);
        Assert.Equal(0.2, Math.ScaleB(x[0], 74), 1e-15);
    }

    [Fact]
    public void AProductOfNormalInputsCanUnderflowBeforeDivision()
    {
        // The projection is about 2⁻¹¹⁰⁰, but dividing by the column length gives a normal coefficient.
        var d = Math.ScaleB(1, -500);
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([d, d * d], [2, 1]));
        var response = Math.ScaleB(1, -600);
        Assert.Equal(response, qr.Solve([0, response])[0]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void NormalResponseCanHaveAProjectionSmallerThanTheLeastSubnormal(int numerator)
    {
        // The response is 2⁻¹⁰²². Its projection onto the first column is about numerator × 2⁻¹⁰⁷⁶.
        var d = Math.ScaleB(1, -800);
        var tail = Math.ScaleB(numerator, -854);
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([d, tail], [2, 1]));
        var x = qr.Solve([0, Math.ScaleB(1, -1022)]);
        Assert.Equal(numerator, Math.ScaleB(x[0], 276), 1e-15);
    }

    [Fact]
    public void SubnormalProjectionKeepsItsPrecisionUntilDivision()
    {
        // For the column [d, d] the coefficient is the mean of the responses divided by d.
        var d = Math.ScaleB(1, -1000);
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([d, d], [2, 1]));
        double[] values = [double.Epsilon, 0];
        qr.Solve(values, values);
        Assert.Equal(1, Math.ScaleB(values[0], 75), 1e-15);
        Assert.Equal(0, values[1]);
    }

    [Fact]
    public void TinyProjectionIsIndependentOfAnUnrelatedNormalResponse()
    {
        // The third response does not contribute to the first projection, but prevents scaling the whole vector up.
        var d = Math.ScaleB(1, -1000);
        var data = new double[32];
        data[0] = data[2] = data[5] = d;
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>(data, [16, 2]));
        var rhs = new double[16];
        rhs[1] = double.Epsilon;
        rhs[2] = 1;
        var x = qr.Solve(rhs);
        Assert.Equal(1, Math.ScaleB(x[0], 75), 1e-15);
        Assert.Equal(1, x[1] * d, 1e-15);
    }

    [Fact]
    public void InPlaceBatchPreservesTinyProjectionsInPivotOrder()
    {
        // The coefficients are the difference divided by 2d and the sum divided by 4d.
        var d = Math.ScaleB(1, -1000);
        var qr = QrFactorization.Create(new ReadOnlyTensorSpan<double>([d, 2 * d, -d, 2 * d], [2, 2]),
            pivotColumns: true);
        double[] values = [double.Epsilon, 3 * d, 0, 0, d, double.Epsilon];
        var columns = new TensorSpan<double>(values, [2, 3]);
        qr.SolveMany(columns, columns);
        Assert.Equal(1, Math.ScaleB(columns[0, 0], 75), 1e-15);
        Assert.Equal(1, Math.ScaleB(columns[1, 0], 76), 1e-15);
        Assert.Equal(1, columns[0, 1], 1e-15);
        Assert.Equal(1, columns[1, 1], 1e-15);
        Assert.Equal(-1, Math.ScaleB(columns[0, 2], 75), 1e-15);
        Assert.Equal(1, Math.ScaleB(columns[1, 2], 76), 1e-15);
    }
}
