// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Encodings.Web;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

public class SeriesValuesJsonTests
{
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // The values of a series are the "vec" member of its JSON. These tests give that member alone.
    private static string Wrap(string valuesJson)
    {
        return "{\"vec\":" + valuesJson + "}";
    }

    [Theory]
    [InlineData("{\"d\":\"int32\",\"v\":[[1],2]}")]
    [InlineData("{\"d\":\"int32\",\"v\":[[],1]}")]
    [InlineData("{\"d\":\"int32\",\"v\":[{},1]}")]
    [InlineData("{\"d\":\"int32\",\"v\":[{\"value\":1}]}")]
    public void DeserializeSeries_RejectsNestedValues(string json)
    {
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Series<int>>(Wrap(json), s_jsonOptions));
    }

    [Fact]
    public void DeserializeSeries_WithoutDeclaredLength_EnforcesActualLengthLimit()
    {
        const int maximumLength = 1024 * 1024;
        var values = string.Join(',', Enumerable.Repeat(0, maximumLength));
        var json = "{\"d\":\"int32\",\"v\":[" + values + "]}";
        var series = JsonSerializer.Deserialize<Series<int>>(Wrap(json), s_jsonOptions);
        Assert.NotNull(series);
        Assert.Equal(maximumLength, series.Length);

        var oversizedJson = "{\"d\":\"int32\",\"v\":[" + values + ",0]}";
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Series<int>>(Wrap(oversizedJson), s_jsonOptions));
    }

    [Theory]
    [InlineData("{\"d\":\"int32\",\"v\":[]}")]
    [InlineData("{\"d\":\"int32\",\"v\":[0] }")]
    [InlineData("{\"d\":\"int32\",\"v\":[0,1] }")]
    [InlineData("{\"d\":\"int32\",\"v\":[0,1,2,5,-9,-283590]}")]
    [InlineData("{\"d\":\"int32\",\"l\":0,\"v\":[]}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":[0]}")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":[0,1]}")]
    [InlineData("{\"d\":\"int32\",\"l\":6,\"v\":[0,1,2,5,-9,-283590]}")]
    public void DeserializeSeriesOfInt32(string json)
    {
        var deserialized = JsonSerializer.Deserialize<Series<int>>(Wrap(json), s_jsonOptions);
        Assert.NotNull(deserialized);
    }

    [Theory]
    [InlineData("{\"d\":\"int32\",\"l\":0,\"v\":[]}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":[0]}")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":[0,1]}")]
    [InlineData("{\"d\":\"int32\",\"l\":6,\"v\":[0,1,2,5,-9,-283590]}")]
    public void DeserializeSerializeSeriesOfInt32(string json)
    {
        var deserialized = JsonSerializer.Deserialize<Series<int>>(Wrap(json), s_jsonOptions);
        Assert.NotNull(deserialized);

        var serialized = JsonSerializer.Serialize(deserialized, s_jsonOptions);
        Assert.NotNull(serialized);
        Assert.Equal(Wrap(json), serialized);

        var deserialized2 = JsonSerializer.Deserialize<Series<int>>(serialized, s_jsonOptions);
        Assert.NotNull(deserialized2);

        Assert.True(deserialized.AsSpan().SequenceEqual(deserialized2.AsSpan()));
    }

    [Fact]
    public void DeserializeSeries_LengthZeroWithValues_Throws()
    {
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Series<int>>(Wrap("{\"d\":\"int32\",\"l\":0,\"v\":[1]}"), s_jsonOptions));
    }

    [Theory]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":[1]}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":[1,2]}")]
    [InlineData("{\"d\":\"int32\",\"v\":[1],\"l\":0}")]
    [InlineData("{\"d\":\"int32\",\"v\":[],\"l\":1}")]
    public void DeserializeSeries_LengthMismatch_Throws(string json)
    {
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Series<int>>(Wrap(json), s_jsonOptions));
    }

    [Theory]
    [InlineData("{\"d\":\"int32\"}")]
    [InlineData("{\"d\":\"int32\",\"l\":0}")]
    public void DeserializeSeries_WithoutValues_Throws(string json)
    {
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Series<int>>(Wrap(json), s_jsonOptions));
    }

    [Theory]
    [InlineData("{\"d\":\"int64\",\"v\":[]}")]
    [InlineData("{\"d\":\"int64\",\"v\":[0]}")]
    [InlineData("{\"d\":\"int64\",\"v\":[0,1]}")]
    [InlineData("{\"d\":\"int64\",\"v\":[0,1,2,5,-9,-283590]}")]
    [InlineData("{\"d\":\"int64\",\"l\":0,\"v\":[]}")]
    [InlineData("{\"d\":\"int64\",\"l\":1,\"v\":[0]}")]
    [InlineData("{\"d\":\"int64\",\"l\":2,\"v\":[0,1]}")]
    [InlineData("{\"d\":\"int64\",\"l\":6,\"v\":[0,1,2,5,-9,-283590]}")]
    public void DeserializeSeriesOfInt64(string json)
    {
        var deserialized = JsonSerializer.Deserialize<Series<long>>(Wrap(json), s_jsonOptions);
        Assert.NotNull(deserialized);
    }

    [Theory]
    [InlineData("{\"d\":\"int64\",\"l\":0,\"v\":[]}")]
    [InlineData("{\"d\":\"int64\",\"l\":1,\"v\":[0]}")]
    [InlineData("{\"d\":\"int64\",\"l\":2,\"v\":[0,1]}")]
    [InlineData("{\"d\":\"int64\",\"l\":6,\"v\":[0,1,2,5,-9,-283590]}")]
    public void DeserializeSerializeSeriesOfInt64(string json)
    {
        var deserialized = JsonSerializer.Deserialize<Series<long>>(Wrap(json), s_jsonOptions);
        Assert.NotNull(deserialized);

        var serialized = JsonSerializer.Serialize(deserialized, s_jsonOptions);
        Assert.NotNull(serialized);
        Assert.Equal(Wrap(json), serialized);

        var deserialized2 = JsonSerializer.Deserialize<Series<long>>(serialized, s_jsonOptions);
        Assert.NotNull(deserialized2);

        Assert.True(deserialized.AsSpan().SequenceEqual(deserialized2.AsSpan()));
    }

    [Theory]
    [InlineData("{\"d\":\"uint32\",\"v\":[]}")]
    [InlineData("{\"d\":\"uint32\",\"v\":[0]}")]
    [InlineData("{\"d\":\"uint32\",\"v\":[0,1]}")]
    [InlineData("{\"d\":\"uint32\",\"v\":[0,1,2,5,9,283590]}")]
    [InlineData("{\"d\":\"uint32\",\"l\":0,\"v\":[]}")]
    [InlineData("{\"d\":\"uint32\",\"l\":1,\"v\":[0]}")]
    [InlineData("{\"d\":\"uint32\",\"l\":2,\"v\":[0,1]}")]
    [InlineData("{\"d\":\"uint32\",\"l\":6,\"v\":[0,1,2,5,9,283590]}")]
    public void DeserializeSeriesOfUInt32(string json)
    {
        var deserialized = JsonSerializer.Deserialize<Series<uint>>(Wrap(json), s_jsonOptions);
        Assert.NotNull(deserialized);
    }

    [Theory]
    [InlineData("{\"d\":\"uint32\",\"l\":0,\"v\":[]}")]
    [InlineData("{\"d\":\"uint32\",\"l\":1,\"v\":[0]}")]
    [InlineData("{\"d\":\"uint32\",\"l\":2,\"v\":[0,1]}")]
    [InlineData("{\"d\":\"uint32\",\"l\":6,\"v\":[0,1,2,5,9,283590]}")]
    public void DeserializeSerializeSeriesOfUInt32(string json)
    {
        var deserialized = JsonSerializer.Deserialize<Series<uint>>(Wrap(json), s_jsonOptions);
        Assert.NotNull(deserialized);

        var serialized = JsonSerializer.Serialize(deserialized, s_jsonOptions);
        Assert.NotNull(serialized);
        Assert.Equal(Wrap(json), serialized);

        var deserialized2 = JsonSerializer.Deserialize<Series<uint>>(serialized, s_jsonOptions);
        Assert.NotNull(deserialized2);

        Assert.True(deserialized.AsSpan().SequenceEqual(deserialized2.AsSpan()));
    }

    [Theory]
    [InlineData("{\"d\":\"uint64\",\"v\":[]}")]
    [InlineData("{\"d\":\"uint64\",\"v\":[0]}")]
    [InlineData("{\"d\":\"uint64\",\"v\":[0,1]}")]
    [InlineData("{\"d\":\"uint64\",\"v\":[0,1,2,5,9,283590]}")]
    [InlineData("{\"d\":\"uint64\",\"l\":0,\"v\":[]}")]
    [InlineData("{\"d\":\"uint64\",\"l\":1,\"v\":[0]}")]
    [InlineData("{\"d\":\"uint64\",\"l\":2,\"v\":[0,1]}")]
    [InlineData("{\"d\":\"uint64\",\"l\":6,\"v\":[0,1,2,5,9,283590]}")]
    public void DeserializeSeriesOfUInt64(string json)
    {
        var deserialized = JsonSerializer.Deserialize<Series<ulong>>(Wrap(json), s_jsonOptions);
        Assert.NotNull(deserialized);
    }

    [Theory]
    [InlineData("{\"d\":\"unknown\",\"v\":[1]}")]
    [InlineData("{\"d\":\"int32\",\"l\":-1,\"v\":[]}")]
    [InlineData("{\"d\":\"int32\",\"l\":1048577,\"v\":[]}")]
    [InlineData("{\"d\":\"string\",\"v\":[\"a\"]}")]
    public void DeserializeSeries_WithInvalidDataTypeOrLengthOrMismatchedElementType_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series<int>>(Wrap(json), s_jsonOptions));
    }

    [Fact]
    public void NaFloatSeries_WithInfinityAndNa_RoundTripsJson()
    {
        var series = Series.Create<NaFloat<double>>([1.5, NaFloat<double>.Na, double.PositiveInfinity, double.NegativeInfinity]);
        var json = JsonSerializer.Serialize(series, s_jsonOptions);
        var deserialized = JsonSerializer.Deserialize<Series<NaFloat<double>>>(json, s_jsonOptions);

        Assert.NotNull(deserialized);
        Assert.Equal(4, deserialized.Length);
        Assert.Equal(new NaFloat<double>(1.5), deserialized[0]);
        Assert.True(deserialized[1].IsNa);
        Assert.Equal(new NaFloat<double>(double.PositiveInfinity), deserialized[2]);
        Assert.Equal(new NaFloat<double>(double.NegativeInfinity), deserialized[3]);
    }

    [Theory]
    [InlineData("{\"d\":123,\"v\":[1]}")]
    [InlineData("{\"d\":\"int32\",\"l\":\"1\",\"v\":[1]}")]
    [InlineData("{\"d\":\"string\",\"v\":[123]}")]
    [InlineData("{\"d\":\"na_string\",\"v\":[123]}")]
    [InlineData("{\"d\":\"datetime\",\"v\":[\"not-a-date\"]}")]
    [InlineData("{\"d\":\"datetimeoffset\",\"v\":[123]}")]
    [InlineData("{\"d\":\"char\",\"v\":[123]}")]
    [InlineData("{\"d\":\"int32\",\"d\":\"int32\",\"v\":[1]}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"l\":1,\"v\":[1]}")]
    [InlineData("{\"d\":\"int32\",\"v\":[1],\"v\":[1]}")]
    [InlineData("{\"d\":\"int32\",\"v\":[1]")]
    public void ReadValues_DirectCallWithMalformedTokens_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(json), isFinalBlock: false, state: default);
            _ = reader.Read();
            _ = SeriesValuesJsonReader.ReadValues(ref reader, SeriesJsonFormat.Default);
        });
    }

    [Fact]
    public void ReadValues_AllowsJsonCommentsInsideObjectAndArray()
    {
        const string json = "{ /*c1*/ \"d\": /*c2*/ \"int32\", \"l\": 2, \"v\": /*c3*/ [ /*c4*/ 10, /*c5*/ 20 /*c6*/ ] /*c7*/ }";
        var reader = new Utf8JsonReader(
            System.Text.Encoding.UTF8.GetBytes(json),
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow });
        _ = reader.Read();
        var series = Assert.IsType<Series<int>>(SeriesValuesJsonReader.ReadValues(ref reader, SeriesJsonFormat.Default));
        Assert.Equal([10, 20], series.AsSpan().ToArray());
    }
}
