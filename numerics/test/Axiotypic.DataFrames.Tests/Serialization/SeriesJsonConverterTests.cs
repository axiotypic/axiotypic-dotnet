// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

public class SeriesJsonConverterTests
{
    [Theory]
    [InlineData("{\"d\":\"int32\",\"l\":0}")]
    [InlineData("{\"d\":\"int32\",\"l\":0,\"v\":{}}")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":{\"one\":1,\"two\":2}}")]
    public void DeserializeSeries_AcceptsMatchingLabelCounts(string labels)
    {
        var json = "{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"lbl\":" + labels + "}";
        var series = JsonSerializer.Deserialize<Series<int>>(json, DataFrameJsonSharedOptions.Reflected);

        Assert.NotNull(series);
        Assert.Equal(2, series.Length);
    }

    [Theory]
    [InlineData("{\"d\":\"int32\",\"l\":0,\"v\":{\"one\":1}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"one\":1,\"two\":2}}")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":{\"one\":1}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"one\":1},\"l\":2}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"one\":[1]}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"one\":{}}}")]
    [InlineData("{\"d\":\"int32\",\"l\":1048577,\"v\":{}}")]
    public void DeserializeSeries_RejectsInvalidLabelCountsOrShape(string labels)
    {
        var json = "{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"lbl\":" + labels + "}";

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series<int>>(json, DataFrameJsonSharedOptions.Reflected));
    }

    [Theory]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"cat\":{\"d\":\"int32\",\"v\":[1],\"l\":2}}")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"cat\":{\"d\":\"int32\",\"l\":2,\"v\":[1]}}")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"cat\":{\"d\":\"string\",\"v\":[\"a\"]}}")]
    [InlineData("{\"vec\":{\"d\":\"string\",\"v\":[\"a\",\"b\"]}}")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"lbl\":{}}")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"lbl\":{\"d\":\"int32\"}}")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"lbl\":{\"l\":0}}")]
    [InlineData("{\"name\":\"a\",\"name\":\"b\",\"vec\":{\"d\":\"int32\",\"v\":[1,2]}}")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"vec\":{\"d\":\"int32\",\"v\":[1,2]}}")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2]},\"cat\":{\"d\":\"int32\",\"d\":\"int32\",\"v\":[1,2]}}")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,2]")]
    public void DeserializeSeries_WithMismatchedCategoriesOrElementType_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series<int>>(json, DataFrameJsonSharedOptions.Reflected));
    }

    [Fact]
    public void ReadLabels_AllowsCommentsAndRejectsTruncatedPayloads()
    {
        var converter = new ValueLabelCollectionJsonConverter();
        const string commented = "{ /*c1*/ \"d\": /*c2*/ \"int32\", \"l\": 1, \"v\": /*c3*/ { /*c4*/ \"one\": /*c5*/ 1 /*c6*/ } }";
        var okReader = new Utf8JsonReader(
            System.Text.Encoding.UTF8.GetBytes(commented),
            new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow });
        _ = okReader.Read();
        var parsed = Assert.IsType<ValueLabelCollection<int>>(
            converter.Read(ref okReader, typeof(ValueLabelCollection), DataFrameJsonSharedOptions.Reflected));
        Assert.Equal("one", parsed[1]);

        foreach (var truncated in new[]
        {
            "{\"d\":\"int32\",\"l\":1,\"v\":",
            "{\"d\":\"int32\",\"l\":1,\"v\":{\"one\":",
            "{\"d\":\"int32\",\"l\":0",
        })
        {
            _ = Assert.Throws<JsonException>(() =>
            {
                var r = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(truncated), isFinalBlock: false, state: default);
                _ = r.Read();
                _ = converter.Read(ref r, typeof(ValueLabelCollection), DataFrameJsonSharedOptions.Reflected);
            });
        }
    }
}
