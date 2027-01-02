// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Collections;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>Reads a value from a <see cref="Utf8JsonReader"/> positioned on the first token of that value.</summary>
internal delegate TResult CoverageJsonReadFunc<out TResult>(ref Utf8JsonReader reader);

/// <summary>
/// Helpers shared by the <c>Coverage.Json.*</c> tests: the two shared option sets, direct reader and
/// writer access, and one sample per element type the series type tag supports.
/// </summary>
internal static class CoverageJson
{
    public const string Reflected = "reflected";
    public const string SourceGenerated = "source-generated";

    /// <summary>The limit on the declared and actual length of a serialized series.</summary>
    public const int MaximumSerializedLength = 1024 * 1024;

    private static readonly Dictionary<string, CoverageJsonTypeCase> s_cases =
        CreateCases().ToDictionary(c => c.Tag, StringComparer.Ordinal);

    /// <summary>Gets the sample of each element type supported by JSON.</summary>
    public static IReadOnlyCollection<CoverageJsonTypeCase> Cases => s_cases.Values;

    /// <summary>Gets the type tags supported by JSON.</summary>
    public static TheoryData<string> Tags
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var tag in s_cases.Keys)
            {
                data.Add(tag);
            }

            return data;
        }
    }

    /// <summary>Gets each supported type tag with each of the two shared option sets.</summary>
    public static TheoryData<string, string> TagsWithOptions
    {
        get
        {
            var data = new TheoryData<string, string>();

            foreach (var tag in s_cases.Keys)
            {
                data.Add(tag, Reflected);
                data.Add(tag, SourceGenerated);
            }

            return data;
        }
    }

    public static CoverageJsonTypeCase Case(string tag)
    {
        return s_cases[tag];
    }

    public static JsonSerializerOptions Options(string name)
    {
        return name switch
        {
            Reflected => DataFrameJsonSharedOptions.Reflected,
            SourceGenerated => DataFrameJsonSharedOptions.SourceGenerated,
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown option set."),
        };
    }

    /// <summary>Returns the JSON text that <paramref name="write"/> writes, with the encoder the shared options use.</summary>
    public static string Write(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(
            buffer,
            new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Positions a reader on the first token of <paramref name="json"/> and calls <paramref name="read"/>.
    /// </summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="read">The read to perform.</param>
    /// <param name="allowComments">Whether the reader hands comments to <paramref name="read"/> as tokens.</param>
    /// <param name="isFinalBlock">
    /// When <see langword="false"/>, the reader reports the end of truncated text by returning
    /// <see langword="false"/> from <see cref="Utf8JsonReader.Read"/> instead of throwing.
    /// </param>
    public static TResult Read<TResult>(
        string json,
        CoverageJsonReadFunc<TResult> read,
        bool allowComments = false,
        bool isFinalBlock = true)
    {
        var options = new JsonReaderOptions
        {
            CommentHandling = allowComments ? JsonCommentHandling.Allow : JsonCommentHandling.Disallow,
        };
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), isFinalBlock, new JsonReaderState(options));

        Assert.True(reader.Read());

        return read(ref reader);
    }

    private static CoverageJsonTypeCase[] CreateCases()
    {
        var utc = new DateTime(2026, 11, 13, 1, 2, 3, DateTimeKind.Utc);
        var unspecified = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var zeroOffset = new DateTimeOffset(2026, 11, 13, 1, 2, 3, TimeSpan.Zero);
        var positiveOffset = new DateTimeOffset(2026, 11, 13, 1, 2, 3, 500, TimeSpan.FromMinutes(330));

        const string UtcJson = "\"2026-11-13T01:02:03Z\"";
        const string UnspecifiedJson = "\"2000-01-01T00:00:00\"";
        const string ZeroOffsetJson = "\"2026-11-13T01:02:03+00:00\"";
        const string PositiveOffsetJson = "\"2026-11-13T01:02:03.5+05:30\"";
        const string NanJson = "\"NaN\"";
        const string InfinityJson = "\"Infinity\"";
        const string NegativeInfinityJson = "\"-Infinity\"";

        return
        [
            new CoverageJsonTypeCase<decimal>(
                SeriesDataTypeLabel.Decimal,
                (0m, "0"),
                (1m, "1"),
                (1.0000000000000001m, "1.0000000000000001"),
                (decimal.MinValue, "-79228162514264337593543950335"),
                (decimal.MaxValue, "79228162514264337593543950335")),
            new CoverageJsonTypeCase<double>(
                SeriesDataTypeLabel.Float64,
                (0d, "0"),
                (1.5, "1.5"),
                (-2.25, "-2.25"),
                (double.MaxValue, "1.7976931348623157E+308"),
                (double.NaN, NanJson),
                (double.PositiveInfinity, InfinityJson),
                (double.NegativeInfinity, NegativeInfinityJson)),
            new CoverageJsonTypeCase<float>(
                SeriesDataTypeLabel.Float32,
                (0f, "0"),
                (1.5f, "1.5"),
                (-2.25f, "-2.25"),
                (float.MaxValue, "3.4028235E+38"),
                (float.NaN, NanJson),
                (float.PositiveInfinity, InfinityJson),
                (float.NegativeInfinity, NegativeInfinityJson)),
            new CoverageJsonTypeCase<Half>(
                SeriesDataTypeLabel.Float16,
                ((Half)0f, "0"),
                ((Half)1.5f, "1.5"),
                ((Half)(-2.25f), "-2.25"),
                (Half.MaxValue, "65504"),
                (Half.NaN, NanJson),
                (Half.PositiveInfinity, InfinityJson),
                (Half.NegativeInfinity, NegativeInfinityJson)),
            new CoverageJsonTypeCase<long>(
                SeriesDataTypeLabel.Int64,
                (0L, "0"),
                (-1L, "-1"),
                (long.MaxValue, "9223372036854775807"),
                (long.MinValue, "-9223372036854775808")),
            new CoverageJsonTypeCase<ulong>(
                SeriesDataTypeLabel.UInt64,
                (0UL, "0"),
                (1UL, "1"),
                (ulong.MaxValue, "18446744073709551615")),
            new CoverageJsonTypeCase<int>(
                SeriesDataTypeLabel.Int32,
                (0, "0"),
                (-2, "-2"),
                (int.MaxValue, "2147483647"),
                (int.MinValue, "-2147483648")),
            new CoverageJsonTypeCase<uint>(
                SeriesDataTypeLabel.UInt32,
                (0U, "0"),
                (1U, "1"),
                (uint.MaxValue, "4294967295")),
            new CoverageJsonTypeCase<short>(
                SeriesDataTypeLabel.Int16,
                ((short)0, "0"),
                ((short)-2, "-2"),
                (short.MaxValue, "32767"),
                (short.MinValue, "-32768")),
            new CoverageJsonTypeCase<ushort>(
                SeriesDataTypeLabel.UInt16,
                ((ushort)0, "0"),
                ((ushort)1, "1"),
                (ushort.MaxValue, "65535")),
            new CoverageJsonTypeCase<sbyte>(
                SeriesDataTypeLabel.Int8,
                ((sbyte)0, "0"),
                ((sbyte)-2, "-2"),
                (sbyte.MaxValue, "127"),
                (sbyte.MinValue, "-128")),
            new CoverageJsonTypeCase<byte>(
                SeriesDataTypeLabel.UInt8,
                ((byte)0, "0"),
                ((byte)1, "1"),
                (byte.MaxValue, "255")),
            new CoverageJsonTypeCase<DateTime64>(
                SeriesDataTypeLabel.DateTime64,
                (new DateTime64(0), "0"),
                (new DateTime64(1763000000000), "1763000000000"),
                (new DateTime64(-1), "-1"),
                (DateTime64.MinValue, "-62135596800000"),
                (DateTime64.MaxValue, "253402300799999")),
            new CoverageJsonTypeCase<DateOnly>(
                SeriesDataTypeLabel.DateOnly,
                (DateOnly.MinValue, "\"0001-01-01\""),
                (new DateOnly(2024, 2, 29), "\"2024-02-29\""),
                (DateOnly.MaxValue, "\"9999-12-31\"")),
            new CoverageJsonTypeCase<DateTime>(
                SeriesDataTypeLabel.DateTime,
                (utc, UtcJson),
                (unspecified, UnspecifiedJson),
                (DateTime.MaxValue, "\"9999-12-31T23:59:59.9999999\"")),
            new CoverageJsonTypeCase<DateTimeOffset>(
                SeriesDataTypeLabel.DateTimeOffset,
                (zeroOffset, ZeroOffsetJson),
                (positiveOffset, PositiveOffsetJson),
                (DateTimeOffset.MinValue, "\"0001-01-01T00:00:00+00:00\"")),
            new CoverageJsonTypeCase<bool>(
                SeriesDataTypeLabel.Bool,
                (true, "true"),
                (false, "false")),
            new CoverageJsonTypeCase<char>(
                SeriesDataTypeLabel.Char,
                ('a', "\"a\""),
                ('"', "\"\\\"\""),
                ('\\', "\"\\\\\""),
                ('\n', "\"\\n\""),
                ('\u00e9', "\"\u00e9\""),
                (' ', "\" \"")),
            new CoverageJsonTypeCase<string>(
                SeriesDataTypeLabel.String,
                (string.Empty, "\"\""),
                ("plain", "\"plain\""),
                ("quote\"back\\slash", "\"quote\\\"back\\\\slash\""),
                ("line\nbreak\ttab", "\"line\\nbreak\\ttab\""),
                ("\u00e9<>&'+", "\"\u00e9<>&'+\""),
                ("\uD83D\uDE00", "\"\\uD83D\\uDE00\"")),
            new CoverageJsonTypeCase<NaValue<decimal>>(
                SeriesDataTypeLabel.NaDecimal,
                (0m, "0"),
                (NaValue<decimal>.Na, "null"),
                (12.50m, "12.50"),
                (1.0000000000000001m, "1.0000000000000001"),
                (decimal.MinValue, "-79228162514264337593543950335"),
                (decimal.MaxValue, "79228162514264337593543950335")),
            new CoverageJsonTypeCase<NaFloat<double>>(
                SeriesDataTypeLabel.NaFloat64,
                (1.5, "1.5"),
                (NaFloat<double>.Na, "null"),
                (double.PositiveInfinity, InfinityJson),
                (double.NegativeInfinity, NegativeInfinityJson)),
            new CoverageJsonTypeCase<NaFloat<float>>(
                SeriesDataTypeLabel.NaFloat32,
                (1.5f, "1.5"),
                (NaFloat<float>.Na, "null"),
                (float.PositiveInfinity, InfinityJson),
                (float.NegativeInfinity, NegativeInfinityJson)),
            new CoverageJsonTypeCase<NaFloat<Half>>(
                SeriesDataTypeLabel.NaFloat16,
                ((Half)1.5f, "1.5"),
                (NaFloat<Half>.Na, "null"),
                (Half.PositiveInfinity, InfinityJson),
                (Half.NegativeInfinity, NegativeInfinityJson)),
            new CoverageJsonTypeCase<NaInt<long>>(
                SeriesDataTypeLabel.NaInt64,
                (0L, "0"),
                (NaInt<long>.Na, "null"),
                (long.MaxValue - 1, "9223372036854775806"),
                (long.MinValue, "-9223372036854775808")),
            new CoverageJsonTypeCase<NaInt<ulong>>(
                SeriesDataTypeLabel.NaUInt64,
                (0UL, "0"),
                (NaInt<ulong>.Na, "null"),
                (ulong.MaxValue - 1, "18446744073709551614")),
            new CoverageJsonTypeCase<NaInt<int>>(
                SeriesDataTypeLabel.NaInt32,
                (-2, "-2"),
                (NaInt<int>.Na, "null"),
                (int.MaxValue - 1, "2147483646"),
                (int.MinValue, "-2147483648")),
            new CoverageJsonTypeCase<NaInt<uint>>(
                SeriesDataTypeLabel.NaUInt32,
                (0U, "0"),
                (NaInt<uint>.Na, "null"),
                (uint.MaxValue - 1, "4294967294")),
            new CoverageJsonTypeCase<NaInt<short>>(
                SeriesDataTypeLabel.NaInt16,
                ((short)-2, "-2"),
                (NaInt<short>.Na, "null"),
                ((short)(short.MaxValue - 1), "32766"),
                (short.MinValue, "-32768")),
            new CoverageJsonTypeCase<NaInt<ushort>>(
                SeriesDataTypeLabel.NaUInt16,
                ((ushort)0, "0"),
                (NaInt<ushort>.Na, "null"),
                ((ushort)(ushort.MaxValue - 1), "65534")),
            new CoverageJsonTypeCase<NaInt<sbyte>>(
                SeriesDataTypeLabel.NaInt8,
                (sbyte.MinValue, "-128"),
                (NaInt<sbyte>.Na, "null"),
                ((sbyte)(sbyte.MaxValue - 1), "126")),
            new CoverageJsonTypeCase<NaInt<byte>>(
                SeriesDataTypeLabel.NaUInt8,
                ((byte)0, "0"),
                (NaInt<byte>.Na, "null"),
                ((byte)(byte.MaxValue - 1), "254")),
            new CoverageJsonTypeCase<NaInt<DateTime64>>(
                SeriesDataTypeLabel.NaDateTime64,
                (new DateTime64(5), "5"),
                (NaInt<DateTime64>.Na, "null"),
                (new DateTime64(-1), "-1"),
                (new DateTime64(253402300799998), "253402300799998")),
            new CoverageJsonTypeCase<NaValue<DateOnly>>(
                SeriesDataTypeLabel.NaDateOnly,
                (DateOnly.MinValue, "\"0001-01-01\""),
                (NaValue<DateOnly>.Na, "null"),
                (new DateOnly(2024, 2, 29), "\"2024-02-29\""),
                (DateOnly.MaxValue, "\"9999-12-31\"")),
            new CoverageJsonTypeCase<NaValue<DateTime>>(
                SeriesDataTypeLabel.NaDateTime,
                (utc, UtcJson),
                (NaValue<DateTime>.Na, "null"),
                (unspecified, UnspecifiedJson)),
            new CoverageJsonTypeCase<NaValue<DateTimeOffset>>(
                SeriesDataTypeLabel.NaDateTimeOffset,
                (zeroOffset, ZeroOffsetJson),
                (NaValue<DateTimeOffset>.Na, "null"),
                (positiveOffset, PositiveOffsetJson)),
            new CoverageJsonTypeCase<NaValue<bool>>(
                SeriesDataTypeLabel.NaBool,
                (true, "true"),
                (NaValue<bool>.Na, "null"),
                (false, "false")),
            new CoverageJsonTypeCase<NaValue<char>>(
                SeriesDataTypeLabel.NaChar,
                ('a', "\"a\""),
                (NaValue<char>.Na, "null"),
                ('"', "\"\\\"\"")),
            new CoverageJsonTypeCase<NaValue<string>>(
                SeriesDataTypeLabel.NaString,
                ("a", "\"a\""),
                (NaValue<string>.Na, "null"),
                (string.Empty, "\"\""),
                ("quote\"back\\slash", "\"quote\\\"back\\\\slash\"")),
        ];
    }
}

