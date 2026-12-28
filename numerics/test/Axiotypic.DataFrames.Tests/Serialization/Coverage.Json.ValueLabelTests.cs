// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Value label collections through <see cref="ValueLabelCollectionJsonConverter"/> and
/// <see cref="ReadOnlyValueLabelCollectionJsonConverter"/>: exact text for every element type, and
/// the malformed input the existing converter tests do not reach.
/// </summary>
public class CoverageJsonValueLabelTests
{
    private static readonly ValueLabelCollectionJsonConverter s_converter = new();
    private static readonly ReadOnlyValueLabelCollectionJsonConverter s_readOnlyConverter = new();

    public static TheoryData<string, string> TagsWithOptions => CoverageJson.TagsWithOptions;

    private static ValueLabelCollection Read(string json, bool allowComments = false, bool isFinalBlock = true)
    {
        return CoverageJson.Read(
            json,
            (ref reader) => s_converter.Read(ref reader, typeof(ValueLabelCollection), DataFrameJsonSharedOptions.Reflected),
            allowComments,
            isFinalBlock);
    }

    private static ReadOnlyValueLabelCollection ReadReadOnly(string json, bool allowComments = false, bool isFinalBlock = true)
    {
        return CoverageJson.Read(
            json,
            (ref reader) => s_readOnlyConverter.Read(
                ref reader,
                typeof(ReadOnlyValueLabelCollection),
                DataFrameJsonSharedOptions.Reflected),
            allowComments,
            isFinalBlock);
    }

    [Theory]
    [MemberData(nameof(TagsWithOptions))]
    public void Labels_OfEveryElementType_RoundTripExactJson(string tag, string optionsName)
    {
        var typeCase = CoverageJson.Case(tag);
        var options = CoverageJson.Options(optionsName);
        var labels = typeCase.CreateLabels();

        Assert.Equal(typeCase.LabelsJson, JsonSerializer.Serialize(labels, options));

        var mutable = JsonSerializer.Deserialize<ValueLabelCollection>(typeCase.LabelsJson, options);
        typeCase.AssertLabels(mutable);
        Assert.IsType(typeCase.LabelsType, mutable);
        Assert.Equal(typeCase.LabelsJson, JsonSerializer.Serialize(mutable, options));

        var readOnly = JsonSerializer.Deserialize<ReadOnlyValueLabelCollection>(typeCase.LabelsJson, options);
        typeCase.AssertLabels(readOnly);
        Assert.IsType(typeCase.ReadOnlyLabelsType, readOnly);
        Assert.Equal(typeCase.LabelsJson, JsonSerializer.Serialize(readOnly, options));
    }

    [Theory]
    [MemberData(nameof(TagsWithOptions))]
    public void EmptyLabels_OfEveryElementType_WriteNoValuesAndReadBackEmpty(string tag, string optionsName)
    {
        var typeCase = CoverageJson.Case(tag);
        var options = CoverageJson.Options(optionsName);
        var expected = "{\"d\":\"" + tag + "\",\"l\":0}";

        var mutable = JsonSerializer.Deserialize<ValueLabelCollection>(expected, options);
        Assert.IsType(typeCase.LabelsType, mutable);
        Assert.Equal(expected, JsonSerializer.Serialize(mutable, options));

        var readOnly = JsonSerializer.Deserialize<ReadOnlyValueLabelCollection>("{\"l\":0,\"d\":\"" + tag + "\",\"v\":{}}", options);
        Assert.IsType(typeCase.ReadOnlyLabelsType, readOnly);
        Assert.Equal(expected, JsonSerializer.Serialize(readOnly, options));
    }

    [Fact]
    public void Read_FloatingPointLabelValues_AcceptNamedLiterals()
    {
        var labels = Assert.IsType<ValueLabelCollection<double>>(
            Read("{\"d\":\"float64\",\"l\":4,\"v\":{\"nan\":\"NaN\",\"up\":\"Infinity\",\"down\":\"-infinity\",\"half\":0.5}}"));

        Assert.Equal("nan", labels[double.NaN]);
        Assert.Equal("up", labels[double.PositiveInfinity]);
        Assert.Equal("down", labels[double.NegativeInfinity]);
        Assert.Equal("half", labels[0.5]);
    }

