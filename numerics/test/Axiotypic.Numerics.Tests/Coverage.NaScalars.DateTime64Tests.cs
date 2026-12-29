// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic.Numerics;

// Core tests DateTime64 itself. These check it with the number types and series of this library.
public class NaScalarsDateTime64Tests
{
    [Fact]
    public void ArithmeticThroughOtherTypes_OutsideTheSupportedRange_ThrowsOverflowException()
    {
        _ = Assert.Throws<OverflowException>(() => NaInt<DateTime64>.MaxValue + new DateTime64(2));
        _ = Assert.Throws<OverflowException>(() => Series.Create([DateTime64.MaxValue, new DateTime64(1)]).Sum());
    }

    [Fact]
    public void Create_FromNaTypes_FallsBackToTheSourceType()
    {
        Assert.Equal(42L, NaScalarsMath.CreateChecked<DateTime64, NaInt<long>>(42L).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateSaturating<DateTime64, NaInt<int>>(42).TotalMilliseconds);
        Assert.Equal(42L, NaScalarsMath.CreateTruncating<DateTime64, NaFloat<double>>(42.9).TotalMilliseconds);
    }

    [Fact]
    public void CreateChecked_FromNa_ThrowsOverflowException()
    {
        _ = Assert.Throws<OverflowException>(
            () => NaScalarsMath.CreateChecked<DateTime64, NaInt<long>>(NaInt<long>.Na));
    }

    [Fact]
    public void ConvertTo_NaTypes_UsesTheMillisecondCount()
    {
        var value = new DateTime64(42);

        Assert.Equal(42L, (long)NaScalarsMath.CreateChecked<NaInt<long>, DateTime64>(value));
        Assert.Equal(42.0, (double)NaScalarsMath.CreateSaturating<NaFloat<double>, DateTime64>(value));
    }

    // Version 0.20.0 and earlier wrote the two numbers of milliseconds.
    [Fact]
    public void Json_OfARangeOfNaInstants_HoldsTheTextOfBothEnds()
    {
        const string json = "\"1970-01-01T00:00:00.000Z:1970-01-01T00:00:01.000Z\"";
        var range = new Range<NaInt<DateTime64>>(new DateTime64(0), new DateTime64(1000));
        var options = new JsonSerializerOptions { Converters = { JsonStringRangeConverter<NaInt<DateTime64>>.Default } };

        Assert.Equal(json, JsonSerializer.Serialize(range, options));
        Assert.Equal(range, JsonSerializer.Deserialize<Range<NaInt<DateTime64>>>(json, options));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Range<NaInt<DateTime64>>>("\"0:1000\"", options));
    }
}
