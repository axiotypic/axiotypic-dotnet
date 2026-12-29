// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// The series object, <c>{"name","cat","lbl","vec"}</c>, through <see cref="SeriesJsonConverter"/>
/// and <see cref="ReadOnlySeriesJsonConverter"/>: property order, nulls, comments and malformed input.
/// </summary>
public class CoverageJsonSeriesConverterTests
{
    private const string IntValues = "{\"d\":\"int32\",\"l\":2,\"v\":[1,2]}";
    private const string IntLabels = "{\"d\":\"int32\",\"l\":1,\"v\":{\"one\":1}}";

    private static readonly JsonSerializerOptions s_options = DataFrameJsonSharedOptions.Reflected;
    private static readonly ReadOnlySeriesJsonConverter s_readOnlyConverter = new();

    public static TheoryData<string> Tags => CoverageJson.Tags;

    private static Series? Read(string json, bool allowComments = false, bool isFinalBlock = true)
    {
        return CoverageJson.Read(
            json,
            (ref reader) => SeriesJsonConverter.Default.Read(ref reader, typeof(Series), s_options),
            allowComments,
            isFinalBlock);
    }

    private static ReadOnlySeries? ReadReadOnly(string json, bool allowComments = false, bool isFinalBlock = true)
    {
        return CoverageJson.Read(
            json,
            (ref reader) => s_readOnlyConverter.Read(ref reader, typeof(ReadOnlySeries), s_options),
            allowComments,
            isFinalBlock);
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Read_PropertiesInReverseOrder_ReadsTheSameSeries(string tag)
    {
        var typeCase = CoverageJson.Case(tag);
        var json = "{\"vec\":" + typeCase.ValuesJson
            + ",\"lbl\":" + typeCase.LabelsJson
            + ",\"cat\":" + typeCase.ValuesJson
            + ",\"name\":\"named\"}";

        typeCase.AssertSeries(Read(json), "named", decorated: true);
        typeCase.AssertSeries(ReadReadOnly(json), "named", decorated: true);
        Assert.Equal(
            typeCase.SeriesJson("named", decorated: true),
            JsonSerializer.Serialize(Read(json), s_options));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Read_SkipsCommentsAroundEveryProperty(string tag)
    {
        var typeCase = CoverageJson.Case(tag);
        var json = "{/*a*/\"name\":/*b*/\"named\",/*c*/\"cat\":/*d*/" + typeCase.ValuesJson
            + ",/*e*/\"lbl\":/*f*/" + typeCase.LabelsJson
            + ",/*g*/\"vec\":/*h*/" + typeCase.ValuesJson + "/*i*/}";

        typeCase.AssertSeries(Read(json, allowComments: true), "named", decorated: true);
        typeCase.AssertSeries(ReadReadOnly(json, allowComments: true), "named", decorated: true);
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Read_NullNameCategoriesAndLabels_ReadsAPlainSeries(string tag)
    {
        var typeCase = CoverageJson.Case(tag);
        var json = "{\"name\":null,\"cat\":null,\"lbl\":null,\"vec\":" + typeCase.ValuesJson + "}";

        typeCase.AssertSeries(Read(json));
        typeCase.AssertSeries(ReadReadOnly(json));
        Assert.Equal(typeCase.SeriesJson(), JsonSerializer.Serialize(Read(json), s_options));
    }

    [Fact]
    public void Read_CategoriesWiderThanTheValues_KeepsTheUnusedCategories()
    {
        const string json = "{\"cat\":{\"d\":\"string\",\"v\":[\"a\",\"b\",\"c\"]},\"vec\":{\"d\":\"string\",\"v\":[\"b\",\"b\"]}}";

        var series = Assert.IsType<Series<string>>(Read(json));

        Assert.True(series.IsCategorical);
        Assert.Equal(["a", "b", "c"], series.Categories.ToArray());
        Assert.Equal(["b", "b"], series.ToArray());
        Assert.Equal(
            "{\"cat\":{\"d\":\"string\",\"l\":3,\"v\":[\"a\",\"b\",\"c\"]},\"vec\":{\"d\":\"string\",\"l\":2,\"v\":[\"b\",\"b\"]}}",
            JsonSerializer.Serialize(series, s_options));
    }

    [Fact]
    public void Read_EmptyCategoriesAndLabels_ReadsANonCategoricalUnlabeledSeries()
    {
        const string json =
            "{\"cat\":{\"d\":\"int32\",\"l\":0,\"v\":[]},\"lbl\":{\"d\":\"int32\",\"l\":0},\"vec\":{\"d\":\"int32\",\"l\":0,\"v\":[]}}";

        var series = Assert.IsType<Series<int>>(Read(json));

        Assert.Equal(0, series.Length);
        Assert.False(series.IsCategorical);
        Assert.False(series.HasValueLabels);
        Assert.Equal("{\"vec\":{\"d\":\"int32\",\"l\":0,\"v\":[]}}", JsonSerializer.Serialize(series, s_options));
    }

    [Theory]
    [InlineData("[]", "Expected start of object")]
    [InlineData("7", "Expected start of object")]
    [InlineData("\"series\"", "Expected start of object")]
    [InlineData("{}", "Cannot read series without values")]
    [InlineData("{\"name\":\"a\"}", "Cannot read series without values")]
    [InlineData("{\"cat\":null,\"lbl\":null}", "Cannot read series without values")]
    [InlineData("{\"name\":7,\"vec\":" + IntValues + "}", "Expected string or null for series name")]
    [InlineData("{\"name\":[\"a\"],\"vec\":" + IntValues + "}", "Expected string or null for series name")]
    [InlineData("{\"name\":true,\"vec\":" + IntValues + "}", "Expected string or null for series name")]
    [InlineData("{\"name\":\"a\",\"name\":\"a\",\"vec\":" + IntValues + "}", "Series name must be specified only once")]
    [InlineData("{\"name\":null,\"name\":null,\"vec\":" + IntValues + "}", "Series name must be specified only once")]
    [InlineData("{\"cat\":null,\"cat\":null,\"vec\":" + IntValues + "}", "Series categories must be specified only once")]
    [InlineData("{\"lbl\":null,\"lbl\":" + IntLabels + ",\"vec\":" + IntValues + "}", "Series labels must be specified only once")]
    [InlineData("{\"vec\":" + IntValues + ",\"vec\":" + IntValues + "}", "Series values must be specified only once")]
    [InlineData("{\"vec\":" + IntValues + ",\"x\":1}", "Unexpected property name: x")]
    [InlineData("{\"Name\":\"a\",\"vec\":" + IntValues + "}", "Unexpected property name: Name")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":[1,2]}", "Unexpected property name: d")]
    [InlineData("{\"vec\":null}", "Expected start of object")]
    [InlineData("{\"vec\":[1,2]}", "Expected start of object")]
    [InlineData("{\"cat\":[1,2],\"vec\":" + IntValues + "}", "Expected start of object")]
    [InlineData("{\"lbl\":\"one\",\"vec\":" + IntValues + "}", "Expected start of object")]
    [InlineData("{\"cat\":{\"d\":\"int64\",\"v\":[1,2]},\"vec\":" + IntValues + "}", "does not match series data type 'System.Int32'")]
    [InlineData("{\"cat\":{\"d\":\"na_int32\",\"v\":[1,2]},\"vec\":" + IntValues + "}", "Category set type")]
    [InlineData("{\"lbl\":{\"d\":\"string\",\"l\":1,\"v\":{\"one\":\"1\"}},\"vec\":" + IntValues + "}", "Value label collection type")]
    [InlineData("{\"lbl\":{\"d\":\"na_int32\",\"l\":0},\"vec\":" + IntValues + "}", "Value label collection type")]
    [InlineData("{\"cat\":{\"d\":\"int32\",\"v\":[1,3]},\"vec\":" + IntValues + "}", "Failed to create series from deserialized components")]
    [InlineData("{\"cat\":{\"d\":\"int32\",\"v\":[1,1]},\"vec\":" + IntValues + "}", "Category set values must be unique")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"l\":3,\"v\":[1,2]}}", "Declared length does not match the number of values")]
    [InlineData("{\"vec\":{\"d\":\"int32\",\"v\":[1,\"2\"]}}", "Expected number value")]
    public void Read_MalformedSeries_ThrowsJsonException(string json, string expectedMessage)
    {
        var mutable = Assert.Throws<JsonException>(() => Read(json));
        Assert.Contains(expectedMessage, mutable.Message, StringComparison.Ordinal);

        var readOnly = Assert.Throws<JsonException>(() => ReadReadOnly(json));
        Assert.Contains(expectedMessage, readOnly.Message, StringComparison.Ordinal);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlySeries>(json, DataFrameJsonSharedOptions.SourceGenerated));
    }

