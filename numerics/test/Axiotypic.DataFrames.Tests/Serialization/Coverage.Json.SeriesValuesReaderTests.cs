// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Direct reads through <see cref="SeriesValuesJsonReader"/>: what it accepts, and the
/// <see cref="JsonException"/> each kind of malformed values object raises.
/// </summary>
public class CoverageJsonSeriesValuesReaderTests
{
    [Fact]
    public void EscapedPropertyNamesAndTypeTagsAreDecoded()
    {
        var values = ReadValues("""{"\u0064":"int\u00332","\u0076":[1]}""");
        Assert.IsType<Series<int>>(values);
    }

    [Fact]
    public void ShortScalars_DecodeEscapesAndRejectOversizedTokens()
    {
        var floats = Assert.IsType<Series<double>>(ReadValues(
            """{"d":"float64","v":["\u002d\u0049\u006e\u0066\u0069\u006e\u0069\u0074\u0079"]}"""));
        Assert.Equal(double.NegativeInfinity, floats[0]);

        var longText = new string('X', 32768);
        foreach (var tag in new[] { "char", "na_char", "float32", "na_float64", "na_int32" })
        {
            var json = $$"""{"d":"{{tag}}","v":["{{longText}}"]}""";
            _ = Assert.Throws<JsonException>(() => ReadValues(json));
        }

        _ = Assert.Throws<JsonException>(() => ReadValues("""{"d":"char","v":["\ud800"]}"""));
    }

