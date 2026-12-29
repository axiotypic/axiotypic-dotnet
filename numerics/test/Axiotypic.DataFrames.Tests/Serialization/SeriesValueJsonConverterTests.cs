// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

public class SeriesValueJsonConverterTests
{
    public static TheoryData<string, string> TagsWithOptions => CoverageJson.TagsWithOptions;

    [Theory]
    [MemberData(nameof(TagsWithOptions))]
    public void Value_OfEveryElementType_RoundTripsWithItsType(string tag, string optionsName)
    {
        var options = CoverageJson.Options(optionsName);
        var sample = CoverageJson.Case(tag);
        var series = sample.CreateSeries();

        // A SeriesValue keeps the UTC instant of a date, not its kind or offset.
        var keepsText = series.DataType is not (SeriesDataType.DateTime
            or SeriesDataType.DateTimeOffset
            or SeriesDataType.NaDateTime
            or SeriesDataType.NaDateTimeOffset);

        for (var i = 0; i < series.Length; i++)
        {
            var value = series.GetValue(i);
            var json = JsonSerializer.Serialize(value, options);

            if (keepsText)
            {
                Assert.Equal($$"""{"d":"{{tag}}","v":{{sample.ElementJson[i]}}}""", json);
            }

            Assert.Equal(value, JsonSerializer.Deserialize<SeriesValue>(json, options));
        }
    }

    [Fact]
    public void Date_IsWrittenInUtc()
    {
        var time = new DateTimeOffset(2026, 11, 13, 1, 2, 3, TimeSpan.FromHours(2));

        AssertJson("""{"d":"datetime","v":"2026-11-13T01:02:03Z"}""", new DateTime(2026, 11, 13, 1, 2, 3));
        AssertJson("""{"d":"datetimeoffset","v":"2026-11-12T23:02:03+00:00"}""", time);

        static void AssertJson(string json, SeriesValue value) => Assert.Equal(json, JsonSerializer.Serialize(value));
    }

    [Fact]
    public void TheDefaultValue_IsAFloat64Zero()
    {
        Assert.Equal("""{"d":"float64","v":0}""", JsonSerializer.Serialize(default(SeriesValue)));
        Assert.Equal(default, JsonSerializer.Deserialize<SeriesValue>("""{"d":"float64","v":0}"""));
    }

    [Fact]
    public void ARow_IsWrittenAsItsTypedCells()
    {
        var frame = new DataFrame { new Series<int>([1], "a"), new Series<NaValue<string>>([NaValue<string>.Na], "b") };

        Assert.Equal(
            """[{"d":"int32","v":1},{"d":"na_string","v":null}]""",
            JsonSerializer.Serialize(frame.Rows[0]));
    }

    [Fact]
    public void Comments_AreSkipped()
    {
        var value = CoverageJson.Read(
            """{/*a*/"d":/*b*/"int32"/*c*/,/*d*/"v":/*e*/5/*f*/}""",
            static (ref reader) => new SeriesValueJsonConverter().Read(ref reader, typeof(SeriesValue), JsonSerializerOptions.Default),
            allowComments: true);

        Assert.Equal(5, value);
    }

    [Fact]
    public void AWideInteger_IsNotSupported()
    {
        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(SeriesValue.FromInt128(1)));
        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(SeriesValue.FromNaUInt128(NaInt<UInt128>.Na)));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SeriesValue>("""{"d":"int128","v":1}"""));
    }

    [Fact]
    public void ANullString_IsRefused()
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(SeriesValue.FromString(null!)));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SeriesValue>("""{"d":"string","v":null}"""));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"d\":\"int32\"}")]
    [InlineData("{\"v\":5}")]
    [InlineData("{\"v\":5,\"d\":\"int32\"}")]
    [InlineData("{\"d\":\"int32\",\"v\":5,\"v\":5}")]
    [InlineData("{\"d\":\"int32\",\"d\":\"int32\",\"v\":5}")]
    [InlineData("{\"d\":\"int32\",\"v\":5,\"x\":1}")]
    [InlineData("{\"d\":\"money\",\"v\":5}")]
    [InlineData("{\"d\":5,\"v\":5}")]
    [InlineData("{\"d\":\"int32\",\"v\":[5]}")]
    [InlineData("{\"d\":\"int32\",\"v\":5.5}")]
    [InlineData("{\"d\":\"int32\",\"v\":2147483648}")]
    [InlineData("{\"d\":\"int32\",\"v\":null}")]
    [InlineData("{\"DataType\":\"int32\"}")]
    [InlineData("{\"d\":\"int32\",\"v\":5")]
    public void AnInvalidPayload_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SeriesValue>(json));
    }
}