    [Theory]
    [InlineData(2, 3)]
    [InlineData(100, 1000)]
    [InlineData(101, 1000)]
    public void Read_ValueOutsideTheCategories_IsRefusedInTheSameWayByEveryReader(int categoryCount, int length)
    {
        // Only the last value is not a category. The check looks values up in a copy of the set if there are many of them
        // and at most 100 categories.
        var categories = string.Join(',', Enumerable.Range(0, categoryCount));
        var values = string.Join(',', Enumerable.Range(0, length - 1).Select(i => i % categoryCount).Append(categoryCount));
        var json = "{\"cat\":{\"d\":\"int32\",\"v\":[" + categories + "]},\"vec\":{\"d\":\"int32\",\"v\":[" + values + "]}}";
        var frame = "{\"col\":[" + json + "]}";

        foreach (var options in new[] { DataFrameJsonSharedOptions.Reflected, DataFrameJsonSharedOptions.SourceGenerated })
        {
            Func<object?>[] reads =
            [
                () => JsonSerializer.Deserialize<Series>(json, options),
                () => JsonSerializer.Deserialize<ReadOnlySeries>(json, options),
                () => JsonSerializer.Deserialize<DataFrame>(frame, options),
                () => JsonSerializer.Deserialize<ReadOnlyDataFrame>(frame, options),
            ];

            foreach (var read in reads)
            {
                var error = Assert.Throws<JsonException>(read);
                Assert.Equal("Failed to create series from deserialized components.", error.Message);

                var reason = Assert.IsType<NumericsArgumentException>(error.InnerException);
                Assert.Equal($"Value {categoryCount} is not in the set.", reason.Message);
            }
        }
    }

