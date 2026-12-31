// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Data points as JSON arrays, <c>[x,y]</c> and <c>[x,y,z]</c>, through
/// <see cref="DataPointArrayJsonConverter{T}"/> and <see cref="DataPoint3DArrayJsonConverter{T}"/>.
/// </summary>
public class CoverageJsonDataPointTests
{
    private static readonly JsonSerializerOptions s_options = DataFrameJsonSharedOptions.Reflected;

    private static DataPoint<int> Read2D(string json, bool isFinalBlock = true)
    {
        var converter = new DataPointArrayJsonConverter<int>();

        return CoverageJson.Read(
            json,
            (ref reader) => converter.Read(ref reader, typeof(DataPoint<int>), s_options),
            isFinalBlock: isFinalBlock);
    }

    private static DataPoint3D<int> Read3D(string json, bool isFinalBlock = true)
    {
        var converter = new DataPoint3DArrayJsonConverter<int>();

        return CoverageJson.Read(
            json,
            (ref reader) => converter.Read(ref reader, typeof(DataPoint3D<int>), s_options),
            isFinalBlock: isFinalBlock);
    }

    private static void AssertRoundTrip<T>(T x, T y, T z, string xJson, string yJson, string zJson, JsonSerializerOptions options)
        where T : struct, INumber<T>
    {
        var point = new DataPoint<T>(x, y);
        var pointJson = "[" + xJson + "," + yJson + "]";

        Assert.Equal(pointJson, JsonSerializer.Serialize(point, options));
        var read = JsonSerializer.Deserialize<DataPoint<T>>(pointJson, options);
        Assert.Equal(point, read);
        // Numeric equality alone cannot tell whether the reader kept the sign of zero.
        Assert.Equal(pointJson, JsonSerializer.Serialize(read, options));

        var point3D = new DataPoint3D<T>(x, y, z);
        var point3DJson = "[" + xJson + "," + yJson + "," + zJson + "]";

        Assert.Equal(point3DJson, JsonSerializer.Serialize(point3D, options));
        var read3D = JsonSerializer.Deserialize<DataPoint3D<T>>(point3DJson, options);
        Assert.Equal(point3D, read3D);
        Assert.Equal(point3DJson, JsonSerializer.Serialize(read3D, options));
    }

    [Fact]
    public void CustomCoordinateConverters_PreserveLargeNumbersAndSignedZero()
    {
        Check<NaFloat<double>>(double.MaxValue, -0.0, double.MinValue,
            "1.7976931348623157E+308", "-0", "-1.7976931348623157E+308");
        Check<NaFloat<float>>(float.MaxValue, -0f, 0.1f, "3.4028235E+38", "-0", "0.1");
        Check<BFloat16>((BFloat16)(-2e38f), BFloat16.NegativeZero, (BFloat16)1.5f, "-1.993842E+38", "-0", "1.5");
        Check<NaInt<ulong>>(0UL, ulong.MaxValue - 1, 1UL, "0", "18446744073709551614", "1");
        Check(Int128.MinValue, Int128.MaxValue, Int128.Zero,
            "-170141183460469231731687303715884105728", "170141183460469231731687303715884105727", "0");
        Check(UInt128.MaxValue, UInt128.Zero, UInt128.One,
            "340282366920938463463374607431768211455", "0", "1");

        static void Check<T>(T x, T y, T z, string xJson, string yJson, string zJson)
            where T : struct, INumber<T>
        {
            var options = new JsonSerializerOptions();
            options.Converters.AddDataPointArrayJsonConverter<T>();
            options.Converters.AddDataPoint3DArrayJsonConverter<T>();
            AssertRoundTrip(x, y, z, xJson, yJson, zJson, options);
        }
    }