    [Fact]
    public void Read_NaLabelValues_AcceptNullAndNaLiterals()
    {
        var floats = Assert.IsType<ValueLabelCollection<NaFloat<float>>>(
            Read("{\"d\":\"na_float32\",\"l\":3,\"v\":{\"missing\":\"NA\",\"up\":\"Infinity\",\"one\":1}}"));
        Assert.Equal("missing", floats[NaFloat<float>.Na]);
        Assert.Equal("up", floats[float.PositiveInfinity]);
        Assert.Equal("one", floats[1f]);

        var integers = Assert.IsType<ValueLabelCollection<NaInt<short>>>(
            Read("{\"d\":\"na_int16\",\"l\":2,\"v\":{\"missing\":\"null\",\"one\":1}}"));
        Assert.Equal("missing", integers[NaInt<short>.Na]);
        Assert.Equal("one", integers[(short)1]);

        var chars = Assert.IsType<ReadOnlyValueLabelCollection<NaValue<char>>>(
            ReadReadOnly("{\"d\":\"na_char\",\"l\":2,\"v\":{\"missing\":null,\"a\":\"a\"}}"));
        Assert.Equal("missing", chars[NaValue<char>.Na]);
        Assert.Equal("a", chars['a']);
    }

    [Fact]
    public void Read_LabelNamesWithEscapes_AreKeptVerbatim()
    {
        const string json = "{\"d\":\"int32\",\"l\":2,\"v\":{\"caf\\u00e9 \\\"x\\\"\":1,\"\":2}}";

        var labels = Assert.IsType<ValueLabelCollection<int>>(Read(json));

        Assert.Equal("caf\u00e9 \"x\"", labels[1]);
        Assert.Equal(string.Empty, labels[2]);
        Assert.Equal(
            "{\"d\":\"int32\",\"l\":2,\"v\":{\"caf\u00e9 \\\"x\\\"\":1,\"\":2}}",
            JsonSerializer.Serialize<ValueLabelCollection>(labels, DataFrameJsonSharedOptions.Reflected));
    }

