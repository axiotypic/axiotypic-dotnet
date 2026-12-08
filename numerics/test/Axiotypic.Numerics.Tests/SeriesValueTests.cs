// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.


namespace Axiotypic.Numerics;

public partial class SeriesValueTests
{
    [Fact]
    public void Create_Float64()
    {
        SeriesValue val = -1.358;
        Assert.Equal(-1.358, val.ToFloat64(), 3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Boolean_roundtrips(bool value)
    {
        SeriesValue seriesValue = value;

        Assert.Equal(SeriesDataType.Bool, seriesValue.DataType);
        Assert.Equal(value, seriesValue.ToBoolean());
        Assert.Equal(value.ToString(), seriesValue.ToString());
    }

    [Fact]
    public void DateTime64_roundtrips()
    {
        var value = new DateTime64(123456789);
        SeriesValue seriesValue = value;

        Assert.Equal(SeriesDataType.DateTime64, seriesValue.DataType);
        Assert.Equal(value, seriesValue.ToDateTime64());
    }

    [Fact]
    public void FromValue_WithSeriesValue_ShouldReturnOriginalValue()
    {
        SeriesValue original = 42;

        var result = SeriesValue.FromValue(original);

        Assert.Equal(original, result);
    }

    [Fact]
    public void FromValue_WithUnsupportedValue_ShouldThrowNotSupportedException()
    {
        _ = Assert.Throws<NotSupportedException>(() => SeriesValue.FromValue(Guid.NewGuid()));
    }

    [Fact]
    public void ToInt32_WithMismatchedDataType_ShouldThrowInvalidOperationException()
    {
        SeriesValue value = 42.0;

        _ = Assert.Throws<InvalidOperationException>(() => value.ToInt32());
    }

    [Fact]
    public void Equals_WithDouble_ShouldOnlyMatchFloat64Values()
    {
        SeriesValue float64Value = 42.5;
        SeriesValue int32Value = 42;

        Assert.True(float64Value.Equals(42.5));
        Assert.False(float64Value.Equals(42.0));
        Assert.False(int32Value.Equals(42.0));
    }
}
