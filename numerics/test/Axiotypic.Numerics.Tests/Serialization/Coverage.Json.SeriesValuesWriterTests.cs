// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// Direct writes through <see cref="SeriesValuesJsonWriter"/>: the exact text of the values object
/// and of each scalar, and what it refuses to write.
/// </summary>
public class CoverageJsonSeriesValuesWriterTests
{
    private static readonly JsonSerializerOptions s_options = NumericsJsonSharedOptions.Reflected;

    public static TheoryData<string> Tags => CoverageJson.Tags;

    private static string WriteValue<T>(T value)
        where T : IEquatable<T>
    {
        return CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValue(writer, value, s_options));
    }

    private static string WriteValues<T>(IReadOnlySeries<T> series)
        where T : IEquatable<T>
    {
        return CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, series, s_options));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void WriteValues_TypeErasedSeriesOfEveryElementType_WritesExactJson(string tag)
    {
        var typeCase = CoverageJson.Case(tag);
        IReadOnlySeries series = typeCase.CreateSeries();
        IReadOnlySeries readOnly = typeCase.CreateSeries().AsReadOnly();
        IReadOnlySeries empty = typeCase.CreateEmptySeries();
        IReadOnlySeries emptyReadOnly = typeCase.CreateEmptySeries().AsReadOnly();

        Assert.Equal(
            typeCase.ValuesJson,
            CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, series, s_options)));
        Assert.Equal(
            typeCase.ValuesJson,
            CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, readOnly, s_options)));
        Assert.Equal(
            typeCase.EmptyValuesJson,
            CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, empty, s_options)));
        Assert.Equal(
            typeCase.EmptyValuesJson,
            CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, emptyReadOnly, s_options)));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void WriteValues_TypedSeriesOfEveryElementType_WritesExactJson(string tag)
    {
        var typeCase = CoverageJson.Case(tag);

        Assert.Equal(typeCase.ValuesJson, typeCase.WriteValuesTyped(readOnly: false, s_options));
        Assert.Equal(typeCase.ValuesJson, typeCase.WriteValuesTyped(readOnly: true, s_options));
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void WriteValue_EveryElementType_WritesTheScalarJson(string tag)
    {
        var typeCase = CoverageJson.Case(tag);

        Assert.Equal(typeCase.ElementJson, typeCase.WriteEachValue(s_options));
    }

    [Fact]
    public void WriteValues_ThenReadValues_ReturnsAnEqualSeries()
    {
        Assert.Equal(34, CoverageJson.Cases.Count);

        foreach (var typeCase in CoverageJson.Cases)
        {
            IReadOnlySeries series = typeCase.CreateSeries();
            var json = CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, series, s_options));

            var read = CoverageJson.Read(
                json,
                (ref reader) => SeriesValuesJsonReader.ReadValues(ref reader, SeriesJsonFormat.Default));

            typeCase.AssertSeries(read);
        }
    }

    [Fact]
    public void WriteValue_Decimal_WritesNumbers()
    {
        Assert.Equal("1.50", WriteValue(1.50m));
        Assert.Equal("-79228162514264337593543950335", WriteValue(decimal.MinValue));
    }

    [Fact]
    public void WriteValue_WideIntegers_ThrowsNotSupportedException()
    {
        // A series can hold 128-bit integers, but JSON does not carry them, whatever their size.
        _ = Assert.Throws<NotSupportedException>(() => WriteValue((Int128)(-5)));
        _ = Assert.Throws<NotSupportedException>(() => WriteValue((UInt128)5));
        _ = Assert.Throws<NotSupportedException>(() => WriteValue(new NaInt<Int128>(-5)));
        _ = Assert.Throws<NotSupportedException>(() => WriteValue(NaInt<Int128>.Na));
        _ = Assert.Throws<NotSupportedException>(() => WriteValue(new NaInt<UInt128>(5)));
        _ = Assert.Throws<NotSupportedException>(() => WriteValue(NaInt<UInt128>.Na));
    }

    [Fact]
    public void WriteValue_NamedFloatingPointValues_WritesStrings()
    {
        Assert.Equal("\"NaN\"", WriteValue(double.NaN));
        Assert.Equal("\"Infinity\"", WriteValue(float.PositiveInfinity));
        Assert.Equal("\"-Infinity\"", WriteValue(Half.NegativeInfinity));
        Assert.Equal("\"Infinity\"", WriteValue(new NaFloat<double>(double.PositiveInfinity)));
        Assert.Equal("\"-Infinity\"", WriteValue(new NaFloat<float>(float.NegativeInfinity)));
        Assert.Equal("\"Infinity\"", WriteValue(new NaFloat<Half>(Half.PositiveInfinity)));
        Assert.Equal("null", WriteValue(new NaFloat<double>(double.NaN)));
    }

    [Fact]
    public void WriteValue_ElementTypeWithoutAJsonForm_ThrowsJsonException()
    {
        var guid = Assert.Throws<JsonException>(() => WriteValue(Guid.Empty));
        Assert.Contains("Unsupported value type: System.Guid", guid.Message, StringComparison.Ordinal);

        _ = Assert.Throws<JsonException>(() => WriteValue(TimeSpan.Zero));
        _ = Assert.Throws<JsonException>(() => WriteValue((NaValue<Guid>)Guid.Empty));
        _ = Assert.Throws<JsonException>(() => WriteValue((NaValue<int>)5));
    }

    [Fact]
    public void WriteValue_NullWriterOrValue_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => SeriesValuesJsonWriter.WriteValue(null!, 1, s_options));
        _ = Assert.Throws<ArgumentNullException>(() => WriteValue<string>(null!));
    }

    [Fact]
    public void WriteValues_NullArguments_ThrowArgumentNullException()
    {
        IReadOnlySeries erased = Series.Create([1, 2]);
        IReadOnlySeries<int> typed = Series.Create([1, 2]);

        _ = Assert.Throws<ArgumentNullException>(() => SeriesValuesJsonWriter.WriteValues(null!, erased, s_options));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, (IReadOnlySeries)null!, s_options)));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, erased, null!)));
        _ = Assert.Throws<ArgumentNullException>(() => SeriesValuesJsonWriter.WriteValues(null!, typed, s_options));
        _ = Assert.Throws<ArgumentNullException>(
            () => CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, (IReadOnlySeries<int>)null!, s_options)));
    }

    [Fact]
    public void WriteValues_SeriesLongerThanTheSerialisationLimit_ThrowsJsonException()
    {
        var atLimit = Series.Create(new byte[CoverageJson.MaximumSerializedLength]);
        var overLimit = Series.Create(new byte[CoverageJson.MaximumSerializedLength + 1]);
        var overLimitNa = Series.Create(new NaInt<byte>[CoverageJson.MaximumSerializedLength + 1]);

        Assert.StartsWith("{\"d\":\"uint8\",\"l\":1048576,\"v\":[0,0,", WriteValues(atLimit), StringComparison.Ordinal);

        var exception = Assert.Throws<JsonException>(() => WriteValues(overLimit));
        Assert.Contains("exceeds maximum serialization limit of 1048576", exception.Message, StringComparison.Ordinal);
        _ = Assert.Throws<JsonException>(() => WriteValues(overLimitNa));
        _ = Assert.Throws<JsonException>(() => WriteValues(overLimit.AsReadOnly()));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(overLimit, s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(overLimit.AsReadOnly(), s_options));
    }

    [Theory]
    [InlineData(SeriesDataType.String)]
    [InlineData(SeriesDataType.Int32)]
    [InlineData(SeriesDataType.NaString)]
    [InlineData(SeriesDataType.NaInt32)]
    public void WriteValues_TypeErasedSeriesThatIsNotASeriesOfT_ThrowsJsonException(SeriesDataType dataType)
    {
        IReadOnlySeries series = new CoverageJsonOpaqueSeries(dataType);
        IReadOnlySeries readOnly = new CoverageJsonOpaqueReadOnlySeries(dataType);

        var exception = Assert.Throws<JsonException>(
            () => CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, series, s_options)));
        Assert.Contains("Unsupported series type", exception.Message, StringComparison.Ordinal);

        _ = Assert.Throws<JsonException>(
            () => CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, readOnly, s_options)));
    }

    [Fact]
    public void WriteValues_CustomSeriesOfAnElementTypeWithoutATypeTag_ThrowsJsonException()
    {
        var plain = new CoverageJsonCustomSeries<Guid>(SeriesDataType.String, isNumeric: false, isNullable: false, Guid.Empty);
        var numeric = new CoverageJsonCustomSeries<Guid>(SeriesDataType.Int32, isNumeric: true, isNullable: false, Guid.Empty);
        var nullable = new CoverageJsonCustomSeries<Guid>(SeriesDataType.NaString, isNumeric: false, isNullable: true, Guid.Empty);
        var nullableNumeric = new CoverageJsonCustomSeries<Guid>(SeriesDataType.NaInt32, isNumeric: true, isNullable: true, Guid.Empty);

        var plainException = Assert.Throws<JsonException>(() => WriteValues(plain));
        Assert.Contains("Unsupported series type: System.Guid", plainException.Message, StringComparison.Ordinal);

        var numericException = Assert.Throws<JsonException>(() => WriteValues(numeric));
        Assert.Contains("Unsupported numeric series type: System.Guid", numericException.Message, StringComparison.Ordinal);

        var nullableException = Assert.Throws<JsonException>(() => WriteValues(nullable));
        Assert.Contains("Unsupported series type: System.Guid", nullableException.Message, StringComparison.Ordinal);

        var nullableNumericException = Assert.Throws<JsonException>(() => WriteValues(nullableNumeric));
        Assert.Contains("Unsupported numeric series type: System.Guid", nullableNumericException.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteValues_EmptyCustomSeries_WritesAnEmptyArrayWhateverTheElementType()
    {
        var plain = new CoverageJsonCustomSeries<Guid>(SeriesDataType.String, isNumeric: false, isNullable: false);
        var nullable = new CoverageJsonCustomSeries<Guid>(SeriesDataType.NaString, isNumeric: false, isNullable: true);

        Assert.Equal("{\"d\":\"string\",\"l\":0,\"v\":[]}", WriteValues(plain));
        Assert.Equal("{\"d\":\"na_string\",\"l\":0,\"v\":[]}", WriteValues(nullable));
    }

    // Series<T> cannot hold decimal, Int128 or UInt128, because those have no type tag. A caller's own
    // IReadOnlySeries<T> that reports itself as numeric still has its values written as numbers.
    [Fact]
    public void WriteValues_CustomNumericSeriesOfWideNumbers_WritesDecimalsAndRejectsWideIntegers()
    {
        var decimals = new CoverageJsonCustomSeries<decimal>(SeriesDataType.Float64, isNumeric: true, isNullable: false, 1.50m, -2m);
        var int128 = new CoverageJsonCustomSeries<Int128>(SeriesDataType.Int64, isNumeric: true, isNullable: false, -5, long.MaxValue);
        var uint128 = new CoverageJsonCustomSeries<UInt128>(SeriesDataType.UInt64, isNumeric: true, isNullable: false, 5, 6);
        var naInt128 = new CoverageJsonCustomSeries<NaInt<Int128>>(
            SeriesDataType.NaInt64,
            isNumeric: true,
            isNullable: true,
            new NaInt<Int128>(-5),
            NaInt<Int128>.Na);
        var naUInt128 = new CoverageJsonCustomSeries<NaInt<UInt128>>(
            SeriesDataType.NaUInt64,
            isNumeric: true,
            isNullable: true,
            NaInt<UInt128>.Na,
            new NaInt<UInt128>(5));

        Assert.Equal("{\"d\":\"float64\",\"l\":2,\"v\":[1.50,-2]}", WriteValues(decimals));

        // These stand-ins report a 64-bit tag, so the tag check passes and the element type decides.
        _ = Assert.Throws<NotSupportedException>(() => WriteValues(int128));
        _ = Assert.Throws<NotSupportedException>(() => WriteValues(uint128));
        _ = Assert.Throws<NotSupportedException>(() => WriteValues(naInt128));
        _ = Assert.Throws<NotSupportedException>(() => WriteValues(naUInt128));
    }
}