/// <summary>
/// A sample of one element type: distinct values and the exact JSON text of each. The first and the
/// last value are not NA, so both can carry a value label.
/// </summary>
internal abstract class CoverageJsonTypeCase
{
    protected CoverageJsonTypeCase(string tag, string[] elementJson)
    {
        Tag = tag;
        ElementJson = elementJson;
    }

    /// <summary>Gets the type tag, such as <c>na_int32</c>.</summary>
    public string Tag { get; }

    /// <summary>Gets the JSON text of each sample value.</summary>
    public IReadOnlyList<string> ElementJson { get; }

    public int Count => ElementJson.Count;

    public abstract Type SeriesType { get; }

    public abstract Type ReadOnlySeriesType { get; }

    public abstract Type LabelsType { get; }

    public abstract Type ReadOnlyLabelsType { get; }

    /// <summary>
    /// Gets the values object, <c>{"d":...,"l":...,"v":[...]}</c>. A category set of the same values
    /// has the same text.
    /// </summary>
    public string ValuesJson => "{\"d\":\"" + Tag + "\",\"l\":" + Count + ",\"v\":" + ArrayJson + "}";

    /// <summary>Gets the array of the sample values, <c>[...]</c>.</summary>
    public string ArrayJson => "[" + string.Join(',', ElementJson) + "]";

