// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics;

/// <summary>
/// One test for each defect that the coverage work of November 2026 found in existing code.
/// </summary>
public class DefectFixTests
{
    private static readonly JsonSerializerOptions s_options = NumericsJsonSharedOptions.Reflected;

    // -------- JSON: numbers the element type cannot hold --------

    [Theory]
    [InlineData("int8", "128")]
    [InlineData("uint8", "-1")]
    [InlineData("int32", "1e20")]
    [InlineData("int64", "18446744073709551615")]
    [InlineData("datetime64", "999999999999999999")]
    [InlineData("na_int8", "128")]
    [InlineData("na_datetime64", "999999999999999999")]
    public void ReadSeries_NumberOutsideTheElementTypesRange_ThrowsJsonException(string tag, string number)
    {
        var json = "{\"vec\":{\"d\":\"" + tag + "\",\"v\":[" + number + "]}}";

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, s_options));
    }

    [Theory]
    [InlineData("int32", "1.5")]
    [InlineData("na_int32", "-1.9")]
    [InlineData("datetime64", "1.9")]
    [InlineData("uint8", "0.5")]
    public void ReadSeries_FractionForAWholeNumberType_ThrowsJsonException(string tag, string number)
    {
        var json = "{\"vec\":{\"d\":\"" + tag + "\",\"v\":[" + number + "]}}";

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, s_options));
    }

    [Fact]
    public void ReadSeries_WholeNumberWrittenWithAFractionOrExponent_IsAccepted()
    {
        var series = JsonSerializer.Deserialize<Series>("""{"vec":{"d":"int32","v":[1.0,1e3,-2.0]}}""", s_options);

        Assert.Equal([1, 1000, -2], Assert.IsType<Series<int>>(series).ToArray());
    }

    [Fact]
    public void ReadSeries_FractionForAFloatingPointType_IsKept()
    {
        var series = JsonSerializer.Deserialize<Series>("""{"vec":{"d":"float64","v":[1.5]}}""", s_options);

        Assert.Equal([1.5], Assert.IsType<Series<double>>(series).ToArray());
    }

    // A double holds 53 bits, so a longer literal read through one comes back as a neighbouring value.
    [Theory]
    [InlineData("int64", "-9223372036854775809")]
    [InlineData("na_int64", "-9223372036854775809")]
    [InlineData("int64", "-9223372036854775808.5")]
    [InlineData("int64", "4503599627370497.5")]
    [InlineData("uint64", "9007199254740993.5")]
    [InlineData("int64", "4503599627370496.5")]
    [InlineData("int64", "150e-2")]
    [InlineData("int32", "1.00000000000000000000000000000001")]
    [InlineData("int32", "1e-400")]
    [InlineData("uint64", "18446744073709551616")]
    [InlineData("uint64", "-1.0")]
    [InlineData("int64", "12345678901234567890123456789012345678901234567890")]
    [InlineData("int8", "1.28e2")]
    public void ReadSeries_LongLiteralThatADoubleWouldRound_ThrowsJsonException(string tag, string number)
    {
        var json = "{\"vec\":{\"d\":\"" + tag + "\",\"v\":[" + number + "]}}";

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, s_options));
    }

    [Fact]
    public void ReadSeries_LongWholeNumberWrittenWithAFractionOrExponent_KeepsEveryDigit()
    {
        const string Json = """{"vec":{"d":"int64","v":[9007199254740993.0,-9223372036854775808.0,9223372036854775807e0]}}""";

        var series = JsonSerializer.Deserialize<Series>(Json, s_options);

        Assert.Equal(
            [9007199254740993L, long.MinValue, long.MaxValue],
            Assert.IsType<Series<long>>(series).ToArray());

        var unsigned = JsonSerializer.Deserialize<Series>(
            """{"vec":{"d":"uint64","v":[18446744073709551615.0]}}""", s_options);

        Assert.Equal([ulong.MaxValue], Assert.IsType<Series<ulong>>(unsigned).ToArray());
    }

    [Theory]
    [InlineData("9223372036854775807.0", long.MaxValue)]
    [InlineData("-9223372036854775808e0", long.MinValue)]
    [InlineData("100e-2", 1L)]
    [InlineData("0.000001e6", 1L)]
    [InlineData("1.5E+1", 15L)]
    [InlineData("-0.0", 0L)]
    [InlineData("0e999999999999", 0L)]
    [InlineData("1.000000000000000000000000000000000000000000", 1L)]
    public void ReadSeries_WholeNumberInAnySpelling_IsReadFromItsDigits(string number, long expected)
    {
        var json = "{\"vec\":{\"d\":\"int64\",\"v\":[" + number + "]}}";

        var series = JsonSerializer.Deserialize<Series>(json, s_options);

        Assert.Equal([expected], Assert.IsType<Series<long>>(series).ToArray());
    }

    [Fact]
    public void ReadSeries_WholeNumberWrittenWithAFraction_FillsTheUnsignedRange()
    {
        var series = JsonSerializer.Deserialize<Series>(
            """{"vec":{"d":"uint64","v":[1e19,-0,1.8446744073709551615e19]}}""", s_options);

        Assert.Equal(
            [10_000_000_000_000_000_000UL, 0UL, ulong.MaxValue],
            Assert.IsType<Series<ulong>>(series).ToArray());
    }

    // A JSON number is finite, so one that becomes infinity has overflowed the element type.
    [Theory]
    [InlineData("float16", "100000")]
    [InlineData("float16", "-1e5")]
    [InlineData("float32", "1e39")]
    [InlineData("float32", "340282356779733661637539395458142568448")]
    [InlineData("float64", "1e309")]
    [InlineData("float64", "-1e999")]
    [InlineData("na_float32", "1e39")]
    [InlineData("na_float16", "65536")]
    public void ReadSeries_NumberBeyondAFloatingPointTypesRange_ThrowsJsonException(string tag, string number)
    {
        var json = "{\"vec\":{\"d\":\"" + tag + "\",\"v\":[" + number + "]}}";

        var exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, s_options));

        Assert.Contains("range", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadSeries_LargestAndSmallestFloatingPointValues_AreStillRead()
    {
        var singles = JsonSerializer.Deserialize<Series>(
            """{"vec":{"d":"float32","v":[3.4028235E+38,-3.4028235E+38,1e-60,"Infinity"]}}""", s_options);
        var halves = JsonSerializer.Deserialize<Series>("""{"vec":{"d":"float16","v":[65504,-65504]}}""", s_options);

        Assert.Equal(
            [float.MaxValue, float.MinValue, 0f, float.PositiveInfinity],
            Assert.IsType<Series<float>>(singles).ToArray());
        Assert.Equal([Half.MaxValue, Half.MinValue], Assert.IsType<Series<Half>>(halves).ToArray());
    }

    [Fact]
    public void ReadDataPoint_NumberBeyondTheRange_ThrowsJsonExceptionUnderEitherNumberHandling()
    {
        var strict = new JsonSerializerOptions(s_options) { NumberHandling = JsonNumberHandling.Strict };

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<double>>("[1e309,0]", strict));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<double>>("[1e309,0]", s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint3D<float>>("[0,1e39,0]", s_options));
    }

    [Theory]
    [InlineData("int32", "1e999")]
    [InlineData("int64", "1e30")]
    [InlineData("uint64", "-1e999")]
    [InlineData("datetime64", "1e40")]
    public void ReadSeries_WholeNumberFarOutsideTheRange_ReportsTheRange(string tag, string number)
    {
        var json = "{\"vec\":{\"d\":\"" + tag + "\",\"v\":[" + number + "]}}";

        var exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, s_options));

        Assert.Contains("range", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadDataPoint_NumberTheTypeCannotHold_ThrowsJsonException()
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<byte>>("[1,256]", s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<int>>("[1.7,2]", s_options));
    }

    [Fact]
    public void ReadValueLabels_FractionForAWholeNumberType_ThrowsJsonException()
    {
        const string Json = """{"d":"int32","l":1,"v":{"a":1.5}}""";

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ValueLabelCollection>(Json, s_options));
    }

    // -------- JSON: values a JSON string cannot carry --------

    [Fact]
    public void WriteSeries_LoneSurrogateCharacter_ThrowsRatherThanWritingAReplacement()
    {
        var series = Series.Create(['\uD83D', 'a']);
        var nullable = Series.Create<NaValue<char>>(['\uDE00', NaValue<char>.Na]);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(series, s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(nullable, s_options));
    }

    [Fact]
    public void WriteSeries_OrdinaryCharacters_StillRoundTrip()
    {
        var series = Series.Create<NaValue<char>>(['a', NaValue<char>.Na, 'é']);

        var json = JsonSerializer.Serialize(series, s_options);
        var read = JsonSerializer.Deserialize<Series>(json, s_options);

        Assert.Contains("""["a",null,""", json, StringComparison.Ordinal);
        Assert.True(series.Equals(Assert.IsType<Series<NaValue<char>>>(read)));
    }

    [Fact]
    public void WriteSeries_NullInAStringSeries_ThrowsBecauseTheReaderRejectsIt()
    {
        var series = Series.Create<string>(["a", null!]);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(series, s_options));
    }

    [Fact]
    public void WriteSeries_MissingStringAsNaValue_RoundTrips()
    {
        var series = Series.Create<NaValue<string>>(["a", NaValue<string>.Na]);

        var read = JsonSerializer.Deserialize<Series>(JsonSerializer.Serialize(series, s_options), s_options);

        Assert.True(series.Equals(Assert.IsType<Series<NaValue<string>>>(read)));
    }

    // -------- Conversions into the NA scalars --------

    [Fact]
    public void NaInt_CreateFromATypeOnlyTheSourceConverts_Succeeds()
    {
        Assert.Equal(42u, (uint)Create<NaInt<uint>, int>(42));
        Assert.Equal(42, (int)Create<NaInt<int>, uint>(42u));
        Assert.Equal(42, (int)Create<NaInt<int>, byte>(42));
        Assert.Equal(42, (int)Create<NaInt<int>, decimal>(42m));
        Assert.Equal(42L, (long)Create<NaInt<long>, ulong>(42UL));
        Assert.Equal(42, (int)Create<NaInt<int>, NaInt<uint>>(new NaInt<uint>(42)));
        Assert.Equal((byte)42, (byte)CreateTruncating<NaInt<byte>, double>(42.9));
    }

    [Fact]
    public void NaInt_CreateFromNaOrOutOfRange_KeepsItsRules()
    {
        Assert.True(Create<NaInt<int>, NaInt<uint>>(NaInt<uint>.Na).IsNa);
        _ = Assert.Throws<OverflowException>(() => Create<NaInt<byte>, int>(300));
        _ = Assert.Throws<OverflowException>(() => Create<NaInt<int>, uint>(uint.MaxValue));
    }

    [Fact]
    public void NaFloat_CreateFromATypeOnlyTheSourceConverts_Succeeds()
    {
        Assert.Equal(42.0, (double)Create<NaFloat<double>, uint>(42u));
        Assert.Equal(42.0, (double)Create<NaFloat<double>, byte>(42));
        Assert.Equal(42.0, (double)Create<NaFloat<double>, decimal>(42m));
        Assert.Equal(42.0, (double)Create<NaFloat<double>, NaInt<uint>>(new NaInt<uint>(42)));
    }

    [Fact]
    public void NaFloat_ValueThroughTheInterface_ThrowsWhenNa()
    {
        var na = Assert.IsAssignableFrom<INaValue>(NaFloat<double>.Na);
        var present = Assert.IsAssignableFrom<INaValue>(new NaFloat<double>(1.5));

        _ = Assert.Throws<NaValueException>(() => na.Value);
        _ = Assert.Throws<NaValueException>(() => TypedValue<NaFloat<double>, double>(NaFloat<double>.Na));
        Assert.Equal(1.5, present.Value);
        Assert.Equal(1.5, TypedValue<NaFloat<double>, double>(new NaFloat<double>(1.5)));
    }

    // -------- DateTime64 --------

    [Fact]
    public void DateTime64_ConvertsToEveryBuiltInNumberType()
    {
        var value = new DateTime64(5);

        Assert.Equal(5L, long.CreateChecked(value));
        Assert.Equal(5L, long.CreateSaturating(value));
        Assert.Equal(5L, long.CreateTruncating(value));
        Assert.Equal(5UL, ulong.CreateChecked(value));
        Assert.Equal(5u, uint.CreateChecked(value));
        Assert.Equal((byte)5, byte.CreateChecked(value));
        Assert.Equal(5m, decimal.CreateChecked(value));
        Assert.Equal(5, int.CreateChecked(value));
        Assert.Equal(5.0, double.CreateChecked(value));
    }

    [Fact]
    public void DateTime64_ConvertingOutOfRange_FollowsTheMode()
    {
        var value = new DateTime64(300);

        _ = Assert.Throws<OverflowException>(() => byte.CreateChecked(value));
        Assert.Equal(byte.MaxValue, byte.CreateSaturating(value));
        Assert.Equal((byte)44, byte.CreateTruncating(value));
    }

    [Fact]
    public void DateTime64_ToString_IsTheMillisecondCount()
    {
        Assert.Equal("5", new DateTime64(5).ToString());
        Assert.Equal("1709214330000", new DateTime64(1_709_214_330_000L).ToString());
    }

    [Theory]
    [InlineData("en-GB")]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void SeriesValue_ToString_OfADateTime64_DoesNotDependOnTheCulture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

        try
        {
            var value = new DateTime64(-1_709_214_330_000L);

            Assert.Equal("-1709214330000", SeriesValue.FromDateTime64(value).ToString());
            Assert.Equal("-1709214330000", SeriesValue.FromNaDateTime64(new NaInt<DateTime64>(value)).ToString());
            Assert.Equal(NaValue.NaValueLabel, SeriesValue.FromNaDateTime64(NaInt<DateTime64>.Na).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // -------- NaValue parsing --------

    [Fact]
    public void NaValue_Parse_RecognisesNaByItsCharacters()
    {
        // Neither argument is the interned "NA" literal.
        Assert.True(NaValue<int>.TryParse("xNA".AsSpan(1), null, out var fromSpan));
        Assert.True(fromSpan.IsNa);
        Assert.True(NaValue<int>.Parse(new string(['N', 'A']), null).IsNa);
        Assert.True(NaValue<string>.Parse("xNA".AsSpan(1), null).IsNa);
    }

    // -------- SeriesValue and null strings --------

    [Fact]
    public void SeriesValue_FromValue_AcceptsANullString()
    {
        var value = SeriesValue.FromValue<string>(null!);

        Assert.Equal(SeriesDataType.String, value.DataType);
        Assert.Equal("NULL", value.ToString());
        Assert.Equal(SeriesValue.FromString(null!), value);
    }

    [Fact]
    public void Series_GetValue_OfANullString_DoesNotThrow()
    {
        var series = Series.Create<string>(["a", null!]);
        var frame = new DataFrame([series]);

        Assert.Equal("NULL", series.GetValue(1).ToString());
        Assert.Equal("NULL", frame.Rows[1][0].ToString());
    }

    // -------- Element types a series cannot hold --------

    [Fact]
    public void Resampler_ElementTypeNoSeriesCanHold_ThrowsBeforeDoingAnyWork()
    {
        _ = Assert.Throws<ArgumentException>(() => Resampler.Resample<decimal>(
            [DateTimeOffset.UnixEpoch], [1m], ResamplingFrequency.Daily, ResamplingMethod.Sum));
        _ = Assert.Throws<ArgumentException>(() => Resampler.Resample<decimal>(
            ReadOnlySpan<DateTimeOffset>.Empty, [], ResamplingFrequency.Daily, ResamplingMethod.Sum));
    }

    [Fact]
    public void ReadOnlySeries_EmptyOfAnUnsupportedType_ThrowsArgumentException()
    {
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries<decimal>.Empty);
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries.Create(Array.Empty<decimal>()));
        _ = Assert.Throws<ArgumentException>(() => ReadOnlySeries.Create(ReadOnlySpan<Guid>.Empty));
    }

    [Fact]
    public void ReadOnlySeries_Empty_IsOneSharedInstance()
    {
        Assert.Same(ReadOnlySeries<int>.Empty, ReadOnlySeries<int>.Empty);
        Assert.Same(ReadOnlySeries<int>.Empty, ReadOnlySeries.Create(Array.Empty<int>()));
        Assert.Equal(0, ReadOnlySeries<int>.Empty.Length);
    }

    // -------- Series lengths --------

    [Fact]
    public void Series_NegativeLength_ThrowsArgumentOutOfRangeException()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Series<int>(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Series.Create<int>(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Series.Create(-1, 7));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Series.CreateUninitialized<int>(-1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => ReadOnlySeries.Create(-1, 7));
    }

    [Fact]
    public void ReadOnlySeries_CreateZeroesAndOnes_FillWithTheNamedConstant()
    {
        Assert.Equal([0.0, 0.0, 0.0], ReadOnlySeries.CreateZeroes<double>(3).ToArray());
        Assert.Equal([1, 1], ReadOnlySeries.CreateOnes<int>(2, "ones").ToArray());
        Assert.Equal("ones", ReadOnlySeries.CreateOnes<int>(2, "ones").Name);
    }

    // -------- 128-bit integers: held in memory, not carried by JSON --------

    [Fact]
    public void Series_OfWideIntegers_CanBeCreatedAndTagged()
    {
        var signed = Series.Create([Int128.MinValue, Int128.MaxValue], "wide");
        var unsigned = Series.Create([UInt128.MaxValue]);
        var nullable = Series.Create<NaInt<Int128>>([Int128.One, NaInt<Int128>.Na]);
        var nullableUnsigned = Series.Create<NaInt<UInt128>>([NaInt<UInt128>.Na]);

        Assert.Equal(SeriesDataType.Int128, signed.DataType);
        Assert.Equal(SeriesDataType.UInt128, unsigned.DataType);
        Assert.Equal(SeriesDataType.NaInt128, nullable.DataType);
        Assert.Equal(SeriesDataType.NaUInt128, nullableUnsigned.DataType);
        Assert.True(signed.IsNumeric);
        Assert.False(signed.IsNullable);
        Assert.False(unsigned.IsNullable);
        Assert.True(nullable.IsNullable);
        Assert.True(nullableUnsigned.IsNullable);
        Assert.Equal(Int128.MaxValue, signed[1]);
        Assert.Equal(Int128.MaxValue, signed.AsReadOnly().Max());
    }

    [Fact]
    public void SeriesValue_OfAWideInteger_RoundTripsThroughASeriesAndAFrame()
    {
        var series = Series.Create<NaInt<Int128>>([Int128.MinValue, NaInt<Int128>.Na], "wide");
        var frame = new DataFrame([series]);

        Assert.Equal(Int128.MinValue, (Int128)series.GetValue(0).ToNaInt128());
        Assert.True(series.GetValue(1).ToNaInt128().IsNa);
        Assert.Equal("-170141183460469231731687303715884105728", frame.Rows[0][0].ToString());
        Assert.Equal(NaValue.NaValueLabel, frame.Rows[1][0].ToString());
        Assert.Equal(SeriesValue.FromUInt128(UInt128.MaxValue), (SeriesValue)UInt128.MaxValue);
        Assert.NotEqual(SeriesValue.FromInt128(1), SeriesValue.FromInt64(1));
    }

    [Fact]
    public void WideIntegers_AreNotWrittenToJson()
    {
        var series = Series.Create([Int128.One], "wide");
        var nullable = Series.Create<NaInt<UInt128>>([UInt128.One]);
        var frame = new DataFrame([series]);

        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(series, s_options));
        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(series.AsReadOnly(), s_options));
        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize<Series>(nullable, s_options));
        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(frame, s_options));
        _ = Assert.Throws<NotSupportedException>(
            () => JsonSerializer.Serialize(series, NumericsJsonSharedOptions.SourceGenerated));
        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize<ValueLabelCollection>(
            new ValueLabelCollection<Int128>([new(Int128.One, "one")]), s_options));
    }

    // An empty set has no value for the element writer to refuse, so the set itself must be refused.
    [Fact]
    public void WideIntegers_AreNotWrittenToJson_EvenWhenTheCategoriesOrLabelsAreEmpty()
    {
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        _ = Assert.Throws<NotSupportedException>(
            () => CategorySetJsonWriter.WriteCategorySet(writer, new CategorySet<Int128>(), s_options));
        _ = Assert.Throws<NotSupportedException>(
            () => CategorySetJsonWriter.WriteCategorySet(writer, new CategorySet<NaInt<UInt128>>(), s_options));
        _ = Assert.Throws<NotSupportedException>(
            () => CategorySetJsonWriter.WriteCategorySet(writer, (ICategorySet)new CategorySet<UInt128>(), s_options));

        writer.Flush();
        Assert.Equal(0, stream.Length);

        _ = Assert.Throws<NotSupportedException>(
            () => JsonSerializer.Serialize<ValueLabelCollection>(new ValueLabelCollection<UInt128>(), s_options));
        _ = Assert.Throws<NotSupportedException>(
            () => JsonSerializer.Serialize<ValueLabelCollection>(new ValueLabelCollection<NaInt<Int128>>(), s_options));
    }

    [Theory]
    [InlineData("int128")]
    [InlineData("uint128")]
    [InlineData("na_int128")]
    [InlineData("na_uint128")]
    public void WideIntegers_AreNotReadFromJson(string tag)
    {
        var json = "{\"vec\":{\"d\":\"" + tag + "\",\"v\":[1]}}";

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series>(json, s_options));
    }

    // A typed target and the source-generated options fail in the same way as the base type does.
    [Fact]
    public void WideIntegers_AreNotReadFromJson_ForATypedTargetAndTheDefaultOptions()
    {
        AssertNotRead<Int128>("int128");
        AssertNotRead<UInt128>("uint128");
        AssertNotRead<NaInt<Int128>>("na_int128");
        AssertNotRead<NaInt<UInt128>>("na_uint128");

        static void AssertNotRead<T>(string tag)
            where T : IEquatable<T>
        {
            var json = "{\"vec\":{\"d\":\"" + tag + "\",\"v\":[1]}}";

            foreach (var options in new[] { NumericsJsonSharedOptions.SourceGenerated, NumericsJsonSharedOptions.Reflected })
            {
                _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Series<T>>(json, options));
                _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReadOnlySeries<T>>(json, options));
                _ = Assert.Throws<NotSupportedException>(
                    () => JsonSerializer.Serialize(new Series<T>(1), options));
                _ = Assert.Throws<NotSupportedException>(
                    () => JsonSerializer.Serialize(new Series<T>(1).AsReadOnly(), options));
            }
        }
    }

    [Fact]
    public void Resampler_AcceptsWideIntegers()
    {
        var frame = Resampler.Resample<Int128>(
            [DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddHours(1)],
            [Int128.MaxValue - 1, Int128.One],
            ResamplingFrequency.Daily,
            ResamplingMethod.Sum);

        var values = Assert.IsType<ReadOnlySeries<Int128>>(frame[Resampler.ValueSeriesName]);
        Assert.Equal([Int128.MaxValue], values.AsReadOnlySpan().ToArray());
    }

    // -------- Comparing an NA scalar with null --------

    [Fact]
    public void NaScalars_CompareToNull_SortAfterIt()
    {
        Assert.Equal(1, ((IComparable)new NaInt<int>(1)).CompareTo(null));
        Assert.Equal(1, ((IComparable)NaInt<int>.Na).CompareTo(null));
        Assert.Equal(1, ((IComparable)new NaFloat<double>(1.5)).CompareTo(null));
        Assert.Equal(1, ((IComparable)NaFloat<double>.Na).CompareTo(null));
        Assert.Equal(1, ((IComparable)(NaValue<int>)1).CompareTo(null));
        Assert.Equal(1, ((IComparable)NaValue<int>.Na).CompareTo(null));
    }

    [Fact]
    public void NaScalars_CompareToAnotherType_StillThrows()
    {
        _ = Assert.Throws<ArgumentException>(() => ((IComparable)new NaInt<int>(1)).CompareTo("1"));
        _ = Assert.Throws<ArgumentException>(() => ((IComparable)new NaFloat<double>(1.5)).CompareTo("1"));
        _ = Assert.Throws<ArgumentException>(() => ((IComparable)(NaValue<int>)1).CompareTo("1"));
    }

    // -------- DateTime64.DateTime --------

    [Fact]
    public void DateTime64_DateTime_IsTheLocalTime()
    {
        var instant = new DateTimeOffset(2024, 2, 29, 13, 45, 30, TimeSpan.Zero);
        var value = new DateTime64(instant);

        Assert.Equal(DateTimeKind.Local, value.DateTime.Kind);
        Assert.Equal(instant.LocalDateTime, value.DateTime);
        Assert.Equal(instant.UtcDateTime, value.DateTime.ToUniversalTime());
        Assert.Equal(DateTimeKind.Utc, value.UtcDateTime.Kind);
        Assert.Equal(instant.UtcDateTime, value.UtcDateTime);
    }

    // -------- Data points that hold NaN or an infinity --------

    [Fact]
    public void DataPoint_NonFiniteCoordinate_IsWrittenAsANamedLiteralWhenTheOptionsAllow()
    {
        Assert.Equal("[\"NaN\",2]", JsonSerializer.Serialize(new DataPoint<double>(double.NaN, 2), s_options));
        Assert.Equal(
            "[\"Infinity\",\"-Infinity\"]",
            JsonSerializer.Serialize(new DataPoint<float>(float.PositiveInfinity, float.NegativeInfinity), s_options));
        Assert.Equal(
            "[1,\"NaN\",3]",
            JsonSerializer.Serialize(new DataPoint3D<double>(1, double.NaN, 3), s_options));
    }

    [Fact]
    public void DataPoint_NonFiniteCoordinate_RoundTripsWhenTheOptionsAllow()
    {
        var point = JsonSerializer.Deserialize<DataPoint<double>>("[\"NaN\",\"-Infinity\"]", s_options);
        var point3D = JsonSerializer.Deserialize<DataPoint3D<double>>("[\"Infinity\",2,\"NaN\"]", s_options);

        Assert.True(double.IsNaN(point.X));
        Assert.True(double.IsNegativeInfinity(point.Y));
        Assert.True(double.IsPositiveInfinity(point3D.X));
        Assert.Equal(2, point3D.Y);
        Assert.True(double.IsNaN(point3D.Z));
    }

    [Fact]
    public void DataPoint_NonFiniteCoordinate_FailsWithJsonExceptionWhenTheOptionsAreStrict()
    {
        var strict = new JsonSerializerOptions(s_options) { NumberHandling = JsonNumberHandling.Strict };

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new DataPoint<double>(double.NaN, 2), strict));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Serialize(new DataPoint3D<double>(1, 2, double.PositiveInfinity), strict));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<double>>("[\"NaN\",2]", strict));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<DataPoint3D<double>>("[1,2,\"Infinity\"]", strict));
    }

    [Fact]
    public void DataPoint_FiniteCoordinates_AreUnaffectedByTheNumberHandling()
    {
        var strict = new JsonSerializerOptions(s_options) { NumberHandling = JsonNumberHandling.Strict };

        Assert.Equal("[1.5,-2]", JsonSerializer.Serialize(new DataPoint<double>(1.5, -2), strict));
        Assert.Equal("[1,2]", JsonSerializer.Serialize(new DataPoint<int>(1, 2), s_options));
        Assert.Equal(new DataPoint<int>(1, 2), JsonSerializer.Deserialize<DataPoint<int>>("[1,2]", strict));

        // A whole-number type has no named literals to read.
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<int>>("[\"NaN\",2]", s_options));
    }

    // A series also reads "NA" and ignores case. A data point reads what System.Text.Json reads for a number.
    [Theory]
    [InlineData("[\"NA\",2]")]
    [InlineData("[\"nan\",2]")]
    [InlineData("[1,\"INFINITY\"]")]
    [InlineData("[1,\"-infinity\"]")]
    [InlineData("[\"NULL\",2]")]
    [InlineData("[\"+Infinity\",2]")]
    public void DataPoint_TextThatIsNotANamedLiteral_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataPoint<double>>(json, s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<double[]>(json, s_options));
    }

    [Fact]
    public void DataPoint_NamedLiterals_AreReadForEveryFloatingPointType()
    {
        var single = JsonSerializer.Deserialize<DataPoint<float>>("[\"NaN\",\"Infinity\"]", s_options);
        var half = JsonSerializer.Deserialize<DataPoint<Half>>("[\"-Infinity\",\"NaN\"]", s_options);

        Assert.True(float.IsNaN(single.X));
        Assert.True(float.IsPositiveInfinity(single.Y));
        Assert.True(Half.IsNegativeInfinity(half.X));
        Assert.True(Half.IsNaN(half.Y));
    }

    // -------- Data points of an NA-aware type --------

    [Fact]
    public void DataPoint_OfAnNaAwareFloat_RoundTripsNamedLiterals()
    {
        var options = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
        options.Converters.AddDataPointArrayJsonConverter<NaFloat<double>>();
        options.Converters.AddDataPoint3DArrayJsonConverter<NaFloat<float>>();

        var point = new DataPoint<NaFloat<double>>(double.PositiveInfinity, 1.5);
        var point3D = new DataPoint3D<NaFloat<float>>(float.NegativeInfinity, NaFloat<float>.Na, -2f);

        var json = JsonSerializer.Serialize(point, options);
        var json3D = JsonSerializer.Serialize(point3D, options);

        Assert.Equal("[\"Infinity\",1.5]", json);
        Assert.Equal("[\"-Infinity\",\"NaN\",-2]", json3D);
        Assert.Equal(point, JsonSerializer.Deserialize<DataPoint<NaFloat<double>>>(json, options));

        var read3D = JsonSerializer.Deserialize<DataPoint3D<NaFloat<float>>>(json3D, options);

        Assert.Equal(point3D.X, read3D.X);
        Assert.True(read3D.Y.IsNa);
        Assert.Equal(point3D.Z, read3D.Z);
    }

    [Fact]
    public void DataPoint_OfAnNaAwareFloat_FailsWithJsonExceptionWhenTheOptionsAreStrict()
    {
        var options = new JsonSerializerOptions();
        options.Converters.AddDataPointArrayJsonConverter<NaFloat<double>>();

        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Serialize(new DataPoint<NaFloat<double>>(double.PositiveInfinity, 1), options));
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<DataPoint<NaFloat<double>>>("[\"Infinity\",0]", options));
        Assert.Equal(
            "[1.5,-2]",
            JsonSerializer.Serialize(new DataPoint<NaFloat<double>>(1.5, -2), options));
    }

    // -------- The shared empty series --------

    [Fact]
    public void ReadOnlySeries_Empty_IsOneInstanceForThreadsThatRaceToCreateIt()
    {
        const int Threads = 24;

        var results = new ReadOnlySeries<NaValue<DateTimeOffset>>[Threads];
        using var start = new Barrier(Threads);

        var threads = Enumerable.Range(0, Threads)
            .Select(i => new Thread(() =>
            {
                _ = start.SignalAndWait(TimeSpan.FromSeconds(30));
                results[i] = ReadOnlySeries<NaValue<DateTimeOffset>>.Empty;
            }))
            .ToArray();

        foreach (var thread in threads)
        {
            thread.Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }

        Assert.All(results, result => Assert.Same(results[0], result));
        Assert.Same(results[0], ReadOnlySeries<NaValue<DateTimeOffset>>.Empty);
    }

    // -------- Scratch buffers --------

    [Fact]
    public void Median_ReturnsItsScratchBufferWithoutTheCallersValues()
    {
        // BigInteger is a number type that holds a reference, which the pool would keep alive.
        var sample = Enumerable.Range(1, 16).Select(i => BigInteger.Pow(10, 40) + i).ToArray();

        Assert.Equal(BigInteger.Pow(10, 40) + 8, SpanPrimitives.Median<BigInteger>(sample, MedianMethod.SmallerOfMiddleTwo));

        // The pool hands the buffer it was just given back to the same thread.
        var rented = System.Buffers.ArrayPool<BigInteger>.Shared.Rent(sample.Length);

        try
        {
            Assert.All(rented, value => Assert.True(value.IsZero));
        }
        finally
        {
            System.Buffers.ArrayPool<BigInteger>.Shared.Return(rented, clearArray: true);
        }
    }

    [Fact]
    public void Quantiles_OfAnEmptySeries_FailsBeforeTheResultIsAllocated()
    {
        var empty = Series.Create<double>(0);

        // An array of this length cannot be allocated, so reaching the allocation would fail differently.
        _ = Assert.Throws<EmptySequenceException>(() => empty.Quantiles(int.MaxValue));
        _ = Assert.Throws<EmptySequenceException>(() => empty.Quantiles());
    }

    private static TResult Create<TResult, TSource>(TSource value)
        where TResult : INumberBase<TResult>
        where TSource : INumberBase<TSource>
    {
        return TResult.CreateChecked(value);
    }

    private static TResult CreateTruncating<TResult, TSource>(TSource value)
        where TResult : INumberBase<TResult>
        where TSource : INumberBase<TSource>
    {
        return TResult.CreateTruncating(value);
    }

    private static T TypedValue<TSelf, T>(TSelf value)
        where TSelf : struct, INaValue<TSelf, T>
        where T : IEquatable<T>
    {
        return value.Value;
    }
}