    [Theory]
    [InlineData("[]", "Expected start of object")]
    [InlineData("7", "Expected start of object")]
    [InlineData("\"labels\"", "Expected start of object")]
    [InlineData("{\"x\":1}", "Unexpected property: x")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"name\":\"a\"}", "Unexpected property: name")]
    [InlineData("{\"d\":null,\"l\":0}", "Data type must be specified as a string")]
    [InlineData("{\"d\":\"int32\",\"l\":1.5,\"v\":{}}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":null,\"v\":{}}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":[1]}", "Expected start of object for labels")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":1}", "Expected start of object for labels")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":null}", "Expected start of object for labels")]
    [InlineData("{\"d\":\"int32\",\"v\":{\"a\":1}}", "Label data type and length must come before the values")]
    [InlineData("{\"l\":1,\"v\":{\"a\":1}}", "Label data type and length must come before the values")]
    [InlineData("{\"d\":\"money\",\"l\":1,\"v\":{\"a\":1}}", "Unsupported data type: money")]
    [InlineData("{\"d\":\"money\",\"l\":0}", "Unsupported data type: money")]
    [InlineData("{\"d\":\"int32\",\"l\":5000,\"v\":{\"a\":1}}", "Declared length does not match the number of labels")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":1,\"b\":2}}", "Label values exceed the allowed length")]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":{\"a\":1,\"a\":2}}", "Label names and values must be unique")]
    [InlineData("{\"d\":\"na_int32\",\"l\":2,\"v\":{\"a\":null,\"b\":\"NA\"}}", "Label names and values must be unique")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":{}}}", "Expected scalar label value")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":\"1\"}}", "Expected number value")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"a\":null}}", "Expected number value")]
    [InlineData("{\"d\":\"na_int32\",\"l\":1,\"v\":{\"a\":\"x\"}}", "Expected number value")]
    [InlineData("{\"d\":\"na_float64\",\"l\":1,\"v\":{\"a\":true}}", "Expected number value")]
    [InlineData("{\"d\":\"na_uint16\",\"l\":1,\"v\":{\"a\":65535}}", "Invalid label value")]
    [InlineData("{\"d\":\"int8\",\"l\":1,\"v\":{\"a\":128}}", "outside the declared data type's range")]
    [InlineData("{\"d\":\"string\",\"l\":1,\"v\":{\"a\":null}}", "Expected non-null string value")]
    [InlineData("{\"d\":\"na_string\",\"l\":1,\"v\":{\"a\":1}}", "Expected string or null value")]
    [InlineData("{\"d\":\"char\",\"l\":1,\"v\":{\"a\":\"ab\"}}", "Expected non-null string with single character")]
    [InlineData("{\"d\":\"char\",\"l\":1,\"v\":{\"a\":1}}", "Expected non-null string with single character")]
    [InlineData("{\"d\":\"na_char\",\"l\":1,\"v\":{\"a\":\"ab\"}}", "Expected non-null string with single character")]
    [InlineData("{\"d\":\"na_char\",\"l\":1,\"v\":{\"a\":1}}", "Expected non-null string with single character")]
    [InlineData("{\"d\":\"bool\",\"l\":1,\"v\":{\"a\":\"true\"}}", "Expected boolean value")]
    [InlineData("{\"d\":\"na_bool\",\"l\":1,\"v\":{\"a\":1}}", "Expected boolean or null value")]
    [InlineData("{\"d\":\"datetime\",\"l\":1,\"v\":{\"a\":1}}", "Expected valid DateTime string")]
    [InlineData("{\"d\":\"na_datetime\",\"l\":1,\"v\":{\"a\":\"x\"}}", "Expected valid DateTime string or null")]
    [InlineData("{\"d\":\"datetimeoffset\",\"l\":1,\"v\":{\"a\":\"x\"}}", "Expected valid DateTimeOffset string")]
    [InlineData("{\"d\":\"na_datetimeoffset\",\"l\":1,\"v\":{\"a\":1}}", "Expected valid DateTimeOffset string or null")]
    public void Read_MalformedLabels_ThrowsJsonException(string json, string expectedMessage)
    {
        var mutable = Assert.Throws<JsonException>(() => Read(json));
        Assert.Contains(expectedMessage, mutable.Message, StringComparison.Ordinal);

        var readOnly = Assert.Throws<JsonException>(() => ReadReadOnly(json));
        Assert.Contains(expectedMessage, readOnly.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"d\":", false, "Data type must be specified as a string")]
    [InlineData("{\"l\":", false, "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":0 ", false, "Expected end of object")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\": /*c*/", true, "Expected start of object for labels")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"one\": /*c*/", true, "Unexpected end of JSON while reading label value")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{\"one\":1 ", false, "Expected end of label values")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":{ /*c*/", true, "Expected end of label values")]
    public void Read_TruncatedLabels_ThrowsJsonException(string json, bool allowComments, string expectedMessage)
    {
        var mutable = Assert.Throws<JsonException>(() => Read(json, allowComments, isFinalBlock: false));
        Assert.Contains(expectedMessage, mutable.Message, StringComparison.Ordinal);

        var readOnly = Assert.Throws<JsonException>(() => ReadReadOnly(json, allowComments, isFinalBlock: false));
        Assert.Contains(expectedMessage, readOnly.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_LabelsOfAnElementTypeWithoutATypeTag_ThrowsJsonException()
    {
        ValueLabelCollection labels = new ValueLabelCollection<Guid>([new(Guid.Empty, "empty")]);
        ReadOnlyValueLabelCollection readOnly = new ReadOnlyValueLabelCollection<Guid>([new(Guid.Empty, "empty")]);

        var exception = Assert.Throws<JsonException>(
            () => JsonSerializer.Serialize(labels, DataFrameJsonSharedOptions.Reflected));
        Assert.Contains("Unsupported series type", exception.Message, StringComparison.Ordinal);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(readOnly, DataFrameJsonSharedOptions.Reflected));
    }

    [Fact]
    public void Write_RejectsExcessiveLengthBeforeEnumerating()
    {
        _ = Assert.Throws<JsonException>(() => CoverageJson.Write(writer =>
            ValueLabelCollectionJsonWriter.WriteCollection(writer, new OversizedLabels(), DataFrameJsonSharedOptions.Reflected)));
    }

    private sealed class OversizedLabels : IReadOnlyValueLabelCollection<int>
    {
        public int Count => CoverageJson.MaximumSerializedLength + 1;

        public string this[int data] => throw new NotSupportedException();

        public bool TryGetLabel(int value, out string label) => throw new NotSupportedException();

        public bool TryGetValue(string label, out int value) => throw new NotSupportedException();

        public IEnumerator<ValueLabel<int>> GetEnumerator() => throw new NotSupportedException();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public void Write_NullArguments_ThrowArgumentNullException()
    {
        var labels = new ValueLabelCollection<int>([new(1, "one")]);

        _ = Assert.Throws<ArgumentNullException>(
            () => s_converter.Write(null!, labels, DataFrameJsonSharedOptions.Reflected));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => s_converter.Write(writer, null!, DataFrameJsonSharedOptions.Reflected)));
        _ = Assert.Throws<ArgumentNullException>(
            () => s_readOnlyConverter.Write(null!, labels.AsReadOnly(), DataFrameJsonSharedOptions.Reflected));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => s_readOnlyConverter.Write(writer, null!, DataFrameJsonSharedOptions.Reflected)));
    }
}