    public string EmptyValuesJson => "{\"d\":\"" + Tag + "\",\"l\":0,\"v\":[]}";

    /// <summary>Gets the value labels object of <see cref="CreateLabels"/>.</summary>
    public string LabelsJson =>
        "{\"d\":\"" + Tag + "\",\"l\":2,\"v\":{\"first\":" + ElementJson[0] + ",\"last\":" + ElementJson[^1] + "}}";

    public string EmptySeriesJson => "{\"vec\":" + EmptyValuesJson + "}";

    /// <summary>Returns the JSON text of the series <see cref="CreateSeries"/> makes with the same arguments.</summary>
    public string SeriesJson(string? name = null, bool decorated = false)
    {
        var json = new StringBuilder("{");

        if (name is not null)
        {
            _ = json.Append("\"name\":\"").Append(name).Append("\",");
        }

        if (decorated)
        {
            _ = json.Append("\"cat\":").Append(ValuesJson).Append(",\"lbl\":").Append(LabelsJson).Append(',');
        }

        return json.Append("\"vec\":").Append(ValuesJson).Append('}').ToString();
    }

    /// <summary>
    /// Creates a series of the sample values. A decorated series also has every value as a category
    /// and labels for the first and the last value.
    /// </summary>
    public abstract Series CreateSeries(string? name = null, bool decorated = false);

