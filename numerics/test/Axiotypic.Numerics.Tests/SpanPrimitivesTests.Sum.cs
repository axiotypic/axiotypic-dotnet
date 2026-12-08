// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SpanPrimitivesTests
{
    [Fact]
    public void SumChecked_Double_Double_WithNaN_ReturnsNaN()
    {
        // Regression for #363: the general SumChecked<T, TResult> overload
        // previously routed NaN through TResult.CreateChecked(value), which
        // misbehaves when TResult is an integer and was a wasted check for
        // integer T. For floating-point TResult, NaN must propagate via +=.
        ReadOnlySpan<double> span = [1.0, 2.0, double.NaN, 4.0];
        var sum = SpanPrimitives.SumChecked<double, double>(span);
        Assert.True(double.IsNaN(sum));
    }

    [Fact]
    public void SumChecked_Float_Double_WithNaN_ReturnsNaN()
    {
        ReadOnlySpan<float> span = [1.0f, 2.0f, float.NaN, 4.0f];
        var sum = SpanPrimitives.SumChecked<float, double>(span);
        Assert.True(double.IsNaN(sum));
    }

    [Fact]
    public void SumChecked_Double_Int64_WithNaN_Throws()
    {
        // Integer TResult cannot represent NaN — CreateChecked throws
        // OverflowException. Documented behaviour.
        double[] values = [1.0, 2.0, double.NaN, 4.0];
        _ = Assert.Throws<OverflowException>(
            () => SpanPrimitives.SumChecked<double, long>(values));
    }
}
