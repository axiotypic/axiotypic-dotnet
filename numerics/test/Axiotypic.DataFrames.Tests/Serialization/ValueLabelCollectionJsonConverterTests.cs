// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

public sealed class ValueLabelCollectionJsonConverterTests
{
    public static TheoryData<string, string> Scalars => new()
    {
        { "decimal", "1.0000000000000001" },
        { "float64", "1.5" }, { "float32", "1.5" }, { "float16", "1.5" },
        { "int64", "1" }, { "uint64", "1" }, { "int32", "1" }, { "uint32", "1" },
        { "int16", "1" }, { "uint16", "1" }, { "int8", "1" }, { "uint8", "1" },
        { "date", "\"2024-02-29\"" },
        { "datetime64", "0" }, { "datetime", "\"2026-11-13T00:00:00Z\"" },
        { "datetimeoffset", "\"2026-11-13T00:00:00+00:00\"" },
        { "bool", "true" }, { "char", "\"a\"" }, { "string", "\"text\"" },
        { "na_decimal", "null" },
        { "na_float64", "null" }, { "na_float32", "null" }, { "na_float16", "null" },
        { "na_int64", "null" }, { "na_uint64", "null" }, { "na_int32", "null" }, { "na_uint32", "null" },
        { "na_int16", "null" }, { "na_uint16", "null" }, { "na_int8", "null" }, { "na_uint8", "null" },
        { "na_date", "null" },
        { "na_datetime64", "null" }, { "na_datetime", "null" }, { "na_datetimeoffset", "null" },
        { "na_bool", "null" }, { "na_char", "null" }, { "na_string", "null" },
        { "na_decimal", "1.0000000000000001" },
        { "na_float64", "1.5" }, { "na_float32", "1.5" }, { "na_float16", "1.5" },
        { "na_int64", "1" }, { "na_uint64", "1" }, { "na_int32", "1" }, { "na_uint32", "1" },
        { "na_int16", "1" }, { "na_uint16", "1" }, { "na_int8", "1" }, { "na_uint8", "1" },
        { "na_date", "\"2024-02-29\"" },
        { "na_datetime64", "0" }, { "na_datetime", "\"2026-11-13T00:00:00Z\"" },
        { "na_datetimeoffset", "\"2026-11-13T00:00:00+00:00\"" },
        { "na_bool", "true" }, { "na_char", "\"a\"" }, { "na_string", "\"text\"" },
    };

    [Theory]
    [MemberData(nameof(Scalars))]
    public void TypeErasedCollectionsRoundTripEveryRegisteredScalar(string dataType, string value)
    {
        AssertRoundTrip(dataType, value, DataFrameJsonSharedOptions.Reflected);
    }

    [Theory]
    [MemberData(nameof(Scalars))]
    public void SourceGeneratedCollectionsRoundTripEveryRegisteredScalar(string dataType, string value)
    {
        AssertRoundTrip(dataType, value, DataFrameJsonSharedOptions.SourceGenerated);
    }

