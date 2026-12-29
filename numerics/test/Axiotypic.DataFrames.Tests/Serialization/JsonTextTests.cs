// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// JSON cannot carry half of a surrogate pair, so writing one fails instead of changing the text. Reading
/// text that is not valid fails with <see cref="JsonException"/> even without a <see cref="JsonSerializer"/>
/// to translate the reader's own exception.
/// </summary>
public class JsonTextTests
{
    // Constants cannot reach an attribute argument unchanged when they hold a lone surrogate.
    private static readonly string[] s_illFormed = ["\ud800", "\udc00", "a\ud83d", "\ude00\ud83d", "\ud83d\ud83d\ude00"];

    [Fact]
    public void Write_IllFormedText_ThrowsJsonException()
    {
        foreach (var text in s_illFormed)
        {
            AssertRejected(Series.Create([text]));
            AssertRejected(Series.Create([(NaValue<string>)text]));
            AssertRejected(Series.Create([1], text));
            AssertRejected(Series.Create(["a"], "x", new CategorySet<string>(["a", text])));
            AssertRejected(Series.Create([(NaValue<string>)"a"], "x", new CategorySet<NaValue<string>>(["a", text])));
            AssertRejected(new Series<int>([1], "x", null, new ValueLabelCollection<int> { { 1, text } }));
            AssertRejected(new Series<string>(["a"], "x", null, new ValueLabelCollection<string> { { text, "a" } }));
            AssertRejected(new DataFrame(text));
            AssertRejected(new DataFrameCollection([], text));
            AssertRejected(new ReadOnlyDataFrameCollection([], text));
        }

        static void AssertRejected<T>(T value)
        {
            var error = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(value, DataFrameJsonSharedOptions.SourceGenerated));
            Assert.Contains("surrogate", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Write_WellFormedText_RoundTrips()
    {
        string[] texts = ["", "\0", "\ufffd", "\ud83d\ude00", "a\ud83d\ude00b", "\uffff", "\"\\\r\n\u2028"];
        var labels = new ValueLabelCollection<string>(texts.Select(static text => new ValueLabel<string>(text, text)));
        var series = new Series<string>(texts, texts[3], new CategorySet<string>(texts), labels);

        var json = JsonSerializer.Serialize<Series>(series, DataFrameJsonSharedOptions.SourceGenerated);
        var read = Assert.IsType<Series<string>>(JsonSerializer.Deserialize<Series>(json, DataFrameJsonSharedOptions.SourceGenerated));

        Assert.Equal(texts, read.ToArray());
        Assert.Equal(texts[3], read.Name);
        Assert.Equal(texts, read.Categories);
        Assert.Equal(labels.ToArray(), read.ValueLabels.ToArray());
    }

    [Fact]
    public void Write_CategorySetThatListsNull_ThrowsJsonException()
    {
        var categories = new CategorySet<string>(["a", null!]);

        _ = Assert.Throws<JsonException>(() => CoverageJson.Write(
            writer => CategorySetJsonWriter.WriteCategorySet(writer, categories, DataFrameJsonSharedOptions.Reflected)));
    }

    [Theory]
    [InlineData("""{"d":"string","v":["\ud800"]}""")]
    [InlineData("""{"d":"na_string","v":["\ud800"]}""")]
    [InlineData("""{"d":"char","v":["\ud800"]}""")]
    [InlineData("""{"d":"date","v":["\udc00\ud800"]}""")]
    [InlineData("""{"d":"na_date","v":["\udc00\ud800"]}""")]
    [InlineData("""{"d":"datetime","v":["\udc00\ud800"]}""")]
    [InlineData("""{"d":"na_datetime","v":["\udc00\ud800"]}""")]
    [InlineData("""{"d":"datetimeoffset","v":["\udc00\ud800"]}""")]
    [InlineData("""{"d":"na_datetimeoffset","v":["\udc00\ud800"]}""")]
    [InlineData("""{"d":"float64","v":["\ud800"]}""")]
    [InlineData("""{"d":"na_int32","v":["\ud800"]}""")]
    [InlineData("""{"d":"\ud800","v":[]}""")]
    [InlineData("""{"\ud800":"string","v":[]}""")]
    [InlineData("""{"d":"string","v":["#"]}""")]
    [InlineData("""{"d":"#","v":[]}""")]
    [InlineData("""{"#":"string","v":[]}""")]
    public void ReadValuesAndCategories_InvalidText_ThrowsJsonException(string json)
    {
        AssertRejected(json, static (ref reader) => SeriesValuesJsonReader.ReadValues(ref reader, SeriesJsonFormat.Default));
        AssertRejected(json, static (ref reader) => CategorySetJsonReader.Read(ref reader));
    }

    [Theory]
    [InlineData("""{"d":"int32","l":1,"v":{"\ud800":1}}""")]
    [InlineData("""{"d":"string","l":1,"v":{"a":"\ud800"}}""")]
    [InlineData("""{"\ud800":"int32"}""")]
    [InlineData("""{"d":"int32","l":1,"v":{"#":1}}""")]
    public void ReadLabels_InvalidText_ThrowsJsonException(string json)
    {
        AssertRejected(json, static (ref reader) => ValueLabelCollectionJsonReader.ReadLabels(ref reader));
    }

    [Theory]
    [InlineData("""{"name":"\ud800"}""")]
    [InlineData("""{"\ud800":1}""")]
    [InlineData("""{"name":"#"}""")]
    public void ReadSeriesFramesAndCollections_InvalidText_ThrowsJsonException(string json)
    {
        var options = DataFrameJsonSharedOptions.Reflected;

        AssertRejected(json, (ref reader) => SeriesJsonConverter.Default.Read(ref reader, typeof(Series), options));
        AssertRejected(json, (ref reader) => DataFrameJsonConverter.Default.Read(ref reader, typeof(DataFrame), options));
        AssertRejected(
            json, (ref reader) => DataFrameCollectionJsonConverter.Default.Read(ref reader, typeof(DataFrameCollection), options));
    }

    [Theory]
    [InlineData("\\ud800")]
    [InlineData("\\udc00\\ud800")]
    [InlineData("#")]
    public void ReadNumbersAndPoints_InvalidText_ThrowsJsonException(string text)
    {
        var options = DataFrameJsonSharedOptions.Reflected;

        AssertRejected(
            $"[1,\"{text}\"]",
            (ref reader) => new DataPointArrayJsonConverter<double>().Read(ref reader, typeof(DataPoint<double>), options));
        AssertRejected(
            $"[1,2,\"{text}\"]",
            (ref reader) => new DataPoint3DArrayJsonConverter<double>().Read(ref reader, typeof(DataPoint3D<double>), options));
        AssertRejected(
            $"\"{text}\"",
            (ref reader) => new NaIntJsonConverter<int>().Read(ref reader, typeof(NaInt<int>), options));
        AssertRejected(
            $"\"{text}\"",
            (ref reader) => new NaFloatJsonConverter<double>().Read(ref reader, typeof(NaFloat<double>), options));
    }

    // Each # in the text stands for the byte FF, which no UTF-8 text holds.
    private static void AssertRejected<T>(string json, CoverageJsonReadFunc<T> read)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        bytes.Replace((byte)'#', (byte)0xFF);

        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(bytes);
            Assert.True(reader.Read());
            _ = read(ref reader);
        });
    }
}
