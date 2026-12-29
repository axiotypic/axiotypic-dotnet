// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// Covers every <see cref="SeriesDataType"/> of <see cref="SeriesValue"/>: the typed factories, the generic
/// factory, the implicit conversions, the typed accessors and their failures, formatting and equality.
/// </summary>
public class CoverageDataSeriesValueTests
{
    private static readonly DateTime s_dateTime = new(2024, 2, 29, 13, 45, 30, DateTimeKind.Utc);
    private static readonly DateTimeOffset s_dateTimeOffset = new(2024, 2, 29, 13, 45, 30, TimeSpan.Zero);
    private static readonly DateTime64 s_dateTime64 = new(1_709_214_330_000L);

    private static readonly Dictionary<SeriesDataType, Sample> s_samples = new()
    {
        [SeriesDataType.Int8] = Create<sbyte>(
            -12, 12, SeriesValue.FromInt8, static v => v.ToInt8(), static v => v, "-12"),
        [SeriesDataType.Int16] = Create<short>(
            -1234, 1234, SeriesValue.FromInt16, static v => v.ToInt16(), static v => v, "-1234"),
        [SeriesDataType.Int32] = Create(
            -123456, 123456, SeriesValue.FromInt32, static v => v.ToInt32(), static v => v, "-123456"),
        [SeriesDataType.Int64] = Create(
            long.MinValue, long.MaxValue,
            SeriesValue.FromInt64, static v => v.ToInt64(), static v => v, "-9223372036854775808"),
        [SeriesDataType.UInt8] = Create<byte>(
            255, 0, SeriesValue.FromUInt8, static v => v.ToUInt8(), static v => v, "255"),
        [SeriesDataType.UInt16] = Create<ushort>(
            65535, 1, SeriesValue.FromUInt16, static v => v.ToUInt16(), static v => v, "65535"),
        [SeriesDataType.UInt32] = Create(
            uint.MaxValue, 1u, SeriesValue.FromUInt32, static v => v.ToUInt32(), static v => v, "4294967295"),
        [SeriesDataType.UInt64] = Create(
            ulong.MaxValue, 1ul,
            SeriesValue.FromUInt64, static v => v.ToUInt64(), static v => v, "18446744073709551615"),
        [SeriesDataType.Decimal] = Create(
            -1.0000000000000001m, 1m,
            SeriesValue.FromDecimal, static v => v.ToDecimal(), static v => v, "-1.0000000000000001"),
        [SeriesDataType.NaDecimal] = Create<NaValue<decimal>>(
            -12.50m, 0m, SeriesValue.FromNaDecimal, static v => v.ToNaDecimal(), static v => v, "-12.50"),
        [SeriesDataType.Int128] = Create(
            Int128.MinValue, Int128.MaxValue,
            SeriesValue.FromInt128, static v => v.ToInt128(), static v => v,
            "-170141183460469231731687303715884105728"),
        [SeriesDataType.UInt128] = Create(
            UInt128.MaxValue, UInt128.One,
            SeriesValue.FromUInt128, static v => v.ToUInt128(), static v => v,
            "340282366920938463463374607431768211455"),
        [SeriesDataType.Float16] = Create(
            (Half)(-1.5), (Half)2.25, SeriesValue.FromFloat16, static v => v.ToFloat16(), static v => v, "-1.5"),
        [SeriesDataType.Float32] = Create(
            -1234.5f, 0.25f, SeriesValue.FromFloat32, static v => v.ToFloat32(), static v => v, "-1234.5"),
        [SeriesDataType.Float64] = Create(
            1234.5678, -0.5, SeriesValue.FromFloat64, static v => v.ToFloat64(), static v => v, "1234.5678"),
        [SeriesDataType.Char] = Create('x', 'y', SeriesValue.FromChar, static v => v.ToChar(), static v => v, "x"),
        [SeriesDataType.Bool] = Create(
            true, false, SeriesValue.FromBoolean, static v => v.ToBoolean(), static v => v, "True"),
        [SeriesDataType.String] = Create(
            "hello", "world", SeriesValue.FromString, static v => v.ToString(), static v => v, "hello"),
        [SeriesDataType.DateTime64] = Create(
            s_dateTime64, new DateTime64(-1000),
            SeriesValue.FromDateTime64, static v => v.ToDateTime64(), static v => v, null),
        [SeriesDataType.DateTime] = Create(
            s_dateTime, DateTime.MaxValue,
            SeriesValue.FromDateTime, static v => v.ToDateTime(), static v => v, "02/29/2024 13:45:30"),
        [SeriesDataType.DateOnly] = Create(
            new DateOnly(2024, 2, 29), DateOnly.MinValue,
            SeriesValue.FromDateOnly, static v => v.ToDateOnly(), static v => v, "2024-02-29"),
        [SeriesDataType.DateTimeOffset] = Create(
            s_dateTimeOffset, DateTimeOffset.MinValue,
            SeriesValue.FromDateTimeOffset, static v => v.ToDateTimeOffset(), static v => v, "02/29/2024 13:45:30 +00:00"),
        [SeriesDataType.NaInt8] = Create<NaInt<sbyte>>(
            -12, 0, SeriesValue.FromNaInt8, static v => v.ToNaInt8(), static v => v, "-12"),
        [SeriesDataType.NaInt16] = Create<NaInt<short>>(
            -1234, 0, SeriesValue.FromNaInt16, static v => v.ToNaInt16(), static v => v, "-1234"),
        [SeriesDataType.NaInt32] = Create<NaInt<int>>(
            -123456, 0, SeriesValue.FromNaInt32, static v => v.ToNaInt32(), static v => v, "-123456"),
        [SeriesDataType.NaInt64] = Create<NaInt<long>>(
            long.MinValue, 0,
            SeriesValue.FromNaInt64, static v => v.ToNaInt64(), static v => v, "-9223372036854775808"),
        [SeriesDataType.NaUInt8] = Create<NaInt<byte>>(
            254, 0, SeriesValue.FromNaUInt8, static v => v.ToNaUInt8(), static v => v, "254"),
        [SeriesDataType.NaUInt16] = Create<NaInt<ushort>>(
            65534, 0, SeriesValue.FromNaUInt16, static v => v.ToNaUInt16(), static v => v, "65534"),
        [SeriesDataType.NaUInt32] = Create<NaInt<uint>>(
            uint.MaxValue - 1, 0, SeriesValue.FromNaUInt32, static v => v.ToNaUInt32(), static v => v, "4294967294"),
        [SeriesDataType.NaUInt64] = Create<NaInt<ulong>>(
            ulong.MaxValue - 1, 0,
            SeriesValue.FromNaUInt64, static v => v.ToNaUInt64(), static v => v, "18446744073709551614"),
        [SeriesDataType.NaInt128] = Create<NaInt<Int128>>(
            Int128.MinValue, Int128.Zero,
            SeriesValue.FromNaInt128, static v => v.ToNaInt128(), static v => v,
            "-170141183460469231731687303715884105728"),
        [SeriesDataType.NaUInt128] = Create<NaInt<UInt128>>(
            UInt128.MaxValue - UInt128.One, UInt128.Zero,
            SeriesValue.FromNaUInt128, static v => v.ToNaUInt128(), static v => v,
            "340282366920938463463374607431768211454"),
        [SeriesDataType.NaFloat16] = Create<NaFloat<Half>>(
            (Half)(-1.5), Half.Zero, SeriesValue.FromNaFloat16, static v => v.ToNaFloat16(), static v => v, "-1.5"),
        [SeriesDataType.NaFloat32] = Create<NaFloat<float>>(
            -1234.5f, 0f, SeriesValue.FromNaFloat32, static v => v.ToNaFloat32(), static v => v, "-1234.5"),
        [SeriesDataType.NaFloat64] = Create<NaFloat<double>>(
            1234.5678, 0d, SeriesValue.FromNaFloat64, static v => v.ToNaFloat64(), static v => v, "1234.5678"),
        [SeriesDataType.NaChar] = Create<NaValue<char>>(
            'x', '\0', SeriesValue.FromNaChar, static v => v.ToNaChar(), static v => v, "x"),
        [SeriesDataType.NaBool] = Create<NaValue<bool>>(
            true, false, SeriesValue.FromNaBoolean, static v => v.ToNaBoolean(), static v => v, "True"),
        [SeriesDataType.NaString] = Create<NaValue<string>>(
            "hello", string.Empty, SeriesValue.FromNaString, static v => v.ToNaString(), static v => v, "hello"),
        [SeriesDataType.NaDateTime64] = Create<NaInt<DateTime64>>(
            s_dateTime64, new DateTime64(0),
            SeriesValue.FromNaDateTime64, static v => v.ToNaDateTime64(), static v => v, null),
        [SeriesDataType.NaDateTime] = Create<NaValue<DateTime>>(
            s_dateTime, new DateTime(0, DateTimeKind.Utc),
            SeriesValue.FromNaDateTime, static v => v.ToNaDateTime(), static v => v, "02/29/2024 13:45:30"),
        [SeriesDataType.NaDateOnly] = Create<NaValue<DateOnly>>(
            new DateOnly(2024, 2, 29), DateOnly.MinValue,
            SeriesValue.FromNaDateOnly, static v => v.ToNaDateOnly(), static v => v, "2024-02-29"),
        [SeriesDataType.NaDateTimeOffset] = Create<NaValue<DateTimeOffset>>(
            s_dateTimeOffset, new DateTimeOffset(0, TimeSpan.Zero),
            SeriesValue.FromNaDateTimeOffset, static v => v.ToNaDateTimeOffset(), static v => v, "02/29/2024 13:45:30 +00:00"),
    };

