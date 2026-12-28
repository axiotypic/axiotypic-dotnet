// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// <see cref="NaInt{T}"/> and <see cref="NaFloat{T}"/> as JSON numbers wherever the serializer meets them:
/// alone, as the property of another type and as the coordinate of a data point written as an object.
/// </summary>
public class NaNumberJsonConverterTests
{
    private static readonly JsonSerializerOptions s_strict = new();

    private static JsonSerializerOptions Options(string name)
    {
        return name == CoverageJson.Reflected
            ? new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals }
            : NaNumberJsonContext.Default.Options;
    }

    private static void AssertRoundTrip<T>(T value, string json, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        Assert.Equal(json, JsonSerializer.Serialize(value, options));
        Assert.Equal(value, JsonSerializer.Deserialize<T>(json, options));
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void PointObject_OfAnNaNumber_RoundTripsItsValues(string optionsName)
    {
        var options = Options(optionsName);

        AssertRoundTrip(new DataPoint<NaInt<int>>(3, NaInt<int>.Na), """{"x":3,"y":"NaN"}""", options);
        AssertRoundTrip(
            new DataPoint3D<NaFloat<double>>(1.5, NaFloat<double>.Na, double.NegativeInfinity),
            """{"x":1.5,"y":"NaN","z":"-Infinity"}""",
            options);
        AssertRoundTrip(
            new HighLowDataPoint<NaFloat<float>>(1, 0.1f, 2, NaFloat<float>.Na),
            """{"x":1,"y":0.1,"h":2,"l":"NaN"}""",
            options);
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void Property_OfAnNaNumberType_RoundTripsItsValue(string optionsName)
    {
        var options = Options(optionsName);

        AssertRoundTrip(
            new NaNumberJsonRecord(7, 0.25, new DateTime64(-1), null),
            """{"Count":7,"Mean":0.25,"When":-1,"Extra":null}""",
            options);
        AssertRoundTrip(
            new NaNumberJsonRecord(NaInt<long>.Na, NaFloat<double>.Na, NaInt<DateTime64>.Na, NaInt<byte>.Na),
            """{"Count":"NaN","Mean":"NaN","When":"NaN","Extra":"NaN"}""",
            options);
    }

    [Fact]
    public void Number_AtTheLimitsOfItsType_RoundTripsExactly()
    {
        AssertRoundTrip<NaInt<sbyte>>(sbyte.MinValue, "-128", s_strict);
        AssertRoundTrip<NaInt<int>>(int.MaxValue - 1, "2147483646", s_strict);
        AssertRoundTrip<NaInt<long>>(long.MinValue, "-9223372036854775808", s_strict);
        AssertRoundTrip<NaInt<ulong>>(ulong.MaxValue - 1, "18446744073709551614", s_strict);
        AssertRoundTrip<NaFloat<double>>(double.MaxValue, "1.7976931348623157E+308", s_strict);
        AssertRoundTrip<NaFloat<Half>>((Half)(-2.25f), "-2.25", s_strict);
    }

    [Fact]
    public void DecimalFloatingPointNumbersKeepTheirPrecisionAndRange()
    {
        Check(Decimal32.MaxValue);
        Check(Decimal64.Epsilon);
        Check(Decimal128.Parse("1.000000000000000000000000000000001", CultureInfo.InvariantCulture));
        Check(Decimal128.MaxValue);

        static void Check<T>(T value)
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            var json = JsonSerializer.Serialize<NaFloat<T>>(value, s_strict);
            Assert.Equal(value, (T)JsonSerializer.Deserialize<NaFloat<T>>(json, s_strict));

            var options = new JsonSerializerOptions();
            options.Converters.AddDataPointArrayJsonConverter<T>();
            var point = new DataPoint<T>(value, -value);
            var coordinates = JsonSerializer.Serialize(point, options);
            Assert.Equal(point, JsonSerializer.Deserialize<DataPoint<T>>(coordinates, options));
        }
    }

    [Fact]
    public void EveryFiniteBFloat16_RoundTripsExactly()
    {
        for (var bits = 0; bits <= ushort.MaxValue; bits++)
        {
            var value = BitConverter.UInt16BitsToBFloat16((ushort)bits);

            if (BFloat16.IsFinite(value))
            {
                var json = JsonSerializer.Serialize<NaFloat<BFloat16>>(value, s_strict);
                var read = (BFloat16)JsonSerializer.Deserialize<NaFloat<BFloat16>>(json, s_strict);

                Assert.Equal((ushort)bits, BitConverter.BFloat16ToUInt16Bits(read));
            }
        }
    }

    [Theory]
    [InlineData(0.0, "0")]
    [InlineData(-0.0, "-0")]
    [InlineData(0.1, "0.1")]
    [InlineData(1e300, "1E+300")]
    [InlineData(-1e300, "-1E+300")]
    public void NativeFloatingPointNumber_RoundTripsExactly(double value, string json)
    {
        // A 32-bit process holds these in single precision.
        Assert.SkipUnless(Environment.Is64BitProcess, "NFloat is double only in a 64-bit process.");

        AssertRoundTrip<NaFloat<NFloat>>((NFloat)value, json, s_strict);
        Assert.Equal(
            double.IsNegative(value), NFloat.IsNegative((NFloat)JsonSerializer.Deserialize<NaFloat<NFloat>>(json, s_strict)));
    }

    [Fact]
    public void Na_UnderStrictNumberHandling_ThrowsJsonExceptionInBothDirections()
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(NaInt<int>.Na, s_strict));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(NaFloat<double>.Na, s_strict));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NaInt<int>>("\"NaN\"", s_strict));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NaFloat<double>>("\"NaN\"", s_strict));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("\"1\"")]
    [InlineData("\"NA\"")]
    [InlineData("\"Infinity\"")]
    [InlineData("1.5")]
    [InlineData("2147483647")] // The value that NaInt<int> reserves for NA.
    [InlineData("2147483648")]
    [InlineData("[1]")]
    [InlineData("{\"IsNa\":false}")]
    public void NaInt_FromAnythingButAWholeNumberInRangeOrNaN_ThrowsJsonException(string json)
    {
        var options = Options(CoverageJson.Reflected);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NaInt<int>>(json, options));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"1.5\"")]
    [InlineData("\"NA\"")]
    [InlineData("1e39")]
    [InlineData("{\"IsNa\":false}")]
    public void NaFloat_FromAnythingButANumberInRangeOrANamedLiteral_ThrowsJsonException(string json)
    {
        var options = Options(CoverageJson.Reflected);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NaFloat<float>>(json, options));
    }
}

internal sealed record NaNumberJsonRecord(
    NaInt<long> Count,
    NaFloat<double> Mean,
    NaInt<DateTime64> When,
    NaInt<byte>? Extra);

[JsonSourceGenerationOptions(NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(DataPoint<NaInt<int>>))]
[JsonSerializable(typeof(DataPoint3D<NaFloat<double>>))]
[JsonSerializable(typeof(HighLowDataPoint<NaFloat<float>>))]
[JsonSerializable(typeof(NaNumberJsonRecord))]
internal sealed partial class NaNumberJsonContext : JsonSerializerContext;