    [Fact]
    public void Read_ReadOnlySeries_ChecksTheCategoriesOnce()
    {
        // With this many values for each category, a check copies the set. The memory for a second copy would show.
        const int CategoryCount = 100;
        var set = new CategorySet<int>(Enumerable.Range(0, CategoryCount));
        var values = Enumerable.Range(0, 1000).Select(i => i % CategoryCount).ToArray();
        var json = JsonSerializer.SerializeToUtf8Bytes(Series.Create(values, categories: set), s_options);

        var mutable = AllocationCounter.Allocated(() => JsonSerializer.Deserialize<Series>(json, s_options)!);
        var readOnly = AllocationCounter.Allocated(() => JsonSerializer.Deserialize<ReadOnlySeries>(json, s_options)!);
        var copy = AllocationCounter.Allocated(() => new HashSet<int>(set));

        Assert.InRange(readOnly - mutable, 0, copy / 2);
    }

    [Theory]
    [InlineData("{\"name\":", false, "Expected string or null for series name")]
    [InlineData("{\"name\": /*c*/", true, "Expected string or null for series name")]
    [InlineData("{\"cat\":", false, "Unexpected end of JSON")]
    [InlineData("{\"lbl\":", false, "Unexpected end of JSON")]
    [InlineData("{\"vec\":", false, "Unexpected end of JSON")]
    [InlineData("{\"vec\": /*c*/", true, "Unexpected end of JSON")]
    [InlineData("{\"vec\":" + IntValues, false, "Expected end of object")]
    [InlineData("{\"name\":\"a\",", false, "Expected end of object")]
    [InlineData("{ /*c*/", true, "Expected end of object")]
    public void Read_TruncatedSeries_ThrowsJsonException(string json, bool allowComments, string expectedMessage)
    {
        var mutable = Assert.Throws<JsonException>(() => Read(json, allowComments, isFinalBlock: false));
        Assert.Contains(expectedMessage, mutable.Message, StringComparison.Ordinal);

        var readOnly = Assert.Throws<JsonException>(() => ReadReadOnly(json, allowComments, isFinalBlock: false));
        Assert.Contains(expectedMessage, readOnly.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void Deserialize_AsASeriesOfAnotherElementType_ThrowsJsonException(string optionsName)
    {
        var options = CoverageJson.Options(optionsName);
        const string json = "{\"vec\":" + IntValues + "}";

        var mutable = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series<long>>(json, options));
        Assert.Contains("cannot be assigned to", mutable.Message, StringComparison.Ordinal);

        var readOnly = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlySeries<NaInt<int>>>(json, options));
        Assert.Contains("cannot be assigned to", readOnly.Message, StringComparison.Ordinal);

        Assert.Equal([1, 2], JsonSerializer.Deserialize<Series<int>>(json, options)!.ToArray());
        Assert.Equal([1, 2], JsonSerializer.Deserialize<ReadOnlySeries<int>>(json, options)!.AsReadOnlySpan().ToArray());
    }