    // For each NA-aware type: the NA value, built by each of the three routes, and a way to ask the typed
    // accessor whether it reads the value back as NA.
    private static readonly Dictionary<SeriesDataType, NaSample> s_naSamples = new()
    {
        [SeriesDataType.NaInt8] = CreateNa(
            NaInt<sbyte>.Na, SeriesValue.FromNaInt8, static v => v, static v => v.ToNaInt8().IsNa),
        [SeriesDataType.NaInt16] = CreateNa(
            NaInt<short>.Na, SeriesValue.FromNaInt16, static v => v, static v => v.ToNaInt16().IsNa),
        [SeriesDataType.NaInt32] = CreateNa(
            NaInt<int>.Na, SeriesValue.FromNaInt32, static v => v, static v => v.ToNaInt32().IsNa),
        [SeriesDataType.NaInt64] = CreateNa(
            NaInt<long>.Na, SeriesValue.FromNaInt64, static v => v, static v => v.ToNaInt64().IsNa),
        [SeriesDataType.NaUInt8] = CreateNa(
            NaInt<byte>.Na, SeriesValue.FromNaUInt8, static v => v, static v => v.ToNaUInt8().IsNa),
        [SeriesDataType.NaUInt16] = CreateNa(
            NaInt<ushort>.Na, SeriesValue.FromNaUInt16, static v => v, static v => v.ToNaUInt16().IsNa),
        [SeriesDataType.NaUInt32] = CreateNa(
            NaInt<uint>.Na, SeriesValue.FromNaUInt32, static v => v, static v => v.ToNaUInt32().IsNa),
        [SeriesDataType.NaUInt64] = CreateNa(
            NaInt<ulong>.Na, SeriesValue.FromNaUInt64, static v => v, static v => v.ToNaUInt64().IsNa),
        [SeriesDataType.NaInt128] = CreateNa(
            NaInt<Int128>.Na, SeriesValue.FromNaInt128, static v => v, static v => v.ToNaInt128().IsNa),
        [SeriesDataType.NaUInt128] = CreateNa(
            NaInt<UInt128>.Na, SeriesValue.FromNaUInt128, static v => v, static v => v.ToNaUInt128().IsNa),
        [SeriesDataType.NaFloat16] = CreateNa(
            NaFloat<Half>.Na, SeriesValue.FromNaFloat16, static v => v, static v => v.ToNaFloat16().IsNa),
        [SeriesDataType.NaFloat32] = CreateNa(
            NaFloat<float>.Na, SeriesValue.FromNaFloat32, static v => v, static v => v.ToNaFloat32().IsNa),
        [SeriesDataType.NaFloat64] = CreateNa(
            NaFloat<double>.Na, SeriesValue.FromNaFloat64, static v => v, static v => v.ToNaFloat64().IsNa),
        [SeriesDataType.NaDecimal] = CreateNa(
            NaValue<decimal>.Na, SeriesValue.FromNaDecimal, static v => v, static v => v.ToNaDecimal().IsNa),
        [SeriesDataType.NaChar] = CreateNa(
            NaValue<char>.Na, SeriesValue.FromNaChar, static v => v, static v => v.ToNaChar().IsNa),
        [SeriesDataType.NaBool] = CreateNa(
            NaValue<bool>.Na, SeriesValue.FromNaBoolean, static v => v, static v => v.ToNaBoolean().IsNa),
        [SeriesDataType.NaString] = CreateNa(
            NaValue<string>.Na, SeriesValue.FromNaString, static v => v, static v => v.ToNaString().IsNa),
        [SeriesDataType.NaDateTime64] = CreateNa(
            NaInt<DateTime64>.Na, SeriesValue.FromNaDateTime64, static v => v, static v => v.ToNaDateTime64().IsNa),
        [SeriesDataType.NaDateTime] = CreateNa(
            NaValue<DateTime>.Na, SeriesValue.FromNaDateTime, static v => v, static v => v.ToNaDateTime().IsNa),
        [SeriesDataType.NaDateOnly] = CreateNa(
            NaValue<DateOnly>.Na, SeriesValue.FromNaDateOnly, static v => v, static v => v.ToNaDateOnly().IsNa),
        [SeriesDataType.NaDateTimeOffset] = CreateNa(
            NaValue<DateTimeOffset>.Na,
            SeriesValue.FromNaDateTimeOffset, static v => v, static v => v.ToNaDateTimeOffset().IsNa),
    };