    private static void AssertRoundTrip(string dataType, string value, JsonSerializerOptions options)
    {
        var json = "{\"d\":\"" + dataType + "\",\"l\":1,\"v\":{\"label\":" + value + "}}";
        var mutable = JsonSerializer.Deserialize<ValueLabelCollection>(json, options);
        var readOnly = JsonSerializer.Deserialize<ReadOnlyValueLabelCollection>(json, options);
        Assert.NotNull(mutable);
        Assert.NotNull(readOnly);
        var mutableText = JsonSerializer.Serialize(mutable, options);
        var readOnlyText = JsonSerializer.Serialize(readOnly, options);
        using var expectedJson = JsonDocument.Parse(json);
        using var mutableJson = JsonDocument.Parse(mutableText);
        using var readOnlyJson = JsonDocument.Parse(readOnlyText);
        Assert.True(JsonElement.DeepEquals(expectedJson.RootElement, mutableJson.RootElement));
        Assert.True(JsonElement.DeepEquals(expectedJson.RootElement, readOnlyJson.RootElement));
        Assert.Equal(1, mutableJson.RootElement.GetProperty("l").GetInt32());
        Assert.Equal(1, readOnlyJson.RootElement.GetProperty("l").GetInt32());
        Assert.Equal(mutable.GetType().GetGenericArguments(), readOnly.GetType().GetGenericArguments());
        Assert.Equal(mutableText, readOnlyText);
        var roundTrip = JsonSerializer.Deserialize<ValueLabelCollection>(mutableText, options);
        Assert.NotNull(roundTrip);
        Assert.Equal(mutable.GetType(), roundTrip.GetType());
        var empty = "{\"d\":\"" + dataType + "\",\"l\":0}";
        Assert.NotNull(JsonSerializer.Deserialize<ValueLabelCollection>(empty, options));
        Assert.NotNull(JsonSerializer.Deserialize<ReadOnlyValueLabelCollection>(empty, options));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"d\":\"unknown\",\"l\":0}")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":{\"a\":1}}")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":{\"a\":1,\"a\":2}}")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":{\"a\":1,\"b\":1}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":[1]}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1048577,\"v\":{}}")]
    [InlineData("{\"d\":\"int32\",\"l\":2147483647,\"v\":{}}")]
    [InlineData("{\"d\":\"int32\",\"l\":-1,\"v\":{}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":1,\"b\":2}}")]
    [InlineData("{\"d\":\"int32\",\"l\":0,\"v\":{\"a\":1}}")]
    [InlineData("{\"d\":\"int32\",\"v\":{\"a\":1},\"l\":1}")]
    [InlineData("{\"l\":1,\"v\":{\"a\":1}}")]
    [InlineData("{\"d\":7,\"l\":0}")]
    [InlineData("{\"d\":\"int32\",\"l\":\"1\",\"v\":{\"a\":1}}")]
    [InlineData("{\"d\":\"bool\",\"l\":1,\"v\":{\"a\":1}}")]
    [InlineData("{\"d\":\"datetime\",\"l\":1,\"v\":{\"a\":\"invalid-date\"}}")]
    [InlineData("{\"d\":\"string\",\"l\":1,\"v\":{\"a\":1}}")]
    [InlineData("{\"d\":\"int8\",\"l\":1,\"v\":{\"a\":128}}")]
    [InlineData("{\"d\":\"uint8\",\"l\":1,\"v\":{\"a\":-1}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":1e20}}")]
    [InlineData("{\"d\":\"na_int8\",\"l\":1,\"v\":{\"a\":128}}")]
    [InlineData("{\"d\":\"int32\",\"d\":\"float32\",\"l\":1,\"v\":{\"a\":1}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":1},\"d\":\"unknown\"}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":1},\"d\":\"int32\"}")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"l\":1,\"v\":{\"a\":1}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":1},\"l\":1}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":1},\"l\":0}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":1},\"v\":{\"b\":2}}")]
    [InlineData("{\"d\":\"int32\",\"l\":0,\"v\":{},\"v\":{}}")]
    public void MalformedLabelsAreJsonFailures(string json)
    {
        foreach (var options in new[] { DataFrameJsonSharedOptions.Reflected, DataFrameJsonSharedOptions.SourceGenerated })
        {
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ValueLabelCollection>(json, options));
            _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyValueLabelCollection>(json, options));
        }
    }

    [Fact]
    public void MetadataMayPrecedeValuesInEitherOrder()
    {
        const string json = "{\"l\":1,\"d\":\"int32\",\"v\":{\"label\":42}}";
        foreach (var options in new[] { DataFrameJsonSharedOptions.Reflected, DataFrameJsonSharedOptions.SourceGenerated })
        {
            var mutable = Assert.IsType<ValueLabelCollection<int>>(JsonSerializer.Deserialize<ValueLabelCollection>(json, options));
            var readOnly = Assert.IsType<ReadOnlyValueLabelCollection<int>>(JsonSerializer.Deserialize<ReadOnlyValueLabelCollection>(json, options));
            Assert.Equal("label", mutable[42]);
            Assert.Equal("label", readOnly[42]);
        }
    }
}
