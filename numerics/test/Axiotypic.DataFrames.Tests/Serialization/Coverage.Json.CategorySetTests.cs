// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Direct reads and writes through <see cref="CategorySetJsonReader"/> and
/// <see cref="CategorySetJsonWriter"/>.
/// </summary>
public class CoverageJsonCategorySetTests
{
    private static readonly JsonSerializerOptions s_options = DataFrameJsonSharedOptions.Reflected;

    public static TheoryData<string> Tags => CoverageJson.Tags;

    private static ICategorySet? Read(string json, bool allowComments = false, bool isFinalBlock = true)
    {
        return CoverageJson.Read(json, (ref reader) => CategorySetJsonReader.Read(ref reader), allowComments, isFinalBlock);
    }

    private static string Write(IReadOnlyCategorySet categorySet)
    {
        return CoverageJson.Write(writer => CategorySetJsonWriter.WriteCategorySet(writer, categorySet, s_options));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void WriteCategorySet_OfEveryElementType_WritesExactJson(string tag)
    {
        var typeCase = CoverageJson.Case(tag);

        Assert.Equal(typeCase.ValuesJson, Write(typeCase.CreateCategorySet()));
        Assert.Equal(typeCase.ValuesJson, Write(typeCase.CreateReadOnlyCategorySet()));
        Assert.Equal(typeCase.ValuesJson, typeCase.WriteCategorySetTyped(s_options));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Read_OfEveryElementType_ReadsTheSampleValues(string tag)
    {
        var typeCase = CoverageJson.Case(tag);

        typeCase.AssertCategorySet(Read(typeCase.ValuesJson));
        typeCase.AssertCategorySet(typeCase.ReadCategorySetTyped(typeCase.ValuesJson));
        typeCase.AssertCategorySet(Read("{\"d\":\"" + tag + "\",\"v\":" + typeCase.ArrayJson + "}"));
        ArgumentNullException.ThrowIfNull(tag);
        typeCase.AssertCategorySet(
            Read("{\"d\":\"" + tag.ToUpperInvariant() + "\",\"v\":" + typeCase.ArrayJson + ",\"l\":" + typeCase.Count + "}"));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Read_SkipsCommentsAroundEveryToken(string tag)
    {
        var typeCase = CoverageJson.Case(tag);
        var json = "{/*a*/\"d\":/*b*/\"" + tag + "\",/*c*/\"l\":/*d*/" + typeCase.Count + ",/*e*/\"v\":/*f*/[/*g*/"
            + string.Join(",/*h*/", typeCase.ElementJson) + "/*i*/]/*j*/}";

        typeCase.AssertCategorySet(Read(json, allowComments: true));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Read_EmptyValues_ReturnsAnEmptySetOfTheElementType(string tag)
    {
        var typeCase = CoverageJson.Case(tag);

        var set = Read(typeCase.EmptyValuesJson);

        Assert.NotNull(set);
        Assert.True(set.IsEmpty);
        Assert.Equal(typeCase.CreateCategorySet().GetType(), set.GetType());
    }

    [Fact]
    public void WriteCategorySet_EmptySet_WritesZeroLengthAndAnEmptyArray()
    {
        Assert.Equal("{\"d\":\"string\",\"l\":0,\"v\":[]}", Write(new CategorySet<string>()));
        Assert.Equal("{\"d\":\"na_float64\",\"l\":0,\"v\":[]}", Write(new ReadOnlyCategorySet<NaFloat<double>>()));
    }

    [Fact]
    public void Read_TypedOverload_ReturnsTheTypedSet()
    {
        var set = CoverageJson.Read(
            "{\"d\":\"string\",\"l\":2,\"v\":[\"b\",\"a\"]}",
            (ref reader) => CategorySetJsonReader.Read<string>(ref reader));

        Assert.NotNull(set);
        Assert.Equal(["b", "a"], set.ToArray());
    }

    [Fact]
    public void Read_TypedOverloadForAnotherElementType_ThrowsJsonException()
    {
        var exception = Assert.Throws<JsonException>(
            () => CoverageJson.Read(
                "{\"d\":\"int32\",\"v\":[1]}",
                (ref reader) => CategorySetJsonReader.Read<long>(ref reader)));

        Assert.Contains("cannot be assigned to", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[1]", "Expected start of object")]
    [InlineData("\"int32\"", "Expected start of object")]
    [InlineData("null", "Expected start of object")]
    [InlineData("{\"d\":null,\"v\":[1]}", "Data type must be specified as a string")]
    [InlineData("{\"d\":7,\"v\":[1]}", "Data type must be specified as a string")]
    [InlineData("{\"d\":\"int32\",\"d\":\"int32\",\"v\":[1]}", "Category set data type must be specified only once")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"l\":1,\"v\":[1]}", "Category set length must be specified only once")]
    [InlineData("{\"d\":\"int32\",\"v\":[1],\"v\":[1]}", "Category set values must be specified only once")]
    [InlineData("{\"d\":\"int32\",\"l\":1.5,\"v\":[1]}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":\"1\",\"v\":[1]}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":null,\"v\":[1]}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":4294967296,\"v\":[1]}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":-1,\"v\":[]}", "Length must be greater than or equal to zero")]
    [InlineData("{\"d\":\"int32\",\"l\":1048577,\"v\":[]}", "Length must be less than or equal to 1048576")]
    [InlineData("{\"d\":\"int32\",\"v\":[1],\"l\":2}", "Declared length does not match the number of category set values")]
    [InlineData("{\"d\":\"int32\",\"v\":[1,2],\"l\":1}", "Declared length does not match the number of category set values")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":[1,2]}", "Series values exceed the allowed length")]
    [InlineData("{\"v\":[1],\"d\":\"int32\"}", "Cannot read category set without data type")]
    [InlineData("{\"l\":1,\"v\":[1]}", "Cannot read category set without data type")]
    [InlineData("{\"d\":\"money\",\"v\":[1]}", "Unsupported data type: money")]
    [InlineData("{\"d\":\"\",\"v\":[1]}", "Unsupported data type: ")]
    [InlineData("{\"d\":\"int32\",\"v\":{}}", "Expected start of array")]
    [InlineData("{\"d\":\"int32\",\"v\":1}", "Expected start of array")]
    [InlineData("{\"d\":\"int32\",\"v\":null}", "Expected start of array")]
    [InlineData("{\"d\":\"int32\",\"v\":[1],\"x\":1}", "Unexpected property name: x")]
    [InlineData("{\"name\":\"a\",\"d\":\"int32\",\"v\":[1]}", "Unexpected property name: name")]
    [InlineData("{}", "Cannot read category set")]
    [InlineData("{\"d\":\"int32\"}", "Cannot read category set")]
    [InlineData("{\"d\":\"int32\",\"l\":0}", "Cannot read category set")]
    [InlineData("{\"d\":\"int32\",\"v\":[1,2,1]}", "Category set values must be unique")]
    [InlineData("{\"d\":\"string\",\"l\":2,\"v\":[\"a\",\"a\"]}", "Category set values must be unique")]
    [InlineData("{\"d\":\"na_int32\",\"v\":[null,1,\"NA\"]}", "Category set values must be unique")]
    [InlineData("{\"d\":\"float64\",\"v\":[\"NaN\",\"NA\"]}", "Category set values must be unique")]
    [InlineData("{\"d\":\"int32\",\"v\":[\"1\"]}", "Expected number value")]
    [InlineData("{\"d\":\"int32\",\"v\":[null]}", "Expected number value")]
    [InlineData("{\"d\":\"na_int8\",\"v\":[127]}", "Invalid series element value")]
    [InlineData("{\"d\":\"string\",\"v\":[null]}", "Expected non-null string value")]
    [InlineData("{\"d\":\"char\",\"v\":[\"ab\"]}", "Expected non-null string with single character")]
    [InlineData("{\"d\":\"bool\",\"v\":[1]}", "Expected boolean value")]
    [InlineData("{\"d\":\"datetime\",\"v\":[\"not-a-date\"]}", "Expected valid DateTime string")]
    [InlineData("{\"d\":\"datetimeoffset\",\"v\":[1]}", "Expected valid DateTimeOffset string")]
    [InlineData("{\"d\":\"int32\",\"v\":[[1]]}", "Expected scalar series value")]
    [InlineData("{\"d\":\"int32\",\"v\":[{}]}", "Expected scalar series value")]
    public void Read_MalformedCategorySet_ThrowsJsonException(string json, string expectedMessage)
    {
        var exception = Assert.Throws<JsonException>(() => Read(json));

        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"d\":\"int32\",\"l\":2,\"v\":[1]}")]
    [InlineData("{\"d\":\"string\",\"l\":1,\"v\":[]}")]
    public void Read_FewerValuesThanTheDeclaredLength_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => Read(json));
    }

    [Theory]
    [InlineData("{\"d\":", false, "Data type must be specified as a string")]
    [InlineData("{\"d\": /*c*/", true, "Data type must be specified as a string")]
    [InlineData("{\"d\":\"int32\",\"l\":", false, "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"v\":", false, "Expected start of array")]
    [InlineData("{\"d\":\"int32\",\"v\":[1,", false, "Expected end of array")]
    [InlineData("{\"d\":\"int32\",\"v\":[1]", false, "Expected end of object")]
    [InlineData("{\"d\":\"int32\",", false, "Expected end of object")]
    [InlineData("{ /*c*/", true, "Expected end of object")]
    public void Read_TruncatedCategorySet_ThrowsJsonException(string json, bool allowComments, string expectedMessage)
    {
        var exception = Assert.Throws<JsonException>(() => Read(json, allowComments, isFinalBlock: false));

        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteCategorySet_ElementTypeWithoutATypeTag_ThrowsJsonException()
    {
        var exception = Assert.Throws<JsonException>(() => Write(new CategorySet<Guid>([Guid.Empty])));

        Assert.Contains("Unsupported series type", exception.Message, StringComparison.Ordinal);
        _ = Assert.Throws<JsonException>(() => Write(new ReadOnlyCategorySet<TimeSpan>([TimeSpan.Zero], ordered: false)));
    }

    [Fact]
    public void WriteCategorySet_RejectsExcessiveLengthBeforeEnumerating()
    {
        _ = Assert.Throws<JsonException>(() => Write(new OversizedCategories()));
    }

    private sealed class OversizedCategories : HashSet<int>, IReadOnlyCategorySet<int>
    {
        int IReadOnlyCollection<int>.Count => CoverageJson.MaximumSerializedLength + 1;

        public bool IsEmpty => false;

        IEnumerator<int> IEnumerable<int>.GetEnumerator() => throw new NotSupportedException();
    }

    [Fact]
    public void WriteCategorySet_NullArguments_ThrowArgumentNullException()
    {
        var set = new CategorySet<int>([1]);

        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => CategorySetJsonWriter.WriteCategorySet(writer, null!, s_options)));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => CategorySetJsonWriter.WriteCategorySet<int>(writer, null!, s_options)));
        _ = Assert.Throws<ArgumentNullException>(() => CategorySetJsonWriter.WriteCategorySet<int>(null!, set, s_options));
        _ = Assert.Throws<ArgumentNullException>(
            () => CategorySetJsonWriter.WriteCategorySet(null!, (IReadOnlyCategorySet)set, s_options));
    }
}