    public static TheoryData<SeriesDataType> AllTypes => new(Enum.GetValues<SeriesDataType>());

    public static TheoryData<SeriesDataType> NaTypes => new(s_naSamples.Keys);

    public static TheoryData<SeriesDataType> TypesWithInvariantText =>
        new(s_samples.Where(static s => s.Value.Text is not null).Select(static s => s.Key));

    [Fact]
    public void Samples_CoverEveryDataType()
    {
        Assert.Equal(Enum.GetValues<SeriesDataType>().Order(), s_samples.Keys.Order());
        Assert.Equal(
            Enum.GetValues<SeriesDataType>().Where(Series.IsNullableType).Order(),
            s_naSamples.Keys.Order());
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void TypedFactory_TagsTheValue_AndTheTypedAccessorReturnsIt(SeriesDataType type)
    {
        var sample = s_samples[type];

        Assert.Equal(type, sample.Value.DataType);
        Assert.Equal(sample.Expected, sample.To(sample.Value));
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void FromValue_DispatchesToTheTypedFactory(SeriesDataType type)
    {
        var sample = s_samples[type];

        Assert.Equal(type, sample.ViaFromValue.DataType);
        Assert.Equal(sample.Expected, sample.To(sample.ViaFromValue));
        Assert.Equal(sample.Value, sample.ViaFromValue);
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void ImplicitConversion_MatchesTheTypedFactory(SeriesDataType type)
    {
        var sample = s_samples[type];

        Assert.Equal(type, sample.ViaImplicit.DataType);
        Assert.Equal(sample.Expected, sample.To(sample.ViaImplicit));
        Assert.True(sample.Value == sample.ViaImplicit);
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void TypedAccessor_OfEveryOtherType_ThrowsInvalidOperationException(SeriesDataType type)
    {
        var value = s_samples[type].Value;

        foreach (var (otherType, other) in s_samples)
        {
            // ToString is the accessor for String, and it formats any value.
            if (otherType == type || otherType == SeriesDataType.String)
            {
                continue;
            }

            var ex = Assert.Throws<InvalidOperationException>(() => other.To(value));
            Assert.StartsWith("Cannot convert to ", ex.Message, StringComparison.Ordinal);
            Assert.EndsWith($" from {type}.", ex.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(TypesWithInvariantText))]
    public void ToString_FormatsWithTheInvariantCulture(SeriesDataType type)
    {
        var sample = s_samples[type];
        var culture = CultureInfo.CurrentCulture;

        try
        {
            // German uses a decimal comma and day-first dates, so a culture-sensitive format would differ.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal(sample.Text, sample.Value.ToString());
            Assert.Equal(sample.Text, (string)sample.Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void ExplicitStringConversion_MatchesToString(SeriesDataType type)
    {
        var value = s_samples[type].Value;

        Assert.NotEmpty(value.ToString());
        Assert.Equal(value.ToString(), (string)value);
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void Equality_ComparesTypeAndValue(SeriesDataType type)
    {
        var sample = s_samples[type];

        Assert.True(sample.Value.Equals(sample.ViaFromValue));
        Assert.True(sample.Value.Equals((object)sample.ViaFromValue));
        Assert.True(sample.Value == sample.ViaFromValue);
        Assert.False(sample.Value != sample.ViaFromValue);
        Assert.Equal(sample.Value.GetHashCode(), sample.ViaFromValue.GetHashCode());

        Assert.False(sample.Value.Equals(sample.Different));
        Assert.False(sample.Value.Equals((object)sample.Different));
        Assert.False(sample.Value == sample.Different);
        Assert.True(sample.Value != sample.Different);

        Assert.False(sample.Value.Equals((object?)null));
        Assert.False(sample.Value.Equals(new object()));

        foreach (var (otherType, other) in s_samples)
        {
            if (otherType != type)
            {
                Assert.NotEqual(sample.Value, other.Value);
            }
        }
    }

    [Theory]
    [MemberData(nameof(NaTypes))]
    public void Na_RoundTripsThroughEveryRoute(SeriesDataType type)
    {
        var sample = s_naSamples[type];

        Assert.Equal(type, sample.Value.DataType);
        Assert.Equal(type, sample.ViaFromValue.DataType);
        Assert.Equal(type, sample.ViaImplicit.DataType);

        Assert.True(sample.IsNa(sample.Value));
        Assert.True(sample.IsNa(sample.ViaFromValue));
        Assert.True(sample.IsNa(sample.ViaImplicit));

        Assert.False(sample.IsNa(s_samples[type].Value));
        Assert.False(sample.IsNa(s_samples[type].Different));
    }

    [Theory]
    [MemberData(nameof(NaTypes))]
    public void Na_FormatsAsTheNaLabel(SeriesDataType type)
    {
        var value = s_naSamples[type].Value;

        Assert.Equal(NaValue.NaValueLabel, value.ToString());
        Assert.Equal("NA", (string)value);
    }

    [Theory]
    [MemberData(nameof(NaTypes))]
    public void Na_EqualsOnlyNaOfTheSameType(SeriesDataType type)
    {
        var sample = s_naSamples[type];

        Assert.True(sample.Value.Equals(sample.ViaFromValue));
        Assert.True(sample.Value == sample.ViaImplicit);
        Assert.Equal(sample.Value.GetHashCode(), sample.ViaFromValue.GetHashCode());

        // 'Different' is the zero value of each NA-aware type, which shares NA's all-zero bit pattern.
        Assert.False(sample.Value.Equals(s_samples[type].Different));
        Assert.False(sample.Value.Equals(s_samples[type].Value));

        foreach (var (otherType, other) in s_naSamples)
        {
            if (otherType != type)
            {
                Assert.False(sample.Value.Equals(other.Value));
            }
        }
    }

    [Theory]
    [MemberData(nameof(NaTypes))]
    public void Na_TypedAccessorOfEveryOtherType_ThrowsInvalidOperationException(SeriesDataType type)
    {
        var value = s_naSamples[type].Value;

        foreach (var (otherType, other) in s_samples)
        {
            if (otherType == type || otherType == SeriesDataType.String)
            {
                continue;
            }

            var ex = Assert.Throws<InvalidOperationException>(() => other.To(value));
            Assert.EndsWith($" from {type}.", ex.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(sbyte.MinValue)]
    [InlineData((sbyte)-1)]
    [InlineData((sbyte)0)]
    [InlineData(sbyte.MaxValue)]
    public void Int8_RoundTripsTheWholeRange(sbyte value)
    {
        Assert.Equal(value, SeriesValue.FromInt8(value).ToInt8());
        Assert.Equal(value, (sbyte)SeriesValue.FromInt8(value));
    }

    [Theory]
    [InlineData(short.MinValue)]
    [InlineData((short)-1)]
    [InlineData(short.MaxValue)]
    public void Int16_RoundTripsTheWholeRange(short value)
    {
        Assert.Equal(value, SeriesValue.FromInt16(value).ToInt16());
        Assert.Equal(value, (short)SeriesValue.FromInt16(value));
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void Int32_RoundTripsTheWholeRange(int value)
    {
        Assert.Equal(value, SeriesValue.FromInt32(value).ToInt32());
        Assert.Equal(value, (int)SeriesValue.FromInt32(value));
    }

    [Theory]
    [InlineData(long.MinValue)]
    [InlineData(-1L)]
    [InlineData(long.MaxValue)]
    public void Int64_RoundTripsTheWholeRange(long value)
    {
        Assert.Equal(value, SeriesValue.FromInt64(value).ToInt64());
        Assert.Equal(value, (long)SeriesValue.FromInt64(value));
    }

    [Fact]
    public void UnsignedIntegers_RoundTripTheirExtremes()
    {
        Assert.Equal(byte.MaxValue, (byte)SeriesValue.FromUInt8(byte.MaxValue));
        Assert.Equal(byte.MinValue, (byte)SeriesValue.FromUInt8(byte.MinValue));
        Assert.Equal(ushort.MaxValue, (ushort)SeriesValue.FromUInt16(ushort.MaxValue));
        Assert.Equal(uint.MaxValue, (uint)SeriesValue.FromUInt32(uint.MaxValue));
        Assert.Equal(ulong.MaxValue, (ulong)SeriesValue.FromUInt64(ulong.MaxValue));
    }

    [Fact]
    public void ExplicitConversions_ExtractTheTypedValue()
    {
        Assert.Equal((Half)2.5, (Half)SeriesValue.FromFloat16((Half)2.5));
        Assert.Equal(2.5f, (float)SeriesValue.FromFloat32(2.5f));
        Assert.Equal(2.5, (double)SeriesValue.FromFloat64(2.5));
        Assert.Equal('q', (char)SeriesValue.FromChar('q'));
        Assert.True((bool)SeriesValue.FromBoolean(true));
        Assert.False((bool)SeriesValue.FromBoolean(false));
        Assert.Equal("text", (string)SeriesValue.FromString("text"));
    }

    [Fact]
    public void ExplicitConversions_FromAnotherType_ThrowInvalidOperationException()
    {
        SeriesValue text = "text";

        _ = Assert.Throws<InvalidOperationException>(() => (sbyte)text);
        _ = Assert.Throws<InvalidOperationException>(() => (short)text);
        _ = Assert.Throws<InvalidOperationException>(() => (int)text);
        _ = Assert.Throws<InvalidOperationException>(() => (long)text);
        _ = Assert.Throws<InvalidOperationException>(() => (byte)text);
        _ = Assert.Throws<InvalidOperationException>(() => (ushort)text);
        _ = Assert.Throws<InvalidOperationException>(() => (uint)text);
        _ = Assert.Throws<InvalidOperationException>(() => (ulong)text);
        _ = Assert.Throws<InvalidOperationException>(() => (Half)text);
        _ = Assert.Throws<InvalidOperationException>(() => (float)text);
        _ = Assert.Throws<InvalidOperationException>(() => (double)text);
        _ = Assert.Throws<InvalidOperationException>(() => (char)text);
        _ = Assert.Throws<InvalidOperationException>(() => (bool)text);
    }

    [Theory]
    [InlineData(double.NaN, "NaN")]
    [InlineData(double.PositiveInfinity, "Infinity")]
    [InlineData(double.NegativeInfinity, "-Infinity")]
    [InlineData(double.Epsilon, "5E-324")]
    [InlineData(double.MaxValue, "1.7976931348623157E+308")]
    public void Float64_KeepsSpecialValues(double value, string text)
    {
        var seriesValue = SeriesValue.FromFloat64(value);

        Assert.Equal(value, seriesValue.ToFloat64());
        Assert.Equal(text, seriesValue.ToString());
    }

    [Fact]
    public void FloatingPoint_KeepsTheSignOfZeroAndNaN()
    {
        Assert.True(double.IsNegative(SeriesValue.FromFloat64(-0.0).ToFloat64()));
        Assert.True(float.IsNegative(SeriesValue.FromFloat32(-0.0f).ToFloat32()));
        Assert.True(Half.IsNegative(SeriesValue.FromFloat16(Half.NegativeZero).ToFloat16()));

        Assert.True(float.IsNaN(SeriesValue.FromFloat32(float.NaN).ToFloat32()));
        Assert.True(Half.IsNaN(SeriesValue.FromFloat16(Half.NaN).ToFloat16()));
        Assert.True(float.IsPositiveInfinity(SeriesValue.FromFloat32(float.PositiveInfinity).ToFloat32()));
        Assert.True(Half.IsNegativeInfinity(SeriesValue.FromFloat16(Half.NegativeInfinity).ToFloat16()));
    }

    [Fact]
    public void NaFloat_TreatsNaNAsNa_ButKeepsInfinity()
    {
        Assert.True(SeriesValue.FromNaFloat64(double.NaN).ToNaFloat64().IsNa);
        Assert.True(SeriesValue.FromNaFloat32(float.NaN).ToNaFloat32().IsNa);
        Assert.True(SeriesValue.FromNaFloat16(Half.NaN).ToNaFloat16().IsNa);
        Assert.Equal(SeriesValue.FromNaFloat64(NaFloat<double>.Na), SeriesValue.FromNaFloat64(double.NaN));

        var infinity = SeriesValue.FromNaFloat64(double.PositiveInfinity);
        Assert.False(infinity.ToNaFloat64().IsNa);
        Assert.Equal(double.PositiveInfinity, (double)infinity.ToNaFloat64());
        Assert.Equal("Infinity", infinity.ToString());

        Assert.Equal(float.NegativeInfinity, (float)SeriesValue.FromNaFloat32(float.NegativeInfinity).ToNaFloat32());
        Assert.Equal(Half.MaxValue, (Half)SeriesValue.FromNaFloat16(Half.MaxValue).ToNaFloat16());
    }

    [Fact]
    public void NaInt_RoundTripsNegativeValuesAndTheValueBelowTheSentinel()
    {
        Assert.Equal(sbyte.MinValue, (sbyte)SeriesValue.FromNaInt8(sbyte.MinValue).ToNaInt8());
        Assert.Equal((sbyte)126, (sbyte)SeriesValue.FromNaInt8(126).ToNaInt8());
        Assert.Equal(short.MinValue, (short)SeriesValue.FromNaInt16(short.MinValue).ToNaInt16());
        Assert.Equal(int.MinValue, (int)SeriesValue.FromNaInt32(int.MinValue).ToNaInt32());
        Assert.Equal(-1, (int)SeriesValue.FromNaInt32(-1).ToNaInt32());
        Assert.Equal(long.MaxValue - 1, (long)SeriesValue.FromNaInt64(long.MaxValue - 1).ToNaInt64());
        Assert.Equal((byte)0, (byte)SeriesValue.FromNaUInt8(0).ToNaUInt8());
        Assert.Equal((ushort)0, (ushort)SeriesValue.FromNaUInt16(0).ToNaUInt16());
        Assert.Equal(0u, (uint)SeriesValue.FromNaUInt32(0).ToNaUInt32());
        Assert.Equal(0ul, (ulong)SeriesValue.FromNaUInt64(0).ToNaUInt64());
    }

    [Fact]
    public void NaValueTypes_RoundTripFalseAndTheNullCharacter()
    {
        var falseValue = SeriesValue.FromNaBoolean(false);
        Assert.False(falseValue.ToNaBoolean().IsNa);
        Assert.False(falseValue.ToNaBoolean().Value);
        Assert.Equal("False", falseValue.ToString());

        var nullCharacter = SeriesValue.FromNaChar('\0');
        Assert.False(nullCharacter.ToNaChar().IsNa);
        Assert.Equal('\0', nullCharacter.ToNaChar().Value);

        var emptyString = SeriesValue.FromNaString(string.Empty);
        Assert.False(emptyString.ToNaString().IsNa);
        Assert.Equal(string.Empty, emptyString.ToNaString().Value);
        Assert.Equal(string.Empty, emptyString.ToString());
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Utc)]
    public void DateTime_KeepsTheTicksAndReturnsUtcKind(DateTimeKind kind)
    {
        var value = new DateTime(2024, 2, 29, 13, 45, 30, 123, kind);

        var plain = SeriesValue.FromDateTime(value).ToDateTime();
        var na = SeriesValue.FromNaDateTime(value).ToNaDateTime();

        Assert.Equal(value.Ticks, plain.Ticks);
        Assert.Equal(DateTimeKind.Utc, plain.Kind);
        Assert.Equal(value.Ticks, na.Value.Ticks);
        Assert.Equal(DateTimeKind.Utc, na.Value.Kind);
    }

    [Fact]
    public void DateTime_RoundTripsTheExtremes()
    {
        Assert.Equal(DateTime.MinValue, SeriesValue.FromDateTime(DateTime.MinValue).ToDateTime());
        Assert.Equal(DateTime.MaxValue, SeriesValue.FromDateTime(DateTime.MaxValue).ToDateTime());
        Assert.Equal(DateTimeOffset.MinValue, SeriesValue.FromDateTimeOffset(DateTimeOffset.MinValue).ToDateTimeOffset());
        Assert.Equal(DateTimeOffset.MaxValue, SeriesValue.FromDateTimeOffset(DateTimeOffset.MaxValue).ToDateTimeOffset());
        Assert.Equal(DateTime64.MinValue, SeriesValue.FromDateTime64(DateTime64.MinValue).ToDateTime64());
        Assert.Equal(DateTime64.MaxValue, SeriesValue.FromDateTime64(DateTime64.MaxValue).ToDateTime64());
        Assert.Equal(new DateTime64(-1), SeriesValue.FromDateTime64(new DateTime64(-1)).ToDateTime64());
        Assert.Equal(DateTime64.MinValue, (DateTime64)SeriesValue.FromNaDateTime64(DateTime64.MinValue).ToNaDateTime64());
    }

    [Fact]
    public void DateTimeOffset_KeepsTheInstantAndReturnsZeroOffset()
    {
        var value = new DateTimeOffset(2024, 2, 29, 13, 45, 30, TimeSpan.FromHours(2));

        var plain = SeriesValue.FromDateTimeOffset(value);
        var na = SeriesValue.FromNaDateTimeOffset(value);

        Assert.Equal(value.UtcTicks, plain.ToDateTimeOffset().UtcTicks);
        Assert.Equal(TimeSpan.Zero, plain.ToDateTimeOffset().Offset);
        Assert.Equal("02/29/2024 11:45:30 +00:00", plain.ToString());

        Assert.Equal(value.UtcTicks, na.ToNaDateTimeOffset().Value.UtcTicks);
        Assert.Equal(TimeSpan.Zero, na.ToNaDateTimeOffset().Value.Offset);
        Assert.Equal("02/29/2024 11:45:30 +00:00", na.ToString());

        // The same instant at another offset is the same value.
        Assert.Equal(plain, SeriesValue.FromDateTimeOffset(value.ToUniversalTime()));
    }

    [Fact]
    public void String_ComparesByValue_AndANullStringFormatsAsNull()
    {
        var literal = SeriesValue.FromString("aaa");
        var built = SeriesValue.FromString(new string('a', 3));

        Assert.Equal(literal, built);
        Assert.Equal(literal.GetHashCode(), built.GetHashCode());
        Assert.NotEqual(literal, SeriesValue.FromString("AAA"));

        var nullString = SeriesValue.FromString(null!);
        Assert.Equal(SeriesDataType.String, nullString.DataType);
        Assert.Equal("NULL", nullString.ToString());
        Assert.NotEqual(nullString, SeriesValue.FromString(string.Empty));
    }

    [Fact]
    public void String_AndNaString_AreDifferentTypes()
    {
        var text = SeriesValue.FromString("a");
        var naText = SeriesValue.FromNaString("a");

        Assert.NotEqual(text, naText);
        Assert.Equal(SeriesDataType.NaString, naText.DataType);
        Assert.Equal("a", naText.ToNaString().Value);
        _ = Assert.Throws<InvalidOperationException>(() => text.ToNaString());
    }

    [Fact]
    public void ValuesWithTheSameBitsAndDifferentTypes_AreNotEqual()
    {
        Assert.NotEqual(SeriesValue.FromInt32(1), SeriesValue.FromInt64(1));
        Assert.NotEqual(SeriesValue.FromUInt8(1), SeriesValue.FromBoolean(true));
        Assert.NotEqual(SeriesValue.FromChar('A'), SeriesValue.FromUInt16(65));
        Assert.NotEqual(SeriesValue.FromInt32(7), SeriesValue.FromNaInt32(7));
        Assert.NotEqual(SeriesValue.FromDateTime(new DateTime(42, DateTimeKind.Utc)), SeriesValue.FromInt64(42));
        Assert.NotEqual(SeriesValue.FromFloat64(0), SeriesValue.FromInt64(0));
    }

    [Fact]
    public void EqualsDouble_ComparesFloat64Bitwise()
    {
        Assert.True(EqualsDouble(SeriesValue.FromFloat64(double.NaN), double.NaN));
        Assert.True(EqualsDouble(SeriesValue.FromFloat64(0.0), 0.0));
        Assert.False(EqualsDouble(SeriesValue.FromFloat64(0.0), -0.0));
        Assert.False(EqualsDouble(SeriesValue.FromFloat64(1.5), 2.5));

        // Only Float64 values compare equal to a double.
        Assert.False(EqualsDouble(SeriesValue.FromFloat32(1.5f), 1.5));
        Assert.False(EqualsDouble(SeriesValue.FromNaFloat64(1.5), 1.5));
        Assert.False(EqualsDouble(SeriesValue.FromInt64(0), 0.0));

        // A direct call converts the number to a SeriesValue instead, so call the interface.
        static bool EqualsDouble<T>(T value, double number)
            where T : IEquatable<double>
        {
            var result = value.Equals(number);
            Assert.Equal(result, ((SeriesValue)(object)value!).Equals(number));
            return result;
        }
    }

    [Fact]
    public void Equals_WithANumber_AgreesWithTheEqualityOperator()
    {
        Assert.True(((SeriesValue)1).Equals(1));
        Assert.True(((SeriesValue)1L).Equals(1L));
        Assert.True(((SeriesValue)1UL).Equals(1UL));
        Assert.True(((SeriesValue)(byte)1).Equals((byte)1));
        Assert.True(((SeriesValue)1.5f).Equals(1.5f));
        Assert.True(((SeriesValue)'a').Equals('a'));
        Assert.True(((SeriesValue)new NaFloat<double>(1.5)).Equals(new NaFloat<double>(1.5)));

        // The kinds differ, although each number converts to an equal double.
        Assert.False(((SeriesValue)5.0).Equals(5));
        Assert.False(SeriesValue.FromFloat64(9007199254740992.0).Equals(9007199254740993L));
        Assert.False(((SeriesValue)5.0) == 5);
    }

    [Fact]
    public void EqualsObject_IsSymmetricForBoxedDoubles()
    {
        SeriesValue value = 42.5;

        object number = 42.5;
        Assert.True(value.Equals(42.5));
        Assert.False(value.Equals(number));
        Assert.False(number.Equals(value));
        Assert.False(value.Equals((object)42.0));
        Assert.False(value.Equals((object)42.5f));
        Assert.False(value.Equals((object)"42.5"));
        Assert.False(SeriesValue.FromInt32(42).Equals((object)42.0));
    }

    [Fact]
    public void Default_IsFloat64Zero()
    {
        SeriesValue value = default;

        Assert.Equal(SeriesDataType.Float64, value.DataType);
        Assert.Equal(0.0, value.ToFloat64());
        Assert.Equal("0", value.ToString());
        Assert.Equal(SeriesValue.FromFloat64(0.0), value);
        Assert.True(value.Equals(0.0));
    }

    [Fact]
    public void FromValue_WithAnUnsupportedReferenceType_ThrowsNotSupportedExceptionNamingTheType()
    {
        var ex = Assert.Throws<NotSupportedException>(() => SeriesValue.FromValue(new Unsupported()));

        Assert.Contains(typeof(Unsupported).ToString(), ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FromValue_WithASeriesValueOfEachType_ReturnsItUnchanged()
    {
        foreach (var sample in s_samples.Values)
        {
            Assert.Equal(sample.Value, SeriesValue.FromValue(sample.Value));
        }

        foreach (var sample in s_naSamples.Values)
        {
            Assert.Equal(sample.Value, SeriesValue.FromValue(sample.Value));
        }
    }

    [Fact]
    public void SeriesGetValue_ReturnsACellOfTheSeriesElementType()
    {
        Assert.Equal(SeriesValue.FromString("b"), Series.Create(["a", "b"]).GetValue(1));
        Assert.Equal(SeriesValue.FromChar('b'), Series.Create(['a', 'b']).GetValue(1));
        Assert.Equal(SeriesValue.FromNaInt32(NaInt<int>.Na), Series.Create<NaInt<int>>([1, NaInt<int>.Na]).GetValue(1));
        Assert.Equal(SeriesValue.FromNaString(NaValue<string>.Na), Series.Create<NaValue<string>>(["a", NaValue<string>.Na]).GetValue(1));
        Assert.Equal(SeriesValue.FromDateTime64(s_dateTime64), ReadOnlySeries.Create([s_dateTime64]).GetValue(0));
    }

    private static Sample Create<T>(
        T value,
        T different,
        Func<T, SeriesValue> from,
        Func<SeriesValue, T> to,
        Func<T, SeriesValue> convert,
        string? text)
        where T : IEquatable<T>
    {
        return new(from(value), from(different), SeriesValue.FromValue(value), convert(value), v => to(v)!, value!, text);
    }

    private static NaSample CreateNa<T>(
        T na,
        Func<T, SeriesValue> from,
        Func<T, SeriesValue> convert,
        Func<SeriesValue, bool> isNa)
        where T : IEquatable<T>
    {
        return new(from(na), SeriesValue.FromValue(na), convert(na), isNa);
    }

    // Text is null where the type has no invariant text to assert.
    private sealed record Sample(
        SeriesValue Value,
        SeriesValue Different,
        SeriesValue ViaFromValue,
        SeriesValue ViaImplicit,
        Func<SeriesValue, object> To,
        object Expected,
        string? Text);

    private sealed record NaSample(
        SeriesValue Value,
        SeriesValue ViaFromValue,
        SeriesValue ViaImplicit,
        Func<SeriesValue, bool> IsNa);

    private sealed class Unsupported : IEquatable<Unsupported>
    {
        public bool Equals(Unsupported? other)
        {
            return ReferenceEquals(this, other);
        }

        public override bool Equals(object? obj)
        {
            return Equals(obj as Unsupported);
        }

        public override int GetHashCode()
        {
            return 0;
        }
    }
}