    public abstract Series CreateEmptySeries();

    public abstract IReadOnlyCategorySet CreateCategorySet();

    public abstract IReadOnlyCategorySet CreateReadOnlyCategorySet();

    public abstract ValueLabelCollection CreateLabels();

    /// <summary>
    /// Asserts <paramref name="actual"/> is a <see cref="Series{T}"/> or <see cref="ReadOnlySeries{T}"/>
    /// of this element type that equals the series <see cref="CreateSeries"/> makes with the same arguments.
    /// </summary>
    public abstract void AssertSeries(object? actual, string? name = null, bool decorated = false);

    public abstract void AssertEmptySeries(object? actual);

    /// <summary>Asserts <paramref name="actual"/> is a <see cref="CategorySet{T}"/> of exactly the sample values.</summary>
    public abstract void AssertCategorySet(object? actual);

    /// <summary>Asserts <paramref name="actual"/> is a mutable or read-only label collection equal to <see cref="CreateLabels"/>.</summary>
    public abstract void AssertLabels(object? actual);

    /// <summary>Writes the sample series through the generic <c>WriteValues</c> overload.</summary>
    public abstract string WriteValuesTyped(bool readOnly, JsonSerializerOptions options);

    /// <summary>Writes each sample value through <c>WriteValue</c>.</summary>
    public abstract IReadOnlyList<string> WriteEachValue(JsonSerializerOptions options);