    [Fact]
    public void AWholeNumberBeyond128Bits_ThrowsJsonExceptionInBothDirections()
    {
        var options = new JsonSerializerOptions();
        options.Converters.AddDataPointArrayJsonConverter<BigInteger>();
        options.Converters.AddDataPoint3DArrayJsonConverter<BigInteger>();
        var smallest = -BigInteger.Pow(2, 127);
        var largest = BigInteger.Pow(2, 128) - 1;
        var json = $"[{smallest},{largest}]";
        Assert.Equal(json, JsonSerializer.Serialize(new DataPoint<BigInteger>(smallest, largest), options));
        Assert.Equal(new(smallest, largest), JsonSerializer.Deserialize<DataPoint<BigInteger>>(json, options));

        foreach (var value in new[] { smallest - 1, largest + 1, BigInteger.Pow(10, 50) })
        {
            _ = Assert.Throws<JsonException>(
                () => JsonSerializer.Serialize(new DataPoint<BigInteger>(0, value), options));
            _ = Assert.Throws<JsonException>(
                () => JsonSerializer.Serialize(new DataPoint3D<BigInteger>(0, 0, value), options));
            _ = Assert.Throws<JsonException>(
                () => JsonSerializer.Deserialize<DataPoint<BigInteger>>($"[0,{value}]", options));
        }
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void DataPoints_OfEveryRegisteredNumberType_RoundTripExactJson(string optionsName)
    {
        var options = CoverageJson.Options(optionsName);

        AssertRoundTrip<byte>(0, 1, 255, "0", "1", "255", options);
        AssertRoundTrip<sbyte>(-128, 0, 127, "-128", "0", "127", options);
        AssertRoundTrip<short>(short.MinValue, 0, short.MaxValue, "-32768", "0", "32767", options);
        AssertRoundTrip<ushort>(0, 1, ushort.MaxValue, "0", "1", "65535", options);
        AssertRoundTrip(int.MinValue, 0, int.MaxValue, "-2147483648", "0", "2147483647", options);
        AssertRoundTrip(0U, 1U, uint.MaxValue, "0", "1", "4294967295", options);
        AssertRoundTrip(long.MinValue, 0L, long.MaxValue, "-9223372036854775808", "0", "9223372036854775807", options);
        AssertRoundTrip(0UL, 1UL, ulong.MaxValue, "0", "1", "18446744073709551615", options);
        AssertRoundTrip((Half)1.5f, (Half)(-2.25f), Half.MaxValue, "1.5", "-2.25", "65504", options);
        AssertRoundTrip(1.5f, -2.25f, float.MaxValue, "1.5", "-2.25", "3.4028235E+38", options);
        AssertRoundTrip(1.5, -2.25, double.MaxValue, "1.5", "-2.25", "1.7976931348623157E+308", options);
        AssertRoundTrip(1.50m, -2m, decimal.MaxValue, "1.50", "-2", "79228162514264337593543950335", options);
        AssertRoundTrip(
            new DateTime64(5),
            new DateTime64(-1),
            new DateTime64(1763000000000),
            "5",
            "-1",
            "1763000000000",
            options);
    }

    [Fact]
    public void Read_WhitespaceAndIntegersForFloatingPointCoordinates_AreAccepted()
    {
        Assert.Equal(new DataPoint<int>(1, -2), Read2D("[ 1 ,\n -2 ]"));
        Assert.Equal(new DataPoint3D<int>(1, 2, 3), Read3D("[ 1 , 2 , 3 ]"));
        Assert.Equal(
            new DataPoint<double>(1, 18446744073709551615d),
            JsonSerializer.Deserialize<DataPoint<double>>("[1,18446744073709551615]", s_options));
        Assert.Equal(
            new DataPoint3D<float>(1f, 0.001f, -250f),
            JsonSerializer.Deserialize<DataPoint3D<float>>("[1,1e-3,-2.5E2]", s_options));
    }

    // System.Text.Json writes the coordinates of the object form, so it chooses the exception. The README names both.
    [Fact]
    public void StrictOptions_NonFiniteCoordinate_ThrowsTheExceptionOfTheWriter()
    {
        var objects = new JsonSerializerOptions();
        var arrays = new JsonSerializerOptions();
        arrays.AddDefaultDataFrameJsonConverters();

        _ = Assert.Throws<ArgumentException>(
            () => JsonSerializer.Serialize(new DataPoint<double>(1, double.NaN), objects));
        _ = Assert.Throws<ArgumentException>(
            () => JsonSerializer.Serialize(new DataPoint3D<float>(1, 2, float.NegativeInfinity), objects));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<DataPoint<double>>("""{"x":1,"y":"NaN"}""", objects));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Serialize(new DataPoint<NaFloat<double>>(1, double.NaN), objects));

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new DataPoint<double>(1, double.NaN), arrays));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Serialize(new DataPoint3D<float>(1, 2, float.NegativeInfinity), arrays));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<double>>("""[1,"NaN"]""", arrays));
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void DataPoint_FormOfTheOtherOptions_ThrowsJsonException(string optionsName)
    {
        var point = new DataPoint<double>(1, 2);
        var objects = JsonSerializer.Serialize(point);

        Assert.Equal("""{"x":1,"y":2}""", objects);
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<DataPoint<double>>(objects, CoverageJson.Options(optionsName)));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<double>>("[1,2]"));
    }

    [Theory]
    [InlineData("{}", "Expected the start of an array")]
    [InlineData("1", "Expected the start of an array")]
    [InlineData("\"1,2\"", "Expected the start of an array")]
    [InlineData("[]", "Failed to read x value")]
    [InlineData("[\"1\",2]", "Failed to read x value")]
    [InlineData("[null,2]", "Failed to read x value")]
    [InlineData("[[1],2]", "Failed to read x value")]
    [InlineData("[1]", "Failed to read y value")]
    [InlineData("[1,\"2\"]", "Failed to read y value")]
    [InlineData("[1,true]", "Failed to read y value")]
    [InlineData("[1,2,3]", "Expected the end of an array")]
    [InlineData("[1,2,[]]", "Expected the end of an array")]
    public void Read2D_MalformedPoint_ThrowsJsonException(string json, string expectedMessage)
    {
        var exception = Assert.Throws<JsonException>(() => Read2D(json));
        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<int>>(json, s_options));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<DataPoint<int>>(json, DataFrameJsonSharedOptions.SourceGenerated));
    }

    [Theory]
    [InlineData("{}", "Expected the start of an array")]
    [InlineData("7", "Expected the start of an array")]
    [InlineData("[]", "Failed to read x value")]
    [InlineData("[false,2,3]", "Failed to read x value")]
    [InlineData("[1]", "Failed to read y value")]
    [InlineData("[1,{},3]", "Failed to read y value")]
    [InlineData("[1,2]", "Failed to read z value")]
    [InlineData("[1,2,\"3\"]", "Failed to read z value")]
    [InlineData("[1,2,null]", "Failed to read z value")]
    [InlineData("[1,2,3,4]", "Expected the end of an array")]
    public void Read3D_MalformedPoint_ThrowsJsonException(string json, string expectedMessage)
    {
        var exception = Assert.Throws<JsonException>(() => Read3D(json));
        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint3D<int>>(json, s_options));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<DataPoint3D<int>>(json, DataFrameJsonSharedOptions.SourceGenerated));
    }

    [Theory]
    [InlineData("[", "Failed to read x value")]
    [InlineData("[1,", "Failed to read y value")]
    [InlineData("[1,2 ", "Expected the end of an array")]
    public void Read2D_TruncatedPoint_ThrowsJsonException(string json, string expectedMessage)
    {
        var exception = Assert.Throws<JsonException>(() => Read2D(json, isFinalBlock: false));

        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[", "Failed to read x value")]
    [InlineData("[1,", "Failed to read y value")]
    [InlineData("[1,2,", "Failed to read z value")]
    [InlineData("[1,2,3 ", "Expected the end of an array")]
    public void Read3D_TruncatedPoint_ThrowsJsonException(string json, string expectedMessage)
    {
        var exception = Assert.Throws<JsonException>(() => Read3D(json, isFinalBlock: false));

        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_NullWriter_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => new DataPointArrayJsonConverter<int>().Write(null!, new DataPoint<int>(1, 2), s_options));
        _ = Assert.Throws<ArgumentNullException>(
            () => new DataPoint3DArrayJsonConverter<int>().Write(null!, new DataPoint3D<int>(1, 2, 3), s_options));
    }

    [Fact]
    public void DefaultOptions_AreTheSourceGeneratedOptions()
    {
        Assert.Same(DataFrameJsonSharedOptions.SourceGenerated, DataFrameJsonSharedOptions.Default);
        Assert.NotSame(DataFrameJsonSharedOptions.Reflected, DataFrameJsonSharedOptions.Default);
        Assert.True(DataFrameJsonSharedOptions.Default.IsReadOnly);
        Assert.True(DataFrameJsonSharedOptions.Reflected.IsReadOnly);
        var copy = new JsonSerializerOptions(DataFrameJsonSharedOptions.Reflected);
        copy.TypeInfoResolverChain.Insert(0, DataFrameJsonSerializationContext.Default);
        AssertRoundTrip(1, 2, 3, "1", "2", "3", copy);
    }
}
