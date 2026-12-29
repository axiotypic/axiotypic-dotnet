// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// The frame object, <c>{"name","col"}</c>, and the data set object, <c>{"name","frames"}</c>,
/// through their four converters: exact text, property order, comments and malformed input.
/// </summary>
public class CoverageJsonDataFrameAndDataFrameCollectionTests
{
    private const string ColumnA = "{\"name\":\"a\",\"vec\":{\"d\":\"int32\",\"l\":2,\"v\":[1,2]}}";
    private const string ColumnB = "{\"name\":\"b\",\"vec\":{\"d\":\"na_string\",\"l\":2,\"v\":[\"x\",null]}}";
    private const string UnnamedColumn = "{\"vec\":{\"d\":\"int32\",\"l\":2,\"v\":[1,2]}}";
    private const string LongColumn = "{\"name\":\"c\",\"vec\":{\"d\":\"int32\",\"l\":3,\"v\":[1,2,3]}}";
    private const string Frame = "{\"name\":\"f\",\"col\":[" + ColumnA + "," + ColumnB + "]}";

    private static readonly JsonSerializerOptions s_options = DataFrameJsonSharedOptions.Reflected;
    private static readonly ReadOnlyDataFrameCollectionJsonConverter s_readOnlyDataFrameCollectionConverter = new();

    private static IReadOnlyDataFrame ReadFrame(string json, bool readOnly, bool allowComments = false, bool isFinalBlock = true)
    {
        return readOnly
            ? CoverageJson.Read(
                json,
                (ref reader) => ReadOnlyDataFrameJsonConverter.Default.Read(ref reader, typeof(ReadOnlyDataFrame), s_options),
                allowComments,
                isFinalBlock)
            : CoverageJson.Read(
                json,
                (ref reader) => DataFrameJsonConverter.Default.Read(ref reader, typeof(DataFrame), s_options),
                allowComments,
                isFinalBlock);
    }

    private static DataFrameCollection ReadSet(string json, bool allowComments = false, bool isFinalBlock = true)
    {
        return CoverageJson.Read(
            json,
            (ref reader) => DataFrameCollectionJsonConverter.Default.Read(ref reader, typeof(DataFrameCollection), s_options),
            allowComments,
            isFinalBlock);
    }

    private static ReadOnlyDataFrameCollection ReadReadOnlySet(string json, bool allowComments = false, bool isFinalBlock = true)
    {
        return CoverageJson.Read(
            json,
            (ref reader) => s_readOnlyDataFrameCollectionConverter.Read(ref reader, typeof(ReadOnlyDataFrameCollection), s_options),
            allowComments,
            isFinalBlock);
    }