    /// <summary>Writes the sample category set through the generic <c>WriteCategorySet</c> overload.</summary>
    public abstract string WriteCategorySetTyped(JsonSerializerOptions options);

    /// <summary>Reads a category set through the generic <c>Read</c> overload for this element type.</summary>
    public abstract object? ReadCategorySetTyped(string json);

    public override string ToString()
    {
        return Tag;
    }
}

internal sealed class CoverageJsonTypeCase<T> : CoverageJsonTypeCase
    where T : IEquatable<T>
{
    private readonly T[] _values;

    public CoverageJsonTypeCase(string tag, params (T Value, string Json)[] elements)
        : base(tag, [.. elements.Select(e => e.Json)])
    {
        _values = [.. elements.Select(e => e.Value)];
    }

    public override Type SeriesType => typeof(Series<T>);

    public override Type ReadOnlySeriesType => typeof(ReadOnlySeries<T>);

    public override Type LabelsType => typeof(ValueLabelCollection<T>);

    public override Type ReadOnlyLabelsType => typeof(ReadOnlyValueLabelCollection<T>);

    private ValueLabel<T>[] ExpectedLabels => [new(_values[0], "first"), new(_values[^1], "last")];

    public override Series CreateSeries(string? name = null, bool decorated = false)
    {
        return CreateTypedSeries(name, decorated);
    }

    private Series<T> CreateTypedSeries(string? name = null, bool decorated = false)
    {
        var values = (T[])_values.Clone();

        return decorated
            ? new Series<T>(values, name, new CategorySet<T>(_values), new ValueLabelCollection<T>(ExpectedLabels))
            : new Series<T>(values, name);
    }

    public override Series CreateEmptySeries()
    {
        return new Series<T>(0);
    }

    public override IReadOnlyCategorySet CreateCategorySet()
    {
        return new CategorySet<T>(_values);
    }

    public override IReadOnlyCategorySet CreateReadOnlyCategorySet()
    {
        return new ReadOnlyCategorySet<T>(_values, ordered: false);
    }

    public override ValueLabelCollection CreateLabels()
    {
        return new ValueLabelCollection<T>(ExpectedLabels);
    }

    public override void AssertSeries(object? actual, string? name = null, bool decorated = false)
    {
        switch (actual)
        {
            case Series<T> series:
                Assert.Equal(name, series.Name);
                AssertElements(series.AsReadOnlySpan());
                Assert.Equal(decorated, series.IsCategorical);
                Assert.Equal(decorated, series.HasValueLabels);

                if (decorated)
                {
                    Assert.True(((ISet<T>)series.Categories).SetEquals(_values));
                    Assert.True(ExpectedLabels.SequenceEqual(series.ValueLabels));
                }

                break;
            case ReadOnlySeries<T> series:
                Assert.Equal(name, series.Name);
                AssertElements(series.AsReadOnlySpan());
                Assert.Equal(decorated, series.IsCategorical);
                Assert.Equal(decorated, series.HasValueLabels);

                if (decorated)
                {
                    Assert.True(((IReadOnlySet<T>)series.Categories).SetEquals(_values));
                    Assert.True(ExpectedLabels.SequenceEqual(series.ValueLabels));
                }

                break;
            default:
                Assert.Fail($"Expected a series of {typeof(T)} but found {actual?.GetType().ToString() ?? "null"}.");
                break;
        }
    }

    public override void AssertEmptySeries(object? actual)
    {
        switch (actual)
        {
            case Series<T> series:
                Assert.Equal(0, series.Length);
                Assert.Null(series.Name);
                Assert.False(series.IsCategorical);
                Assert.False(series.HasValueLabels);
                break;
            case ReadOnlySeries<T> series:
                Assert.Equal(0, series.Length);
                Assert.Null(series.Name);
                Assert.False(series.IsCategorical);
                Assert.False(series.HasValueLabels);
                break;
            default:
                Assert.Fail($"Expected a series of {typeof(T)} but found {actual?.GetType().ToString() ?? "null"}.");
                break;
        }
    }

    public override void AssertCategorySet(object? actual)
    {
        var set = Assert.IsType<CategorySet<T>>(actual);

        Assert.Equal(_values.Length, set.Count);
        Assert.True(((ISet<T>)set).SetEquals(_values));
    }

    public override void AssertLabels(object? actual)
    {
        switch (actual)
        {
            case ValueLabelCollection<T> labels:
                Assert.True(ExpectedLabels.SequenceEqual(labels));
                break;
            case ReadOnlyValueLabelCollection<T> labels:
                Assert.True(ExpectedLabels.SequenceEqual(labels));
                break;
            default:
                Assert.Fail($"Expected labels of {typeof(T)} but found {actual?.GetType().ToString() ?? "null"}.");
                break;
        }
    }

    public override string WriteValuesTyped(bool readOnly, JsonSerializerOptions options)
    {
        var series = CreateTypedSeries();
        IReadOnlySeries<T> written = readOnly ? series.AsReadOnly() : series;

        return CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValues(writer, written, options));
    }

    public override IReadOnlyList<string> WriteEachValue(JsonSerializerOptions options)
    {
        return [.. _values.Select(value => CoverageJson.Write(writer => SeriesValuesJsonWriter.WriteValue(writer, value, options)))];
    }

    public override string WriteCategorySetTyped(JsonSerializerOptions options)
    {
        var set = new CategorySet<T>(_values);

        return CoverageJson.Write(writer => CategorySetJsonWriter.WriteCategorySet<T>(writer, set, options));
    }

    public override object? ReadCategorySetTyped(string json)
    {
        return CoverageJson.Read(json, (ref reader) => CategorySetJsonReader.Read<T>(ref reader));
    }

    private void AssertElements(ReadOnlySpan<T> actual)
    {
        Assert.Equal(_values.Length, actual.Length);

        for (var i = 0; i < _values.Length; i++)
        {
            Assert.True(
                EqualityComparer<T>.Default.Equals(_values[i], actual[i]),
                $"Element {i}: expected {_values[i]} but found {actual[i]}.");
        }
    }
}