    [Fact]
    public void AnElementOutsideItsCategorySet_CannotAddLinesOrLongStringsToDiagnostics()
    {
        var forged = "b\r\nFORGED\u2028LINE\u202e";
        var longText = new string('x', 1000);

        foreach (var element in new[] { forged, longText })
        {
            var values = JsonSerializer.Serialize(new[] { element });
            var json = "{\"cat\":{\"d\":\"string\",\"v\":[\"a\"]},\"vec\":{\"d\":\"string\",\"v\":" + values + "}}";
            var error = Assert.Throws<JsonException>(
                () => JsonSerializer.Deserialize<Series>(json, DataFrameJsonSharedOptions.Reflected)).ToString();

            Assert.DoesNotContain("\nFORGED", error, StringComparison.Ordinal);
            Assert.DoesNotContain('\u2028', error);
            Assert.DoesNotContain('\u202e', error);
            Assert.DoesNotContain(new string('x', 65), error, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void RejectedNamesAndValuesCannotAddLinesOrLongStringsToDiagnostics()
    {
        var input = new string('x', 1024);
        foreach (var json in new[]
        {
            JsonSerializer.Serialize(new Dictionary<string, int> { [input] = 1 }),
            """{"d":"bad\r\nlabel","v":[]}""",
            """{"d":"na_int32","v":["bad\r\nvalue"]}""",
        })
        {
            var error = Assert.Throws<JsonException>(() => ReadValues(json));
            Assert.DoesNotContain(input, error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("bad", error.Message, StringComparison.Ordinal);
        }
    }

    public static TheoryData<string> Tags => CoverageJson.Tags;

    private static Series? ReadValues(string json, bool allowComments = false, bool isFinalBlock = true)
    {
        return CoverageJson.Read(
            json,
            (ref reader) => SeriesValuesJsonReader.ReadValues(ref reader, SeriesJsonFormat.Default),
            allowComments,
            isFinalBlock);
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void ReadValues_OfEveryElementType_ReadsTheSampleValues(string tag)
    {
        var typeCase = CoverageJson.Case(tag);

        var series = ReadValues(typeCase.ValuesJson);

        typeCase.AssertSeries(series);
        Assert.IsType(typeCase.SeriesType, series);
        typeCase.AssertEmptySeries(ReadValues(typeCase.EmptyValuesJson));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void ReadValues_LengthIsOptionalAndMayFollowTheValues(string tag)
    {
        var typeCase = CoverageJson.Case(tag);

        typeCase.AssertSeries(ReadValues("{\"d\":\"" + tag + "\",\"v\":" + typeCase.ArrayJson + "}"));
        typeCase.AssertSeries(
            ReadValues("{\"d\":\"" + tag + "\",\"v\":" + typeCase.ArrayJson + ",\"l\":" + typeCase.Count + "}"));
        typeCase.AssertEmptySeries(ReadValues("{\"d\":\"" + tag + "\",\"v\":[]}"));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void ReadValues_TypeTagIsNotCaseSensitive(string tag)
    {
        var typeCase = CoverageJson.Case(tag);
        ArgumentNullException.ThrowIfNull(tag);
        var json = "{\"d\":\"" + tag.ToUpperInvariant() + "\",\"v\":" + typeCase.ArrayJson + "}";

        typeCase.AssertSeries(ReadValues(json));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void ReadValues_SkipsCommentsAroundEveryToken(string tag)
    {
        var typeCase = CoverageJson.Case(tag);
        var json = "{/*a*/\"d\":/*b*/\"" + tag + "\",/*c*/\"l\":/*d*/" + typeCase.Count + ",/*e*/\"v\":/*f*/[/*g*/"
            + string.Join(",/*h*/", typeCase.ElementJson) + "/*i*/]/*j*/}";

        typeCase.AssertSeries(ReadValues(json, allowComments: true));
    }

    [Fact]
    public void ReadValues_FloatingPointSeries_AcceptsNamedLiteralsInAnyCase()
    {
        AssertNamedLiterals<double>(SeriesDataTypeLabel.Float64);
        AssertNamedLiterals<float>(SeriesDataTypeLabel.Float32);
        AssertNamedLiterals<Half>(SeriesDataTypeLabel.Float16);

        static void AssertNamedLiterals<T>(string tag)
            where T : struct, IFloatingPointIeee754<T>
        {
            const string values = "[\"NaN\",\"nan\",\"NA\",\"na\",\"Infinity\",\"INFINITY\",\"-Infinity\",\"-infinity\",1.5,2]";
            var series = Assert.IsType<Series<T>>(ReadValues("{\"d\":\"" + tag + "\",\"v\":" + values + "}"));
            var span = series.AsReadOnlySpan();

            Assert.Equal(10, span.Length);
            Assert.True(T.IsNaN(span[0]));
            Assert.True(T.IsNaN(span[1]));
            Assert.True(T.IsNaN(span[2]));
            Assert.True(T.IsNaN(span[3]));
            Assert.True(T.IsPositiveInfinity(span[4]));
            Assert.True(T.IsPositiveInfinity(span[5]));
            Assert.True(T.IsNegativeInfinity(span[6]));
            Assert.True(T.IsNegativeInfinity(span[7]));
            Assert.Equal(T.CreateChecked(1.5), span[8]);
            Assert.Equal(T.CreateChecked(2), span[9]);
        }
    }

    [Fact]
    public void ReadValues_NaFloatingPointSeries_ReadsNaLiteralsAsNaAndKeepsInfinities()
    {
        AssertNaLiterals<double>(SeriesDataTypeLabel.NaFloat64);
        AssertNaLiterals<float>(SeriesDataTypeLabel.NaFloat32);
        AssertNaLiterals<Half>(SeriesDataTypeLabel.NaFloat16);

        static void AssertNaLiterals<T>(string tag)
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        {
            const string values = "[\"NaN\",\"na\",\"Null\",null,\"Infinity\",\"-infinity\",1.5]";
            var series = Assert.IsType<Series<NaFloat<T>>>(ReadValues("{\"d\":\"" + tag + "\",\"v\":" + values + "}"));
            var span = series.AsReadOnlySpan();

            Assert.Equal(7, span.Length);
            Assert.True(span[0].IsNa);
            Assert.True(span[1].IsNa);
            Assert.True(span[2].IsNa);
            Assert.True(span[3].IsNa);
            Assert.Equal(new NaFloat<T>(T.PositiveInfinity), span[4]);
            Assert.Equal(new NaFloat<T>(T.NegativeInfinity), span[5]);
            Assert.Equal(new NaFloat<T>(T.CreateChecked(1.5)), span[6]);
        }
    }

    [Fact]
    public void ReadValues_NaIntegerSeries_ReadsNaLiteralsAsNa()
    {
        AssertNaLiterals<long>(SeriesDataTypeLabel.NaInt64);
        AssertNaLiterals<ulong>(SeriesDataTypeLabel.NaUInt64);
        AssertNaLiterals<int>(SeriesDataTypeLabel.NaInt32);
        AssertNaLiterals<uint>(SeriesDataTypeLabel.NaUInt32);
        AssertNaLiterals<short>(SeriesDataTypeLabel.NaInt16);
        AssertNaLiterals<ushort>(SeriesDataTypeLabel.NaUInt16);
        AssertNaLiterals<sbyte>(SeriesDataTypeLabel.NaInt8);
        AssertNaLiterals<byte>(SeriesDataTypeLabel.NaUInt8);
        AssertNaLiterals<DateTime64>(SeriesDataTypeLabel.NaDateTime64);

        static void AssertNaLiterals<T>(string tag)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        {
            const string values = "[\"NA\",\"nan\",\"Null\",null,1]";
            var series = Assert.IsType<Series<NaInt<T>>>(ReadValues("{\"d\":\"" + tag + "\",\"v\":" + values + "}"));
            var span = series.AsReadOnlySpan();

            Assert.Equal(5, span.Length);
            Assert.True(span[0].IsNa);
            Assert.True(span[1].IsNa);
            Assert.True(span[2].IsNa);
            Assert.True(span[3].IsNa);
            Assert.Equal(new NaInt<T>(T.One), span[4]);
        }
    }

    [Fact]
    public void ReadValues_FloatingPointPreservesNegativeZeroAndRoundsOnce()
    {
        var doubles = Assert.IsType<Series<double>>(ReadValues("""{"d":"float64","v":[-0]}"""));
        var singles = Assert.IsType<Series<float>>(
            ReadValues("""{"d":"float32","v":[-0,1.000000059604644775390626]}"""));
        var halves = Assert.IsType<Series<Half>>(
            ReadValues("""{"d":"float16","v":[-0,1.000488281250000001]}"""));

        Assert.True(double.IsNegative(doubles[0]));
        Assert.True(float.IsNegative(singles[0]));
        Assert.True(Half.IsNegative(halves[0]));
        // Both decimals lie just above the midpoint between 1 and its successor.
        Assert.Equal(float.BitIncrement(1), singles[1]);
        Assert.Equal(Half.BitIncrement(Half.One), halves[1]);
    }

    [Fact]
    public void ReadValues_WholeNumberExponentCanOffsetALongMantissa()
    {
        var zeros = new string('0', 1_000_000);
        var values = Assert.IsType<Series<int>>(
            ReadValues("{\"d\":\"int32\",\"v\":[0." + zeros + "1e1000001,1" + zeros + "0e-1000001]}"));
        Assert.Equal([1, 1], values.ToArray());
    }

    [Fact]
    public void ReadValues_FloatingPointSeries_ReadsIntegersAndExponentForm()
    {
        var doubles = Assert.IsType<Series<double>>(
            ReadValues("{\"d\":\"float64\",\"v\":[1,-2,18446744073709551615,1e-3,2.5E2]}"));
        Assert.Equal([1d, -2d, 18446744073709551615d, 0.001, 250d], doubles.ToArray());

        var singles = Assert.IsType<Series<float>>(ReadValues("{\"d\":\"float32\",\"v\":[1,-2,1e-3,0.1]}"));
        Assert.Equal([1f, -2f, 0.001f, 0.1f], singles.ToArray());

        var halves = Assert.IsType<Series<Half>>(ReadValues("{\"d\":\"float16\",\"v\":[1,-2,0.5]}"));
        Assert.Equal([(Half)1f, (Half)(-2f), (Half)0.5f], halves.ToArray());
    }

    [Fact]
    public void ReadValues_NaStringAndNaCharSeries_KeepEmptyAndEscapedText()
    {
        var strings = Assert.IsType<Series<NaValue<string>>>(
            ReadValues("{\"d\":\"na_string\",\"v\":[\"\",null,\"\\u00e9\\n\",\"NA\"]}"));
        Assert.Equal<NaValue<string>>([string.Empty, NaValue<string>.Na, "\u00e9\n", "NA"], strings.ToArray());
        Assert.True(strings[3].HasValue);

        var chars = Assert.IsType<Series<NaValue<char>>>(ReadValues("{\"d\":\"na_char\",\"v\":[\"\\u0041\",null,\"\\t\"]}"));
        Assert.Equal<NaValue<char>>(['A', NaValue<char>.Na, '\t'], chars.ToArray());
    }

    [Fact]
    public void ReadValues_DeclaredLengthAboveTheInitialCapacity_ReadsEveryValue()
    {
        const int length = 5000;
        var expected = Enumerable.Range(0, length).Select(i => (byte)(i % 256)).ToArray();
        var values = string.Join(',', expected);

        var series = Assert.IsType<Series<byte>>(
            ReadValues("{\"d\":\"uint8\",\"l\":" + length + ",\"v\":[" + values + "]}"));

        Assert.Equal(expected.AsSpan(), series.AsReadOnlySpan());

        _ = Assert.Throws<JsonException>(() => ReadValues("{\"d\":\"uint8\",\"l\":" + length + ",\"v\":[1,2,3]}"));
    }

    [Theory]
    [InlineData("[1]", "Expected start of object")]
    [InlineData("\"int32\"", "Expected start of object")]
    [InlineData("7", "Expected start of object")]
    [InlineData("{\"d\":null,\"v\":[1]}", "Data type must be specified as a string")]
    [InlineData("{\"d\":7,\"v\":[1]}", "Data type must be specified as a string")]
    [InlineData("{\"d\":[\"int32\"],\"v\":[1]}", "Data type must be specified as a string")]
    [InlineData("{\"d\":\"int32\",\"d\":\"int32\",\"v\":[1]}", "data type must be specified only once")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"l\":1,\"v\":[1]}", "length must be specified only once")]
    [InlineData("{\"d\":\"int32\",\"v\":[1],\"v\":[1]}", "values must be specified only once")]
    [InlineData("{\"d\":\"int32\",\"l\":1.5,\"v\":[1]}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":\"1\",\"v\":[1]}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":null,\"v\":[1]}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":[1],\"v\":[1]}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":4294967296,\"v\":[1]}", "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"l\":-1,\"v\":[]}", "Length must be greater than or equal to zero")]
    [InlineData("{\"d\":\"int32\",\"l\":1048577,\"v\":[]}", "Length must be less than or equal to 1048576")]
    [InlineData("{\"d\":\"int32\",\"l\":2147483647,\"v\":[]}", "Length must be less than or equal to 1048576")]
    [InlineData("{\"d\":\"int32\",\"v\":[1],\"l\":2}", "Declared length does not match the number of values")]
    [InlineData("{\"d\":\"int32\",\"v\":[1,2],\"l\":1}", "Declared length does not match the number of values")]
    [InlineData("{\"d\":\"int32\",\"l\":1,\"v\":[1,2]}", "Series values exceed the allowed length")]
    [InlineData("{\"d\":\"string\",\"l\":0,\"v\":[\"a\"]}", "Series values exceed the allowed length")]
    [InlineData("{\"v\":[1],\"d\":\"int32\"}", "Cannot read series values without data type")]
    [InlineData("{\"l\":1,\"v\":[1]}", "Cannot read series values without data type")]
    [InlineData("{\"d\":\"money\",\"v\":[1]}", "Unsupported data type: money")]
    [InlineData("{\"d\":\"int128\",\"v\":[1]}", "Unsupported data type: Int128")]
    [InlineData("{\"d\":\"\",\"v\":[1]}", "Unsupported data type: ")]
    [InlineData("{\"d\":\" int32\",\"v\":[1]}", "Unsupported data type:  int32")]
    [InlineData("{\"d\":\"int32\",\"v\":{}}", "Expected start of array")]
    [InlineData("{\"d\":\"int32\",\"v\":1}", "Expected start of array")]
    [InlineData("{\"d\":\"int32\",\"v\":\"1\"}", "Expected start of array")]
    [InlineData("{\"d\":\"int32\",\"v\":null}", "Expected start of array")]
    [InlineData("{\"d\":\"int32\",\"v\":[1],\"x\":1}", "Unexpected property name: x")]
    [InlineData("{\"d\":\"int32\",\"v\":[1],\"ord\":false}", "Unexpected property name: ord")]
    [InlineData("{\"ord\":true,\"d\":\"int32\",\"v\":[1]}", "Unexpected property name: ord")]
    [InlineData("{\"D\":\"int32\",\"v\":[1]}", "Unexpected property name: D")]
    [InlineData("{\"name\":\"a\",\"d\":\"int32\",\"v\":[1]}", "Unexpected property name: name")]
    [InlineData("{}", "Series values must be specified")]
    [InlineData("{\"d\":\"int32\"}", "Series values must be specified")]
    [InlineData("{\"d\":\"int32\",\"l\":0}", "Series values must be specified")]
    public void ReadValues_MalformedValuesObject_ThrowsJsonException(string json, string expectedMessage)
    {
        var exception = Assert.Throws<JsonException>(() => ReadValues(json));

        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("int32", "[1]", 2)]
    [InlineData("string", "[]", 1)]
    [InlineData("na_bool", "[true,null]", 3)]
    [InlineData("float64", "[1.5]", 4097)]
    public void ReadValues_FewerValuesThanTheDeclaredLength_ThrowsJsonException(string tag, string values, int declaredLength)
    {
        _ = Assert.Throws<JsonException>(
            () => ReadValues("{\"d\":\"" + tag + "\",\"l\":" + declaredLength + ",\"v\":" + values + "}"));
    }

    [Theory]
    [InlineData("int32", "[\"1\"]", "Expected number value")]
    [InlineData("int32", "[null]", "Expected number value")]
    [InlineData("int32", "[true]", "Expected number value")]
    [InlineData("uint8", "[\"NaN\"]", "Expected number value")]
    [InlineData("int64", "[\"Infinity\"]", "Expected number value")]
    [InlineData("datetime64", "[\"2026-11-13T00:00:00Z\"]", "Expected number value")]
    [InlineData("float64", "[\"NULL\"]", "Expected number value")]
    [InlineData("float64", "[null]", "Expected number value")]
    [InlineData("float32", "[\"1.5\"]", "Expected number value")]
    [InlineData("float16", "[false]", "Expected number value")]
    [InlineData("na_int32", "[\"x\"]", "Invalid string value for number.")]
    [InlineData("na_int32", "[\"Infinity\"]", "Invalid string value for number.")]
    [InlineData("na_float64", "[\"x\"]", "Invalid string value for number.")]
    [InlineData("na_float16", "[\"1.5\"]", "Invalid string value for number.")]
    [InlineData("na_int32", "[true]", "Expected number value")]
    [InlineData("na_float32", "[false]", "Expected number value")]
    [InlineData("na_int8", "[127]", "Invalid series element value")]
    [InlineData("na_uint8", "[255]", "Invalid series element value")]
    [InlineData("na_int16", "[32767]", "Invalid series element value")]
    [InlineData("na_uint16", "[65535]", "Invalid series element value")]
    [InlineData("na_int32", "[2147483647]", "Invalid series element value")]
    [InlineData("na_uint32", "[4294967295]", "Invalid series element value")]
    [InlineData("na_int64", "[9223372036854775807]", "Invalid series element value")]
    [InlineData("na_uint64", "[18446744073709551615]", "Invalid series element value")]
    [InlineData("na_datetime64", "[253402300799999]", "Invalid series element value")]
    [InlineData("string", "[1]", "Expected non-null string value")]
    [InlineData("string", "[null]", "Expected non-null string value")]
    [InlineData("string", "[true]", "Expected non-null string value")]
    [InlineData("na_string", "[1]", "Expected string or null value")]
    [InlineData("na_string", "[false]", "Expected string or null value")]
    [InlineData("date", "[null]", "Expected a date")]
    [InlineData("date", "[1]", "Expected a date")]
    [InlineData("na_date", "[true]", "Expected a date")]
    [InlineData("datetime", "[\"not-a-date\"]", "Expected valid DateTime string")]
    [InlineData("datetime", "[\"\"]", "Expected valid DateTime string")]
    [InlineData("datetime", "[1763000000000]", "Expected valid DateTime string")]
    [InlineData("datetime", "[null]", "Expected valid DateTime string")]
    [InlineData("na_datetime", "[\"not-a-date\"]", "Expected valid DateTime string or null")]
    [InlineData("na_datetime", "[1]", "Expected valid DateTime string or null")]
    [InlineData("datetimeoffset", "[\"not-a-date\"]", "Expected valid DateTimeOffset string")]
    [InlineData("datetimeoffset", "[1]", "Expected valid DateTimeOffset string")]
    [InlineData("datetimeoffset", "[null]", "Expected valid DateTimeOffset string")]
    [InlineData("na_datetimeoffset", "[\"not-a-date\"]", "Expected valid DateTimeOffset string or null")]
    [InlineData("na_datetimeoffset", "[true]", "Expected valid DateTimeOffset string or null")]
    [InlineData("char", "[\"ab\"]", "Expected non-null string with single character")]
    [InlineData("char", "[\"\"]", "Expected non-null string with single character")]
    [InlineData("char", "[\"\\uD83D\\uDE00\"]", "Expected non-null string with single character")]
    [InlineData("char", "[97]", "Expected non-null string with single character")]
    [InlineData("char", "[null]", "Expected non-null string with single character")]
    [InlineData("na_char", "[\"ab\"]", "Expected non-null string with single character")]
    [InlineData("na_char", "[\"\"]", "Expected non-null string with single character")]
    [InlineData("na_char", "[97]", "Expected non-null string with single character")]
    [InlineData("bool", "[1]", "Expected boolean value")]
    [InlineData("bool", "[\"true\"]", "Expected boolean value")]
    [InlineData("bool", "[null]", "Expected boolean value")]
    [InlineData("na_bool", "[0]", "Expected boolean or null value")]
    [InlineData("na_bool", "[\"false\"]", "Expected boolean or null value")]
    [InlineData("string", "[[\"a\"]]", "Expected scalar series value")]
    [InlineData("na_bool", "[true,{}]", "Expected scalar series value")]
    [InlineData("float64", "[[]]", "Expected scalar series value")]
    [InlineData("na_string", "[{\"value\":\"a\"}]", "Expected scalar series value")]
    public void ReadValues_ElementThatDoesNotFitTheElementType_ThrowsJsonException(
        string tag,
        string values,
        string expectedMessage)
    {
        var exception = Assert.Throws<JsonException>(() => ReadValues("{\"d\":\"" + tag + "\",\"v\":" + values + "}"));

        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"d\":", false, "Data type must be specified as a string")]
    [InlineData("{\"d\": /*c*/", true, "Data type must be specified as a string")]
    [InlineData("{\"d\":\"int32\",\"l\":", false, "Length must be a valid 32-bit integer")]
    [InlineData("{\"d\":\"int32\",\"v\":", false, "Expected start of array")]
    [InlineData("{\"d\":\"int32\",\"v\":[1,", false, "Expected end of array")]
    [InlineData("{\"d\":\"int32\",\"v\":[", false, "Expected end of array")]
    [InlineData("{\"d\":\"int32\",\"v\":[1]", false, "Expected end of object")]
    [InlineData("{\"d\":\"int32\",", false, "Expected end of object")]
    [InlineData("{ /*c*/", true, "Expected end of object")]
    public void ReadValues_TruncatedValuesObject_ThrowsJsonException(string json, bool allowComments, string expectedMessage)
    {
        var exception = Assert.Throws<JsonException>(() => ReadValues(json, allowComments, isFinalBlock: false));

        Assert.Contains(expectedMessage, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TypedReaders_RejectAnUnsupportedElementTypeBeforeReadingValues()
    {
        Check((ref reader) => SeriesValuesJsonReader.ReadNumberValues<nint>(ref reader, 1));
        Check((ref reader) => SeriesValuesJsonReader.ReadNaNumberValues<NaInt<nint>, nint>(ref reader, 1));

        static void Check(CoverageJsonReadFunc<Series> read)
        {
            var token = JsonTokenType.None;
            _ = Assert.Throws<ArgumentException>(() =>
            {
                var reader = new Utf8JsonReader("[1]"u8);
                _ = reader.Read();
                try
                {
                    _ = read(ref reader);
                }
                finally
                {
                    token = reader.TokenType;
                }
            });
            Assert.Equal(JsonTokenType.StartArray, token);
        }
    }

    [Fact]
    public void TypedReaders_ReadAnArrayOfTheirElementType()
    {
        var utc = new DateTime(2026, 11, 13, 1, 2, 3, DateTimeKind.Utc);
        var offset = new DateTimeOffset(2026, 11, 13, 1, 2, 3, TimeSpan.FromHours(2));

        Assert.Equal(
            [1L, -2L],
            CoverageJson.Read("[1,-2]", (ref reader) => SeriesValuesJsonReader.ReadNumberValues<long>(ref reader, 2)).ToArray());
        Assert.Equal(
            [new DateOnly(2024, 2, 29)],
            CoverageJson.Read("""["2024-02-2\u0039"]""", (ref reader) => SeriesValuesJsonReader.ReadDateOnlyValues(ref reader, 1)).ToArray());
        Assert.Equal<NaValue<DateOnly>>(
            [DateOnly.MinValue, default],
            CoverageJson.Read("""["0001-01-01",null]""", (ref reader) => SeriesValuesJsonReader.ReadNaDateOnlyValues(ref reader, -1)).ToArray());
        Assert.Equal<NaValue<decimal>>(
            [0m, NaValue<decimal>.Na, 1e-28m],
            CoverageJson.Read("[0,null,10e-29]", (ref reader) => SeriesValuesJsonReader.ReadNaDecimalValues(ref reader, -1)).ToArray());
        Assert.Equal<NaInt<int>>(
            [1, NaInt<int>.Na],
            CoverageJson.Read("[1,null]", (ref reader) => SeriesValuesJsonReader.ReadNaNumberValues<NaInt<int>, int>(ref reader, -1)).ToArray());
        Assert.Equal(
            ["a", ""],
            CoverageJson.Read("[\"a\",\"\"]", (ref reader) => SeriesValuesJsonReader.ReadStringValues(ref reader, 2)).ToArray());
        Assert.Equal<NaValue<string>>(
            ["a", NaValue<string>.Na],
            CoverageJson.Read("[\"a\",null]", (ref reader) => SeriesValuesJsonReader.ReadNaStringValues(ref reader, -1)).ToArray());
        Assert.Equal(
            [utc],
            CoverageJson.Read("[\"2026-11-13T01:02:03Z\"]", (ref reader) => SeriesValuesJsonReader.ReadDateTimeValues(ref reader, 1)).ToArray());
        Assert.Equal<NaValue<DateTime>>(
            [NaValue<DateTime>.Na, utc],
            CoverageJson.Read("[null,\"2026-11-13T01:02:03Z\"]", (ref reader) => SeriesValuesJsonReader.ReadNaDateTimeValues(ref reader, 2)).ToArray());
        Assert.Equal(
            [offset],
            CoverageJson.Read("[\"2026-11-13T01:02:03+02:00\"]", (ref reader) => SeriesValuesJsonReader.ReadDateTimeOffsetValues(ref reader, -1)).ToArray());
        Assert.Equal<NaValue<DateTimeOffset>>(
            [offset, NaValue<DateTimeOffset>.Na],
            CoverageJson.Read("[\"2026-11-13T01:02:03+02:00\",null]", (ref reader) => SeriesValuesJsonReader.ReadNaDateTimeOffsetValues(ref reader, 2)).ToArray());
        Assert.Equal(
            ['x', '"'],
            CoverageJson.Read("[\"x\",\"\\\"\"]", (ref reader) => SeriesValuesJsonReader.ReadCharValues(ref reader, 2)).ToArray());
        Assert.Equal<NaValue<char>>(
            ['x', NaValue<char>.Na],
            CoverageJson.Read("[\"x\",null]", (ref reader) => SeriesValuesJsonReader.ReadNaCharValues(ref reader, -1)).ToArray());
        Assert.Equal(
            [true, false],
            CoverageJson.Read("[true,false]", (ref reader) => SeriesValuesJsonReader.ReadBooleanValues(ref reader, 2)).ToArray());
        Assert.Equal<NaValue<bool>>(
            [true, NaValue<bool>.Na, false],
            CoverageJson.Read("[true,null,false]", (ref reader) => SeriesValuesJsonReader.ReadNaBooleanValues(ref reader, 3)).ToArray());
    }

    [Fact]
    public void DecimalArrayReaderRejectsRoundingAndWrongLengths()
    {
        _ = Assert.Throws<JsonException>(
            () => CoverageJson.Read("[null,1e-29]", (ref reader) => SeriesValuesJsonReader.ReadNaDecimalValues(ref reader, 2)));
        _ = Assert.Throws<JsonException>(
            () => CoverageJson.Read("[null,0]", (ref reader) => SeriesValuesJsonReader.ReadNaDecimalValues(ref reader, 1)));
    }

    [Fact]
    public void TypedReaders_FormatOtherThanDefault_ThrowsNotSupportedException()
    {
        const SeriesJsonFormat unknown = (SeriesJsonFormat)1;

        _ = Assert.Throws<NotSupportedException>(
            () => CoverageJson.Read("[1]", (ref reader) => SeriesValuesJsonReader.ReadNumberValues<int>(ref reader, 1, unknown)));
        _ = Assert.Throws<NotSupportedException>(
            () => CoverageJson.Read("[\"a\"]", (ref reader) => SeriesValuesJsonReader.ReadStringValues(ref reader, 1, unknown)));
        _ = Assert.Throws<NotSupportedException>(
            () => CoverageJson.Read("[true]", (ref reader) => SeriesValuesJsonReader.ReadNaBooleanValues(ref reader, 1, unknown)));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void ReadValues_FormatOtherThanDefault_ThrowsNotSupportedException(string tag)
    {
        var json = CoverageJson.Case(tag).ValuesJson;

        _ = Assert.Throws<NotSupportedException>(
            () => CoverageJson.Read(json, (ref reader) => SeriesValuesJsonReader.ReadValues(ref reader, (SeriesJsonFormat)1)));
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(int.MinValue)]
    [InlineData(CoverageJson.MaximumSerializedLength + 1)]
    [InlineData(int.MaxValue)]
    public void TypedReaders_LengthOutsideTheSerializationLimit_ThrowsJsonException(int length)
    {
        var exception = Assert.Throws<JsonException>(
            () => CoverageJson.Read("[]", (ref reader) => SeriesValuesJsonReader.ReadNumberValues<int>(ref reader, length)));

        Assert.Contains("Invalid series length", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("1")]
    [InlineData("null")]
    public void TypedReaders_ReaderNotOnAnArray_ThrowsJsonException(string json)
    {
        var exception = Assert.Throws<JsonException>(
            () => CoverageJson.Read(json, (ref reader) => SeriesValuesJsonReader.ReadNumberValues<int>(ref reader, -1)));

        Assert.Contains("Expected start of array", exception.Message, StringComparison.Ordinal);
    }
}