    private static void AssertFrame(IReadOnlyDataFrame frame, string? expectedName = "f")
    {
        Assert.Equal(expectedName, frame.Name);
        Assert.Equal(2, frame.Count);

        var a = Assert.IsType<IReadOnlySeries<int>>(frame["a"], exactMatch: false);
        Assert.Same(a, frame[0]);
        Assert.Equal([1, 2], a.AsReadOnlySpan().ToArray());

        var b = Assert.IsType<IReadOnlySeries<NaValue<string>>>(frame["b"], exactMatch: false);
        Assert.Same(b, frame[1]);
        Assert.Equal<NaValue<string>>(["x", NaValue<string>.Na], b.AsReadOnlySpan().ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadFrame_NameAndColumnsInEitherOrder_ReadsTheFrame(bool readOnly)
    {
        var nameFirst = ReadFrame(Frame, readOnly);
        var columnsFirst = ReadFrame("{\"col\":[" + ColumnA + "," + ColumnB + "],\"name\":\"f\"}", readOnly);
        var unnamed = ReadFrame("{\"col\":[" + ColumnA + "," + ColumnB + "]}", readOnly);
        var nullName = ReadFrame("{\"name\":null,\"col\":[" + ColumnA + "," + ColumnB + "]}", readOnly);

        AssertFrame(nameFirst);
        AssertFrame(columnsFirst);
        AssertFrame(unnamed, expectedName: null);
        AssertFrame(nullName, expectedName: null);
        Assert.Equal(readOnly ? typeof(ReadOnlyDataFrame) : typeof(DataFrame), nameFirst.GetType());
        Assert.Equal(Frame, CoverageJson.Write(writer => DataFrameJsonWriter.Write(writer, columnsFirst, s_options)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadFrame_SkipsCommentsAroundEveryToken(bool readOnly)
    {
        const string json = "{/*a*/\"name\":/*b*/\"f\",/*c*/\"col\":/*d*/[/*e*/" + ColumnA + "/*f*/,/*g*/" + ColumnB + "/*h*/]/*i*/}";

        AssertFrame(ReadFrame(json, readOnly, allowComments: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadFrame_EmptyColumns_ReadsAnEmptyFrame(bool readOnly)
    {
        var empty = ReadFrame("{\"col\":[]}", readOnly);
        var named = ReadFrame("{\"name\":\"only\",\"col\":[]}", readOnly);

        Assert.Equal(0, empty.Count);
        Assert.Null(empty.Name);
        Assert.Equal(0, named.Count);
        Assert.Equal("only", named.Name);
        Assert.Equal("{\"col\":[]}", CoverageJson.Write(writer => DataFrameJsonWriter.Write(writer, empty, s_options)));
        Assert.Equal(
            "{\"name\":\"only\",\"col\":[]}",
            CoverageJson.Write(writer => DataFrameJsonWriter.Write(writer, named, s_options)));
    }

    [Fact]
    public void ReadFrame_UnnamedColumns_AreNamedByPositionOnlyInAMutableFrame()
    {
        const string json = "{\"col\":[" + UnnamedColumn + "," + ColumnB + "," + UnnamedColumn + "]}";

        var mutable = JsonSerializer.Deserialize<DataFrame>(json, s_options);
        var readOnly = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, s_options);

        Assert.NotNull(mutable);
        Assert.Equal(3, mutable.Count);
        Assert.Equal("0", mutable[0].Name);
        Assert.Equal("b", mutable[1].Name);
        Assert.Equal("2", mutable[2].Name);
        Assert.NotNull(readOnly);
        Assert.Equal(3, readOnly.Count);
        Assert.Null(readOnly[0].Name);
        Assert.Equal("b", readOnly[1].Name);
        Assert.Null(readOnly[2].Name);
        Assert.Equal(json, JsonSerializer.Serialize(readOnly, s_options));
    }

    [Theory]
    [InlineData("[]", "Expected start of object")]
    [InlineData("7", "Expected start of object")]
    [InlineData("\"frame\"", "Expected start of object")]
    [InlineData("{\"name\":7}", "Expected string or null for data frame name")]
    [InlineData("{\"name\":{}}", "Expected string or null for data frame name")]
    [InlineData("{\"name\":\"a\",\"name\":\"a\"}", "Data frame name must be specified only once")]
    [InlineData("{\"col\":[],\"col\":[]}", "Data frame columns must be specified only once")]
    [InlineData("{\"col\":{}}", "Expected start of array")]
    [InlineData("{\"col\":null}", "Expected start of array")]
    [InlineData("{\"col\":\"a\"}", "Expected start of array")]
    [InlineData("{\"col\":[],\"x\":1}", "Unexpected property name: x")]
    [InlineData("{\"columns\":[]}", "Unexpected property name: columns")]
    [InlineData("{\"frames\":[]}", "Unexpected property name: frames")]
    [InlineData("{\"col\":[1]}", "Expected start of object")]
    [InlineData("{\"col\":[null]}", "Expected start of object")]
    [InlineData("{\"col\":[[]]}", "Expected start of object")]
    [InlineData("{\"col\":[{}]}", "Cannot read series without values")]
    [InlineData("{\"col\":[" + ColumnA + ",{\"vec\":{\"d\":\"int32\",\"v\":[\"1\"]}}]}", "Expected number value")]
    [InlineData("{\"col\":[" + ColumnA + "," + LongColumn + "]}", "Invalid data frame columns")]
    public void ReadFrame_MalformedFrame_ThrowsJsonException(string json, string expectedMessage)
    {
        var mutable = Assert.Throws<JsonException>(() => ReadFrame(json, readOnly: false));
        Assert.Contains(expectedMessage, mutable.Message, StringComparison.Ordinal);

        var readOnly = Assert.Throws<JsonException>(() => ReadFrame(json, readOnly: true));
        Assert.Contains(expectedMessage, readOnly.Message, StringComparison.Ordinal);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataFrame>(json, s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, DataFrameJsonSharedOptions.SourceGenerated));
    }

    [Theory]
    [InlineData("{\"name\":", false, "Expected string or null for data frame name")]
    [InlineData("{\"name\": /*c*/", true, "Expected string or null for data frame name")]
    [InlineData("{\"col\":", false, "Expected start of array")]
    [InlineData("{\"col\":[", false, "Expected end of array")]
    [InlineData("{\"col\":[" + ColumnA + ",", false, "Expected end of array")]
    [InlineData("{\"col\":[ /*c*/", true, "Expected end of array")]
    [InlineData("{\"col\":[]", false, "Expected end of object")]
    [InlineData("{\"name\":\"f\",", false, "Expected end of object")]
    [InlineData("{ /*c*/", true, "Expected end of object")]
    public void ReadFrame_TruncatedFrame_ThrowsJsonException(string json, bool allowComments, string expectedMessage)
    {
        var mutable = Assert.Throws<JsonException>(() => ReadFrame(json, readOnly: false, allowComments, isFinalBlock: false));
        Assert.Contains(expectedMessage, mutable.Message, StringComparison.Ordinal);

        var readOnly = Assert.Throws<JsonException>(() => ReadFrame(json, readOnly: true, allowComments, isFinalBlock: false));
        Assert.Contains(expectedMessage, readOnly.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadOnlySet_PreservesUnnamedColumnsAlongsideExplicitNumericNames()
    {
        const string json = "{\"frames\":[{\"col\":[" + UnnamedColumn
            + ",{\"name\":\"0\",\"vec\":{\"d\":\"int32\",\"l\":2,\"v\":[1,2]}}]}]}";

        var frames = ReadReadOnlySet(json);
        Assert.Null(frames[0][0].Name);
        Assert.Same(frames[0][1], frames[0]["0"]);
        Assert.Equal(json, JsonSerializer.Serialize(frames, DataFrameJsonSharedOptions.SourceGenerated));
        Assert.Equal("1", ReadSet(json)[0][0].Name);
    }

    [Fact]
    public void ReadSet_NameAndFramesInEitherOrder_ReadsTheSet()
    {
        const string expected = "{\"name\":\"s\",\"frames\":[" + Frame + ",{\"col\":[]}]}";

        foreach (var json in new[]
        {
            expected,
            "{\"frames\":[" + Frame + ",{\"col\":[]}],\"name\":\"s\"}",
        })
        {
            var mutable = ReadSet(json);
            Assert.Equal("s", mutable.Name);
            Assert.Equal(2, mutable.Count);
            AssertFrame(mutable[0]);
            Assert.Empty(mutable[1]);
            Assert.Equal(expected, JsonSerializer.Serialize(mutable, s_options));

            var readOnly = ReadReadOnlySet(json);
            Assert.Equal("s", readOnly.Name);
            Assert.Equal(2, readOnly.Count);
            AssertFrame(readOnly[0]);
            Assert.Empty(readOnly[1]);
            Assert.Equal(expected, JsonSerializer.Serialize(readOnly, s_options));
        }
    }

    [Fact]
    public void ReadSet_EmptyFramesAndNoName_ReadsAnEmptyUnnamedSet()
    {
        foreach (var json in new[] { "{\"frames\":[]}", "{\"frames\":[],\"name\":null}", "{\"name\":null,\"frames\":[]}" })
        {
            var mutable = ReadSet(json);
            Assert.Null(mutable.Name);
            Assert.Empty(mutable);
            Assert.Equal("{\"frames\":[]}", JsonSerializer.Serialize(mutable, s_options));

            var readOnly = ReadReadOnlySet(json);
            Assert.Null(readOnly.Name);
            Assert.Empty(readOnly);
            Assert.Equal("{\"frames\":[]}", JsonSerializer.Serialize(readOnly, DataFrameJsonSharedOptions.SourceGenerated));
        }
    }

    [Fact]
    public void ReadSet_SkipsCommentsAroundEveryToken()
    {
        const string json = "{/*a*/\"name\":/*b*/\"s\",/*c*/\"frames\":/*d*/[/*e*/" + Frame + "/*f*/,/*g*/{/*h*/\"col\":[]}/*i*/]/*j*/}";

        var mutable = ReadSet(json, allowComments: true);
        var readOnly = ReadReadOnlySet(json, allowComments: true);

        Assert.Equal("s", mutable.Name);
        Assert.Equal(2, mutable.Count);
        AssertFrame(mutable[0]);
        Assert.Equal("s", readOnly.Name);
        Assert.Equal(2, readOnly.Count);
        AssertFrame(readOnly[0]);
    }

    [Theory]
    [InlineData("[]", "Expected start of object")]
    [InlineData("7", "Expected start of object")]
    [InlineData("{\"name\":7}", "Expected string or null for data set name")]
    [InlineData("{\"name\":[]}", "Expected string or null for data set name")]
    [InlineData("{\"name\":\"a\",\"name\":\"a\"}", "Data set name must be specified only once")]
    [InlineData("{\"frames\":[],\"frames\":[]}", "Data set frames must be specified only once")]
    [InlineData("{\"frames\":{}}", "Expected start of array")]
    [InlineData("{\"frames\":null}", "Expected start of array")]
    [InlineData("{\"frames\":[],\"x\":1}", "Unexpected property name: x")]
    [InlineData("{\"col\":[]}", "Unexpected property name: col")]
    [InlineData("{\"frames\":[1]}", "Expected start of object")]
    [InlineData("{\"frames\":[null]}", "Expected start of object")]
    [InlineData("{\"frames\":[{\"col\":{}}]}", "Expected start of array")]
    [InlineData("{\"frames\":[{\"col\":[" + ColumnA + "," + LongColumn + "]}]}", "Invalid data frame columns")]
    public void ReadSet_MalformedSet_ThrowsJsonException(string json, string expectedMessage)
    {
        var mutable = Assert.Throws<JsonException>(() => ReadSet(json));
        Assert.Contains(expectedMessage, mutable.Message, StringComparison.Ordinal);

        var readOnly = Assert.Throws<JsonException>(() => ReadReadOnlySet(json));
        Assert.Contains(expectedMessage, readOnly.Message, StringComparison.Ordinal);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataFrameCollection>(json, DataFrameJsonSharedOptions.SourceGenerated));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlyDataFrameCollection>(json, s_options));
    }

    [Theory]
    [InlineData("{\"name\":", false, "Expected string or null for data set name")]
    [InlineData("{\"name\": /*c*/", true, "Expected string or null for data set name")]
    [InlineData("{\"frames\":", false, "Expected start of array")]
    [InlineData("{\"frames\":[", false, "Expected end of array")]
    [InlineData("{\"frames\":[{\"col\":[]},", false, "Expected end of array")]
    [InlineData("{\"frames\":[ /*c*/", true, "Expected end of array")]
    [InlineData("{\"frames\":[]", false, "Expected end of object")]
    [InlineData("{\"name\":\"s\",", false, "Expected end of object")]
    [InlineData("{ /*c*/", true, "Expected end of object")]
    public void ReadSet_TruncatedSet_ThrowsJsonException(string json, bool allowComments, string expectedMessage)
    {
        var mutable = Assert.Throws<JsonException>(() => ReadSet(json, allowComments, isFinalBlock: false));
        Assert.Contains(expectedMessage, mutable.Message, StringComparison.Ordinal);

        var readOnly = Assert.Throws<JsonException>(() => ReadReadOnlySet(json, allowComments, isFinalBlock: false));
        Assert.Contains(expectedMessage, readOnly.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Converters_ConvertOnlyTheirOwnContainer()
    {
        Assert.True(DataFrameJsonConverter.Default.CanConvert(typeof(DataFrame)));
        Assert.False(DataFrameJsonConverter.Default.CanConvert(typeof(ReadOnlyDataFrame)));
        Assert.True(ReadOnlyDataFrameJsonConverter.Default.CanConvert(typeof(ReadOnlyDataFrame)));
        Assert.False(ReadOnlyDataFrameJsonConverter.Default.CanConvert(typeof(DataFrame)));
        Assert.True(DataFrameCollectionJsonConverter.Default.CanConvert(typeof(DataFrameCollection)));
        Assert.False(DataFrameCollectionJsonConverter.Default.CanConvert(typeof(ReadOnlyDataFrameCollection)));
        Assert.True(s_readOnlyDataFrameCollectionConverter.CanConvert(typeof(ReadOnlyDataFrameCollection)));
        Assert.False(s_readOnlyDataFrameCollectionConverter.CanConvert(typeof(DataFrameCollection)));
    }

    [Fact]
    public void Write_NullArguments_ThrowArgumentNullException()
    {
        var frame = new DataFrame("f");
        var set = new DataFrameCollection("s");

        _ = Assert.Throws<ArgumentNullException>(() => DataFrameJsonWriter.Write(null!, frame, s_options));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => DataFrameJsonWriter.Write(writer, null!, s_options)));
        _ = Assert.Throws<ArgumentNullException>(() => DataFrameJsonConverter.Default.Write(null!, frame, s_options));
        _ = Assert.Throws<ArgumentNullException>(
            () => ReadOnlyDataFrameJsonConverter.Default.Write(null!, frame.AsReadOnly(), s_options));
        _ = Assert.Throws<ArgumentNullException>(() => DataFrameCollectionJsonConverter.Default.Write(null!, set, s_options));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => DataFrameCollectionJsonConverter.Default.Write(writer, null!, s_options)));
        _ = Assert.Throws<ArgumentNullException>(() => s_readOnlyDataFrameCollectionConverter.Write(null!, set.AsReadOnly(), s_options));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => s_readOnlyDataFrameCollectionConverter.Write(writer, null!, s_options)));
    }

    [Fact]
    public void Serialize_FrameWithAColumnThatIsNotASeriesOfT_ThrowsJsonException()
    {
        var frame = new DataFrame([new CoverageJsonOpaqueSeries(SeriesDataType.String) { Name = "opaque" }]);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(frame, s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new DataFrameCollection([frame]), s_options));
    }
}