/// <summary>
/// A series that is not a <see cref="Series{T}"/>, which the type-erased writers cannot dispatch.
/// </summary>
internal sealed class CoverageJsonOpaqueSeries : Series
{
    public CoverageJsonOpaqueSeries(SeriesDataType dataType)
        : base(dataType, typeof(Guid), 0, null)
    {
    }

    public override bool HasValueLabels => false;

    public override SeriesValue GetValue(int index)
    {
        throw new ArgumentOutOfRangeException(nameof(index));
    }

    protected override ReadOnlySeries CreateReadOnly()
    {
        return new CoverageJsonOpaqueReadOnlySeries(DataType);
    }

    protected override IReadOnlyCategorySet GetReadOnlyCategorySet()
    {
        return new CategorySet<Guid>();
    }

    protected override IReadOnlyValueLabelCollection GetReadOnlyValueLabelCollection()
    {
        return new ValueLabelCollection<Guid>();
    }
}

/// <summary>
/// A read-only series that is not a <see cref="ReadOnlySeries{T}"/>, which the type-erased writers
/// cannot dispatch.
/// </summary>
internal sealed class CoverageJsonOpaqueReadOnlySeries : ReadOnlySeries
{
    public CoverageJsonOpaqueReadOnlySeries(SeriesDataType dataType)
        : base(dataType, typeof(Guid), 0)
    {
    }

