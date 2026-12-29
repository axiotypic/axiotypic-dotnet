// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public partial class StatsTests
{
    [Fact]
    public void SumChecked_Double_Double_WithNaN_ReturnsNaN()
    {
        ReadOnlySpan<double> span = [1.0, 2.0, double.NaN, 4.0];
        var sum = Stats.SumChecked<double, double>(span);
        Assert.True(double.IsNaN(sum));
    }

    [Fact]
    public void SumChecked_Float_Double_WithNaN_ReturnsNaN()
    {
        ReadOnlySpan<float> span = [1.0f, 2.0f, float.NaN, 4.0f];
        var sum = Stats.SumChecked<float, double>(span);
        Assert.True(double.IsNaN(sum));
    }

    [Fact]
    public void SumChecked_Double_Int64_WithNaN_Throws()
    {
        double[] values = [1.0, 2.0, double.NaN, 4.0];
        _ = Assert.Throws<OverflowException>(
            () => Stats.SumChecked<double, long>(values));
    }

    [Fact]
    public void SumChecked_Double_WithoutAMethod_AddsFromLeftToRight()
    {
        // The first two values overflow, although the whole sum fits.
        double[] values = [double.MaxValue, double.MaxValue, -double.MaxValue];

        Assert.Equal(double.PositiveInfinity, Stats.SumChecked<double>(values));
        Assert.Equal(double.PositiveInfinity, Stats.SumChecked<double, double>(values));
        Assert.Equal(double.MaxValue, Stats.SumChecked<double>(values, SummationCompensation.None));
        Assert.Equal(double.MaxValue, Stats.SumChecked<double, double>(values, SummationCompensation.None));
    }
}
