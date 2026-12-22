// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics;

public class HighLowDataPointTests
{
    [Fact]
    public void Constructor_PopulatesAllValues()
    {
        var point = new HighLowDataPoint<double>(1.0, 2.0, 3.5, 0.5);
        Assert.Equal(1.0, point.X);
        Assert.Equal(2.0, point.Y);
        Assert.Equal(3.5, point.High);
        Assert.Equal(0.5, point.Low);
    }

    [Fact]
    public void Deconstruct_ReturnsAllValues()
    {
        var point = new HighLowDataPoint<double>(1.0, 2.0, 3.5, 0.5);
        var (x, y, high, low) = point;
        Assert.Equal(1.0, x);
        Assert.Equal(2.0, y);
        Assert.Equal(3.5, high);
        Assert.Equal(0.5, low);
    }

    [Fact]
    public void Equality_SameValues_True()
    {
        var a = new HighLowDataPoint<double>(1.0, 2.0, 3.5, 0.5);
        var b = new HighLowDataPoint<double>(1.0, 2.0, 3.5, 0.5);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Equality_DifferentX_False()
    {
        var a = new HighLowDataPoint<double>(1.0, 2.0, 3.5, 0.5);
        var b = new HighLowDataPoint<double>(2.0, 2.0, 3.5, 0.5);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Serialize_PreservesXY()
    {
        var point = new HighLowDataPoint<double>(1.0, 2.0, 3.5, 0.5);
        var json = JsonSerializer.Serialize(point);
        var deserialized = JsonSerializer.Deserialize<HighLowDataPoint<double>>(json);

        Assert.Equal(point.X, deserialized.X);
        Assert.Equal(point.Y, deserialized.Y);
    }

    [Fact]
    public void Serialize_UsesShortFieldNames()
    {
        var point = new HighLowDataPoint<int>(1, 2, 3, 0);
        var json = JsonSerializer.Serialize(point);

        Assert.Contains("\"x\":", json, StringComparison.Ordinal);
        Assert.Contains("\"y\":", json, StringComparison.Ordinal);
        Assert.Contains("\"h\":", json, StringComparison.Ordinal);
        Assert.Contains("\"l\":", json, StringComparison.Ordinal);
    }
    [Theory]
    [InlineData("""{"x":1,"y":2}""")]
    [InlineData("""{"x":1,"y":2,"h":3}""")]
    [InlineData("""{"x":1,"y":2,"l":0}""")]
    public void Deserialize_WithoutBothEndsOfTheRange_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<HighLowDataPoint<double>>(json));
    }
}