    public override bool HasValueLabels => false;

    public override SeriesValue GetValue(int index)
    {
        throw new ArgumentOutOfRangeException(nameof(index));
    }

    protected override IReadOnlyCategorySet GetReadOnlyCategorySet()
    {
        return new ReadOnlyCategorySet<Guid>();
    }

    protected override IReadOnlyValueLabelCollection GetReadOnlyValueLabelCollection()
    {
        return new ValueLabelCollection<Guid>();
    }
}

/// <summary>
/// A caller's own <see cref="IReadOnlySeries{T}"/>. <see cref="Series{T}"/> accepts only the element
/// types that have a type tag, so this is the only way to hand the generic writer any other element
/// type. It reports the data type, and whether it is numeric or nullable, as the test tells it to.
/// </summary>
internal sealed class CoverageJsonCustomSeries<T> : IReadOnlySeries<T>
    where T : IEquatable<T>
{
    private readonly T[] _values;

    public CoverageJsonCustomSeries(SeriesDataType dataType, bool isNumeric, bool isNullable, params T[] values)
    {
        DataType = dataType;
        IsNumeric = isNumeric;
        IsNullable = isNullable;
        _values = values;
    }

    public T this[int index] => _values[index];

    public string? Name => null;

    public int Length => _values.Length;

    public int Count => _values.Length;

    public bool IsCategorical => false;

    public bool IsNumeric { get; }

    public SeriesDataType DataType { get; }

    public bool IsEmpty => _values.Length == 0;

    public bool IsNullable { get; }

    public Type ItemType => typeof(T);

    public IReadOnlyCategorySet Categories => new ReadOnlyCategorySet<T>();

    public IReadOnlyValueLabelCollection<T> ValueLabels => new ValueLabelCollection<T>();

    IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => ValueLabels;

    public bool HasValueLabels => false;

    public ReadOnlySpan<T> AsReadOnlySpan()
    {
        return _values;
    }

    public bool Equals(IReadOnlySeries<T>? other)
    {
        return other is not null && AsReadOnlySpan().SequenceEqual(other.AsReadOnlySpan());
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as IReadOnlySeries<T>);
    }

    public override int GetHashCode()
    {
        return _values.Length;
    }

    public IEnumerator<T> GetEnumerator()
    {
        return ((IEnumerable<T>)_values).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return _values.GetEnumerator();
    }

    public SeriesValue GetValue(int index)
    {
        throw new NotSupportedException();
    }

    public IReadOnlySeries<T> Slice(int start, int length)
    {
        return new CoverageJsonCustomSeries<T>(DataType, IsNumeric, IsNullable, _values.AsSpan(start, length).ToArray());
    }
}
