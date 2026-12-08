// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SeriesPrimitivesTests
{
    [Fact]
    public void Sum_Int32_100()
    {
        var series = Series.CreateOnes<int>(100);
        var sum = series.Sum();
        Assert.Equal(100, sum);
    }

    [Fact]
    public void Sum_Int32_22202()
    {
        var series = Series.Create([2, 200, 2000, 20000]);
        var sum = series.Sum();
        Assert.Equal(22202, sum);
    }

    [Fact]
    public void Sum_Float32_Max()
    {
        var series = Series.Create([2, 200, 4000, float.MaxValue]);
        var sum = series.Sum();
        Assert.Equal(float.MaxValue, sum);
    }

    [Fact]
    public void SumChecked_Int16_Throws_OverflowException()
    {
        var series = Series.Create<short>([2, 200, 4000, 30000]);
        _ = Assert.Throws<OverflowException>(() => series.SumChecked());
    }

    [Fact]
    public void SumChecked_Float32_Max()
    {
        var series = Series.Create([2, 200, 4000, float.MaxValue]);
        var sum = series.SumChecked();
        Assert.Equal(float.MaxValue, sum);
    }

    [Fact]
    public void SumChecked_Float32_Float64()
    {
        var series = Series.Create([2, 200, 4000, float.MaxValue]);
        var sum = series.SumChecked<float, double>();
        Assert.Equal(3.4028234663852886E+38, sum);
    }
}