    [Fact]
    public void Converters_ConvertOnlyTheirOwnSeriesKind()
    {
        Assert.Equal(SeriesJsonFormat.Default, new SeriesJsonConverter().Format);
        Assert.Equal(SeriesJsonFormat.Default, new SeriesJsonConverter(SeriesJsonFormat.Default).Format);
        Assert.Equal(SeriesJsonFormat.Default, SeriesJsonConverter.Default.Format);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new SeriesJsonConverter((SeriesJsonFormat)1));

        Assert.True(SeriesJsonConverter.Default.CanConvert(typeof(Series)));
        Assert.True(SeriesJsonConverter.Default.CanConvert(typeof(Series<NaValue<string>>)));
        Assert.False(SeriesJsonConverter.Default.CanConvert(typeof(ReadOnlySeries<int>)));
        Assert.False(SeriesJsonConverter.Default.CanConvert(typeof(int[])));

        Assert.True(s_readOnlyConverter.CanConvert(typeof(ReadOnlySeries)));
        Assert.True(s_readOnlyConverter.CanConvert(typeof(ReadOnlySeries<double>)));
        Assert.False(s_readOnlyConverter.CanConvert(typeof(Series<double>)));
    }

    [Fact]
    public void Read_NullTypeToConvert_ThrowsArgumentNullException()
    {
        const string json = "{\"vec\":" + IntValues + "}";

        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Read(json, (ref reader) => SeriesJsonConverter.Default.Read(ref reader, null!, s_options)));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Read(json, (ref reader) => s_readOnlyConverter.Read(ref reader, null!, s_options)));
    }

    [Fact]
    public void Write_NullWriterOrSeries_ThrowsArgumentNullException()
    {
        var series = Series.Create([1, 2]);
        var naSeries = Series.Create<NaInt<int>>([1, 2]);

        _ = Assert.Throws<ArgumentNullException>(() => SeriesJsonConverter.Default.Write(null!, series, s_options));
        _ = Assert.Throws<ArgumentNullException>(() => SeriesJsonConverter.Default.Write(null!, naSeries, s_options));
        _ = Assert.Throws<ArgumentNullException>(() => s_readOnlyConverter.Write(null!, series.AsReadOnly(), s_options));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => SeriesJsonConverter.Default.Write(writer, null!, s_options)));
    }

    [Theory]
    [InlineData(SeriesDataType.String)]
    [InlineData(SeriesDataType.Float64)]
    [InlineData(SeriesDataType.NaString)]
    [InlineData(SeriesDataType.NaFloat64)]
    public void Serialize_SeriesThatIsNotASeriesOfT_ThrowsJsonException(SeriesDataType dataType)
    {
        Series series = new CoverageJsonOpaqueSeries(dataType);
        ReadOnlySeries readOnly = new CoverageJsonOpaqueReadOnlySeries(dataType);

        var exception = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(series, s_options));
        Assert.Contains("Unsupported series type", exception.Message, StringComparison.Ordinal);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(readOnly, s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(series.AsReadOnly(), s_options));
    }
}
