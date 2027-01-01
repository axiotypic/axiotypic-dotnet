// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Axiotypic.DataFrames.Serialization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>
/// A cell of any type supported by <see cref="Series{T}"/>.
/// </summary>
/// <remarks>
/// <see cref="IReadOnlySeries.GetValue(int)"/> and the indexers on <see cref="DataFrameRow"/> and
/// <see cref="ReadOnlyDataFrameRow"/> return a cell with a <see cref="SeriesDataType"/> tag.
/// The cell stores most values in 64 bits.
/// It keeps a reference for text, boxed decimals, boxed 128-bit integers and the NA marker.
/// <para>
/// Use the <see cref="FromValue{T}(T)"/> generic factory or one of the typed
/// <c>From*</c> factories to construct a value, and the corresponding <c>To*</c>
/// accessor (or one of the explicit conversion operators) to extract the typed value.
/// </para>
/// </remarks>
[JsonConverter(typeof(SeriesValueJsonConverter))]
public readonly struct SeriesValue
    : IEquatable<SeriesValue>,
      IEquatable<double>
{
    /// <summary>
    /// The reference that marks an NA value of any kind except <see cref="SeriesDataType.NaString"/>. The bits cannot
    /// mark it, because <see cref="NaValue{T}"/> reserves no value for NA.
    /// </summary>
    private static readonly object s_naSentinel = new();

    /// <summary>The label rendered for a null <see cref="string"/>, which is a value and not NA.</summary>
    internal const string NullLabel = "NULL";

    private readonly ulong _bits;
    private readonly object? _ref;
    private readonly SeriesDataType _kind;

    private SeriesValue(ulong bits, object? @ref, SeriesDataType kind)
    {
        _bits = bits;
        _ref = @ref;
        _kind = kind;
    }

    private bool IsNaSentinel => ReferenceEquals(_ref, s_naSentinel);

    private void ThrowIfNot(SeriesDataType expected)
    {
        if (_kind != expected)
        {
            ThrowWrongType(expected, _kind);
        }
    }

    // Kept apart so that the check stays small enough to inline.
    [DoesNotReturn]
    private static void ThrowWrongType(SeriesDataType expected, SeriesDataType actual)
    {
        // The accessor is ToBoolean, and the data type is Bool.
        var name = expected == SeriesDataType.Bool ? nameof(Boolean) : expected.ToString();
        throw new InvalidOperationException($"Cannot convert to {name} from {actual}.");
    }

    /// <summary>Gets the text of a <see cref="SeriesDataType.String"/>, which can be null.</summary>
    internal string? Text => (string?)_ref;

    /// <summary>
    /// Gets the <see cref="SeriesDataType"/> tag identifying the runtime element type.
    /// </summary>
    public SeriesDataType DataType => _kind;

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="sbyte"/>.</summary>
    public static SeriesValue FromInt8(sbyte value)
    {
        return new((ulong)value, null, SeriesDataType.Int8);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="short"/>.</summary>
    public static SeriesValue FromInt16(short value)
    {
        return new((ulong)value, null, SeriesDataType.Int16);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="int"/>.</summary>
    public static SeriesValue FromInt32(int value)
    {
        return new((ulong)value, null, SeriesDataType.Int32);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="long"/>.</summary>
    public static SeriesValue FromInt64(long value)
    {
        return new((ulong)value, null, SeriesDataType.Int64);
    }

    /// <summary>
    /// Creates a <see cref="SeriesValue"/> wrapping an <see cref="Int128"/>. The value is boxed, because
    /// it does not fit in the 64 bits that a <see cref="SeriesValue"/> holds inline.
    /// </summary>
    public static SeriesValue FromInt128(Int128 value)
    {
        return new(0, value, SeriesDataType.Int128);
    }

    /// <summary>
    /// Creates a <see cref="SeriesValue"/> wrapping a <see cref="decimal"/>. The value is boxed, because
    /// it does not fit in the 64 bits that a <see cref="SeriesValue"/> holds inline.
    /// </summary>
    public static SeriesValue FromDecimal(decimal value)
    {
        return new(0, value, SeriesDataType.Decimal);
    }

    /// <summary>Wraps a decimal or NA. Only a present decimal needs a box.</summary>
    public static SeriesValue FromNaDecimal(NaValue<decimal> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaDecimal)
            : new(0, value.Value, SeriesDataType.NaDecimal);
    }

    /// <summary>
    /// Creates a <see cref="SeriesValue"/> wrapping an <see cref="UInt128"/>. The value is boxed, because
    /// it does not fit in the 64 bits that a <see cref="SeriesValue"/> holds inline.
    /// </summary>
    public static SeriesValue FromUInt128(UInt128 value)
    {
        return new(0, value, SeriesDataType.UInt128);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="byte"/>.</summary>
    public static SeriesValue FromUInt8(byte value)
    {
        return new(value, null, SeriesDataType.UInt8);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="ushort"/>.</summary>
    public static SeriesValue FromUInt16(ushort value)
    {
        return new(value, null, SeriesDataType.UInt16);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="uint"/>.</summary>
    public static SeriesValue FromUInt32(uint value)
    {
        return new(value, null, SeriesDataType.UInt32);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="ulong"/>.</summary>
    public static SeriesValue FromUInt64(ulong value)
    {
        return new(value, null, SeriesDataType.UInt64);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="Half"/>.</summary>
    public static SeriesValue FromFloat16(Half value)
    {
        return new(BitConverter.HalfToUInt16Bits(value), null, SeriesDataType.Float16);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="float"/>.</summary>
    public static SeriesValue FromFloat32(float value)
    {
        return new(BitConverter.SingleToUInt32Bits(value), null, SeriesDataType.Float32);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="double"/>.</summary>
    public static SeriesValue FromFloat64(double value)
    {
        return new(BitConverter.DoubleToUInt64Bits(value), null, SeriesDataType.Float64);
    }

    /// <summary>
    /// Creates a <see cref="SeriesValue"/> wrapping a <see cref="string"/>. A null string is kept, and
    /// <see cref="ToString"/> then gives <c>NULL</c>.
    /// </summary>
    public static SeriesValue FromString(string value)
    {
        return new(0, value, SeriesDataType.String);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="char"/>.</summary>
    public static SeriesValue FromChar(char value)
    {
        return new(value, null, SeriesDataType.Char);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="bool"/>.</summary>
    public static SeriesValue FromBoolean(bool value)
    {
        return new(value ? (ulong)1 : 0, null, SeriesDataType.Bool);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="DateTime64"/>.</summary>
    public static SeriesValue FromDateTime64(DateTime64 value)
    {
        return new((ulong)value.TotalMilliseconds, null, SeriesDataType.DateTime64);
    }

    /// <summary>Stores a calendar date without a time or time zone.</summary>
    public static SeriesValue FromDateOnly(DateOnly value)
    {
        return new((ulong)value.DayNumber, null, SeriesDataType.DateOnly);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="DateTime"/>.</summary>
    /// <remarks>
    /// Only the ticks are kept, not the <see cref="DateTimeKind"/>. <see cref="ToDateTime"/> returns them as UTC, so
    /// convert a local time with <see cref="DateTime.ToUniversalTime"/> first.
    /// </remarks>
    public static SeriesValue FromDateTime(DateTime value)
    {
        return new((ulong)value.Ticks, null, SeriesDataType.DateTime);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping a <see cref="DateTimeOffset"/>.</summary>
    /// <remarks>Only the instant is kept. <see cref="ToDateTimeOffset"/> returns it with an offset of zero.</remarks>
    public static SeriesValue FromDateTimeOffset(DateTimeOffset value)
    {
        return new((ulong)value.UtcTicks, null, SeriesDataType.DateTimeOffset);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="sbyte"/>. NA-ness is preserved across <c>From</c>/<c>To</c> round-trips.</summary>
    public static SeriesValue FromNaInt8(NaInt<sbyte> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaInt8)
            : new((ulong)(sbyte)value, null, SeriesDataType.NaInt8);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="short"/>. NA-ness is preserved across <c>From</c>/<c>To</c> round-trips.</summary>
    public static SeriesValue FromNaInt16(NaInt<short> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaInt16)
            : new((ulong)(short)value, null, SeriesDataType.NaInt16);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="int"/>. NA-ness is preserved across <c>From</c>/<c>To</c> round-trips.</summary>
    public static SeriesValue FromNaInt32(NaInt<int> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaInt32)
            : new((ulong)(int)value, null, SeriesDataType.NaInt32);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="long"/>. NA-ness is preserved across <c>From</c>/<c>To</c> round-trips.</summary>
    public static SeriesValue FromNaInt64(NaInt<long> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaInt64)
            : new((ulong)(long)value, null, SeriesDataType.NaInt64);
    }

    /// <summary>
    /// Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="Int128"/>.
    /// NA-ness is preserved across <c>From</c>/<c>To</c> round-trips. A value that is present is boxed.
    /// </summary>
    public static SeriesValue FromNaInt128(NaInt<Int128> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaInt128)
            : new(0, (Int128)value, SeriesDataType.NaInt128);
    }

    /// <summary>
    /// Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="UInt128"/>.
    /// NA-ness is preserved across <c>From</c>/<c>To</c> round-trips. A value that is present is boxed.
    /// </summary>
    public static SeriesValue FromNaUInt128(NaInt<UInt128> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaUInt128)
            : new(0, (UInt128)value, SeriesDataType.NaUInt128);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="byte"/>.</summary>
    public static SeriesValue FromNaUInt8(NaInt<byte> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaUInt8)
            : new((byte)value, null, SeriesDataType.NaUInt8);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="ushort"/>.</summary>
    public static SeriesValue FromNaUInt16(NaInt<ushort> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaUInt16)
            : new((ushort)value, null, SeriesDataType.NaUInt16);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="uint"/>.</summary>
    public static SeriesValue FromNaUInt32(NaInt<uint> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaUInt32)
            : new((uint)value, null, SeriesDataType.NaUInt32);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="ulong"/>.</summary>
    public static SeriesValue FromNaUInt64(NaInt<ulong> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaUInt64)
            : new((ulong)value, null, SeriesDataType.NaUInt64);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaFloat{T}"/> over <see cref="float"/>. NA-ness is preserved across <c>From</c>/<c>To</c> round-trips.</summary>
    public static SeriesValue FromNaFloat32(NaFloat<float> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaFloat32)
            : new(BitConverter.SingleToUInt32Bits((float)value), null, SeriesDataType.NaFloat32);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaFloat{T}"/> over <see cref="Half"/>. NA-ness is preserved across <c>From</c>/<c>To</c> round-trips.</summary>
    public static SeriesValue FromNaFloat16(NaFloat<Half> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaFloat16)
            : new(BitConverter.HalfToUInt16Bits((Half)value), null, SeriesDataType.NaFloat16);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaFloat{T}"/> over <see cref="double"/>. NA-ness is preserved across <c>From</c>/<c>To</c> round-trips.</summary>
    public static SeriesValue FromNaFloat64(NaFloat<double> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaFloat64)
            : new(BitConverter.DoubleToUInt64Bits((double)value), null, SeriesDataType.NaFloat64);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaValue{T}"/> over <see cref="string"/>. Na is encoded as a null reference and is recovered by <see cref="ToNaString"/>.</summary>
    public static SeriesValue FromNaString(NaValue<string> value)
    {
        // NA is a null reference.
        return value.IsNa
            ? new(0, null, SeriesDataType.NaString)
            : new(0, (string)value, SeriesDataType.NaString);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaValue{T}"/> over <see cref="char"/>.</summary>
    public static SeriesValue FromNaChar(NaValue<char> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaChar)
            : new((char)value, null, SeriesDataType.NaChar);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaValue{T}"/> over <see cref="bool"/>.</summary>
    public static SeriesValue FromNaBoolean(NaValue<bool> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaBool)
            : new(((bool)value) ? (ulong)1 : 0, null, SeriesDataType.NaBool);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaInt{T}"/> over <see cref="DateTime64"/>.</summary>
    public static SeriesValue FromNaDateTime64(NaInt<DateTime64> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaDateTime64)
            : new((ulong)((DateTime64)value).TotalMilliseconds, null, SeriesDataType.NaDateTime64);
    }

    /// <summary>Stores a calendar date or NA. Day zero is a present date.</summary>
    public static SeriesValue FromNaDateOnly(NaValue<DateOnly> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaDateOnly)
            : new((ulong)value.Value.DayNumber, null, SeriesDataType.NaDateOnly);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaValue{T}"/> over <see cref="DateTime"/>.</summary>
    /// <remarks>
    /// Only the ticks are kept, not the <see cref="DateTimeKind"/>. <see cref="ToNaDateTime"/> returns them as UTC, so
    /// convert a local time with <see cref="DateTime.ToUniversalTime"/> first.
    /// </remarks>
    public static SeriesValue FromNaDateTime(NaValue<DateTime> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaDateTime)
            : new((ulong)((DateTime)value).Ticks, null, SeriesDataType.NaDateTime);
    }

    /// <summary>Creates a <see cref="SeriesValue"/> wrapping an <see cref="NaValue{T}"/> over <see cref="DateTimeOffset"/>.</summary>
    /// <remarks>Only the instant is kept. <see cref="ToNaDateTimeOffset"/> returns it with an offset of zero.</remarks>
    public static SeriesValue FromNaDateTimeOffset(NaValue<DateTimeOffset> value)
    {
        return value.IsNa
            ? new(0, s_naSentinel, SeriesDataType.NaDateTimeOffset)
            : new((ulong)((DateTimeOffset)value).UtcTicks, null, SeriesDataType.NaDateTimeOffset);
    }

    /// <summary>
    /// Creates a <see cref="SeriesValue"/> from a generic <typeparamref name="T"/> by
    /// calling the factory for that type (<see cref="FromInt32(int)"/>, <see cref="FromString(string)"/>, etc.).
    /// </summary>
    /// <typeparam name="T">The element type. Must be one of the types that
    /// has a corresponding <see cref="SeriesDataType"/>.</typeparam>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not a
    /// supported element type.</exception>
    public static SeriesValue FromValue<T>(T value)
        where T : IEquatable<T>
    {
        if (typeof(T) == typeof(sbyte))
        {
            return FromInt8((sbyte)(object)value!);
        }

        if (typeof(T) == typeof(short))
        {
            return FromInt16((short)(object)value!);
        }

        if (typeof(T) == typeof(int))
        {
            return FromInt32((int)(object)value!);
        }

        if (typeof(T) == typeof(long))
        {
            return FromInt64((long)(object)value!);
        }

        if (typeof(T) == typeof(byte))
        {
            return FromUInt8((byte)(object)value!);
        }

        if (typeof(T) == typeof(ushort))
        {
            return FromUInt16((ushort)(object)value!);
        }

        if (typeof(T) == typeof(uint))
        {
            return FromUInt32((uint)(object)value!);
        }

        if (typeof(T) == typeof(ulong))
        {
            return FromUInt64((ulong)(object)value!);
        }

        if (typeof(T) == typeof(float))
        {
            return FromFloat32((float)(object)value!);
        }

        if (typeof(T) == typeof(double))
        {
            return FromFloat64((double)(object)value!);
        }

        if (typeof(T) == typeof(Half))
        {
            return FromFloat16((Half)(object)value!);
        }

        if (typeof(T) == typeof(char))
        {
            return FromChar((char)(object)value!);
        }

        if (typeof(T) == typeof(bool))
        {
            return FromBoolean((bool)(object)value!);
        }

        if (typeof(T) == typeof(DateOnly))
        {
            return FromDateOnly((DateOnly)(object)value!);
        }

        if (typeof(T) == typeof(DateTime))
        {
            return FromDateTime((DateTime)(object)value!);
        }

        if (typeof(T) == typeof(DateTimeOffset))
        {
            return FromDateTimeOffset((DateTimeOffset)(object)value!);
        }

        if (typeof(T) == typeof(DateTime64))
        {
            return FromDateTime64((DateTime64)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<sbyte>))
        {
            return FromNaInt8((NaInt<sbyte>)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<short>))
        {
            return FromNaInt16((NaInt<short>)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<int>))
        {
            return FromNaInt32((NaInt<int>)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<long>))
        {
            return FromNaInt64((NaInt<long>)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<byte>))
        {
            return FromNaUInt8((NaInt<byte>)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<ushort>))
        {
            return FromNaUInt16((NaInt<ushort>)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<uint>))
        {
            return FromNaUInt32((NaInt<uint>)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<ulong>))
        {
            return FromNaUInt64((NaInt<ulong>)(object)value!);
        }

        if (typeof(T) == typeof(NaFloat<float>))
        {
            return FromNaFloat32((NaFloat<float>)(object)value!);
        }

        if (typeof(T) == typeof(NaFloat<double>))
        {
            return FromNaFloat64((NaFloat<double>)(object)value!);
        }

        if (typeof(T) == typeof(NaFloat<Half>))
        {
            return FromNaFloat16((NaFloat<Half>)(object)value!);
        }

        if (typeof(T) == typeof(NaValue<string>))
        {
            return FromNaString((NaValue<string>)(object)value!);
        }

        if (typeof(T) == typeof(NaValue<char>))
        {
            return FromNaChar((NaValue<char>)(object)value!);
        }

        if (typeof(T) == typeof(NaValue<bool>))
        {
            return FromNaBoolean((NaValue<bool>)(object)value!);
        }

        if (typeof(T) == typeof(NaValue<DateOnly>))
        {
            return FromNaDateOnly((NaValue<DateOnly>)(object)value!);
        }

        if (typeof(T) == typeof(NaValue<DateTime>))
        {
            return FromNaDateTime((NaValue<DateTime>)(object)value!);
        }

        if (typeof(T) == typeof(NaValue<DateTimeOffset>))
        {
            return FromNaDateTimeOffset((NaValue<DateTimeOffset>)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<DateTime64>))
        {
            return FromNaDateTime64((NaInt<DateTime64>)(object)value!);
        }

        if (typeof(T) == typeof(Int128))
        {
            return FromInt128((Int128)(object)value!);
        }

        if (typeof(T) == typeof(decimal))
        {
            return FromDecimal((decimal)(object)value!);
        }

        if (typeof(T) == typeof(NaValue<decimal>))
        {
            return FromNaDecimal((NaValue<decimal>)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<Int128>))
        {
            return FromNaInt128((NaInt<Int128>)(object)value!);
        }

        if (typeof(T) == typeof(UInt128))
        {
            return FromUInt128((UInt128)(object)value!);
        }

        if (typeof(T) == typeof(NaInt<UInt128>))
        {
            return FromNaUInt128((NaInt<UInt128>)(object)value!);
        }

        if (typeof(T) == typeof(SeriesValue))
        {
            return (SeriesValue)(object)value!;
        }

        // FromString accepts a null string.
        if (typeof(T) == typeof(string))
        {
            return FromString((string)(object)value!);
        }

        throw new NotSupportedException($"Cannot convert {typeof(T)} to SeriesValue.");
    }

    /// <summary>Returns the underlying <see cref="sbyte"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Int8"/>.</exception>
    public sbyte ToInt8()
    {
        ThrowIfNot(SeriesDataType.Int8);
        return (sbyte)_bits;
    }

    /// <summary>Returns the underlying <see cref="short"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Int16"/>.</exception>
    public short ToInt16()
    {
        ThrowIfNot(SeriesDataType.Int16);
        return (short)_bits;
    }

    /// <summary>Returns the underlying <see cref="int"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Int32"/>.</exception>
    public int ToInt32()
    {
        ThrowIfNot(SeriesDataType.Int32);
        return (int)_bits;
    }

    /// <summary>Returns the underlying <see cref="long"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Int64"/>.</exception>
    public long ToInt64()
    {
        ThrowIfNot(SeriesDataType.Int64);
        return (long)_bits;
    }

    /// <summary>Returns the underlying <see cref="Int128"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Int128"/>.</exception>
    public Int128 ToInt128()
    {
        ThrowIfNot(SeriesDataType.Int128);
        return (Int128)_ref!;
    }

    /// <summary>Returns the underlying <see cref="decimal"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Decimal"/>.</exception>
    public decimal ToDecimal()
    {
        ThrowIfNot(SeriesDataType.Decimal);
        return (decimal)_ref!;
    }

    /// <summary>Returns the decimal with its original scale, or NA if it was missing.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaDecimal"/>.</exception>
    public NaValue<decimal> ToNaDecimal()
    {
        ThrowIfNot(SeriesDataType.NaDecimal);
        return IsNaSentinel ? NaValue<decimal>.Na : (decimal)_ref!;
    }

    /// <summary>Returns the underlying <see cref="UInt128"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.UInt128"/>.</exception>
    public UInt128 ToUInt128()
    {
        ThrowIfNot(SeriesDataType.UInt128);
        return (UInt128)_ref!;
    }

    /// <summary>Returns the underlying <see cref="byte"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.UInt8"/>.</exception>
    public byte ToUInt8()
    {
        ThrowIfNot(SeriesDataType.UInt8);
        return (byte)_bits;
    }

    /// <summary>Returns the underlying <see cref="ushort"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.UInt16"/>.</exception>
    public ushort ToUInt16()
    {
        ThrowIfNot(SeriesDataType.UInt16);
        return (ushort)_bits;
    }

    /// <summary>Returns the underlying <see cref="uint"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.UInt32"/>.</exception>
    public uint ToUInt32()
    {
        ThrowIfNot(SeriesDataType.UInt32);
        return (uint)_bits;
    }

    /// <summary>Returns the underlying <see cref="ulong"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.UInt64"/>.</exception>
    public ulong ToUInt64()
    {
        ThrowIfNot(SeriesDataType.UInt64);
        return _bits;
    }

    /// <summary>Returns the underlying <see cref="Half"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Float16"/>.</exception>
    public Half ToFloat16()
    {
        ThrowIfNot(SeriesDataType.Float16);
        return BitConverter.UInt16BitsToHalf((ushort)_bits);
    }

    /// <summary>Returns the underlying <see cref="float"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Float32"/>.</exception>
    public float ToFloat32()
    {
        ThrowIfNot(SeriesDataType.Float32);
        return BitConverter.UInt32BitsToSingle((uint)_bits);
    }

    /// <summary>Returns the underlying <see cref="double"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Float64"/>.</exception>
    public double ToFloat64()
    {
        ThrowIfNot(SeriesDataType.Float64);
        return BitConverter.UInt64BitsToDouble(_bits);
    }

    /// <summary>Returns the underlying <see cref="char"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Char"/>.</exception>
    public char ToChar()
    {
        ThrowIfNot(SeriesDataType.Char);
        return (char)_bits;
    }

    /// <summary>Returns the underlying <see cref="bool"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.Bool"/>.</exception>
    public bool ToBoolean()
    {
        ThrowIfNot(SeriesDataType.Bool);
        return _bits != 0;
    }

    /// <summary>Returns the stored calendar date.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.DateOnly"/>.</exception>
    public DateOnly ToDateOnly()
    {
        ThrowIfNot(SeriesDataType.DateOnly);
        return DateOnly.FromDayNumber((int)_bits);
    }

    /// <summary>Returns the ticks of the underlying <see cref="DateTime"/> as UTC, whatever kind it had.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.DateTime"/>.</exception>
    public DateTime ToDateTime()
    {
        ThrowIfNot(SeriesDataType.DateTime);
        return new DateTime((long)_bits, DateTimeKind.Utc);
    }

    /// <summary>Returns the underlying <see cref="DateTimeOffset"/> value (zero offset).</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.DateTimeOffset"/>.</exception>
    public DateTimeOffset ToDateTimeOffset()
    {
        ThrowIfNot(SeriesDataType.DateTimeOffset);
        return new DateTimeOffset((long)_bits, TimeSpan.Zero);
    }

    /// <summary>Returns the underlying <see cref="DateTime64"/> value.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.DateTime64"/>.</exception>
    public DateTime64 ToDateTime64()
    {
        ThrowIfNot(SeriesDataType.DateTime64);
        return new DateTime64((long)_bits);
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="sbyte"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaInt8"/>.</exception>
    public NaInt<sbyte> ToNaInt8()
    {
        ThrowIfNot(SeriesDataType.NaInt8);
        return IsNaSentinel ? NaInt<sbyte>.Na : (sbyte)_bits;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="short"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaInt16"/>.</exception>
    public NaInt<short> ToNaInt16()
    {
        ThrowIfNot(SeriesDataType.NaInt16);
        return IsNaSentinel ? NaInt<short>.Na : (short)_bits;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="int"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaInt32"/>.</exception>
    public NaInt<int> ToNaInt32()
    {
        ThrowIfNot(SeriesDataType.NaInt32);
        return IsNaSentinel ? NaInt<int>.Na : (int)_bits;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="long"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaInt64"/>.</exception>
    public NaInt<long> ToNaInt64()
    {
        ThrowIfNot(SeriesDataType.NaInt64);
        return IsNaSentinel ? NaInt<long>.Na : (long)_bits;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="Int128"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaInt128"/>.</exception>
    public NaInt<Int128> ToNaInt128()
    {
        ThrowIfNot(SeriesDataType.NaInt128);
        return IsNaSentinel ? NaInt<Int128>.Na : (Int128)_ref!;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="UInt128"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaUInt128"/>.</exception>
    public NaInt<UInt128> ToNaUInt128()
    {
        ThrowIfNot(SeriesDataType.NaUInt128);
        return IsNaSentinel ? NaInt<UInt128>.Na : (UInt128)_ref!;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="byte"/>.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaUInt8"/>.</exception>
    public NaInt<byte> ToNaUInt8()
    {
        ThrowIfNot(SeriesDataType.NaUInt8);
        return IsNaSentinel ? NaInt<byte>.Na : (byte)_bits;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="ushort"/>.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaUInt16"/>.</exception>
    public NaInt<ushort> ToNaUInt16()
    {
        ThrowIfNot(SeriesDataType.NaUInt16);
        return IsNaSentinel ? NaInt<ushort>.Na : (ushort)_bits;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="uint"/>.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaUInt32"/>.</exception>
    public NaInt<uint> ToNaUInt32()
    {
        ThrowIfNot(SeriesDataType.NaUInt32);
        return IsNaSentinel ? NaInt<uint>.Na : (uint)_bits;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="ulong"/>.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaUInt64"/>.</exception>
    public NaInt<ulong> ToNaUInt64()
    {
        ThrowIfNot(SeriesDataType.NaUInt64);
        return IsNaSentinel ? NaInt<ulong>.Na : _bits;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaFloat{T}"/> over <see cref="float"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaFloat32"/>.</exception>
    public NaFloat<float> ToNaFloat32()
    {
        ThrowIfNot(SeriesDataType.NaFloat32);
        return IsNaSentinel ? NaFloat<float>.Na : BitConverter.UInt32BitsToSingle((uint)_bits);
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaFloat{T}"/> over <see cref="Half"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaFloat16"/>.</exception>
    public NaFloat<Half> ToNaFloat16()
    {
        ThrowIfNot(SeriesDataType.NaFloat16);
        return IsNaSentinel ? NaFloat<Half>.Na : BitConverter.UInt16BitsToHalf((ushort)_bits);
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaFloat{T}"/> over <see cref="double"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaFloat64"/>.</exception>
    public NaFloat<double> ToNaFloat64()
    {
        ThrowIfNot(SeriesDataType.NaFloat64);
        return IsNaSentinel ? NaFloat<double>.Na : BitConverter.UInt64BitsToDouble(_bits);
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaValue{T}"/> over <see cref="string"/>. A null reference is decoded as Na.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaString"/>.</exception>
    public NaValue<string> ToNaString()
    {
        ThrowIfNot(SeriesDataType.NaString);
        // _ref==null encodes Na for NaString; the implicit operator NaValue<string>(string?)
        // returns the Na default for null and wraps non-null strings.
        return (string?)_ref;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaValue{T}"/> over <see cref="char"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaChar"/>.</exception>
    public NaValue<char> ToNaChar()
    {
        ThrowIfNot(SeriesDataType.NaChar);
        // A bare `default` would take its type from the other branch, and so give the character '\0' in place of NA.
        return IsNaSentinel ? default(NaValue<char>) : (char)_bits;
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaValue{T}"/> over <see cref="bool"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaBool"/>.</exception>
    public NaValue<bool> ToNaBoolean()
    {
        ThrowIfNot(SeriesDataType.NaBool);
        return IsNaSentinel ? default(NaValue<bool>) : _bits != 0;
    }

    /// <summary>Returns the stored calendar date or NA.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaDateOnly"/>.</exception>
    public NaValue<DateOnly> ToNaDateOnly()
    {
        ThrowIfNot(SeriesDataType.NaDateOnly);
        return IsNaSentinel ? NaValue<DateOnly>.Na : DateOnly.FromDayNumber((int)_bits);
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaValue{T}"/> over <see cref="DateTime"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaDateTime"/>.</exception>
    public NaValue<DateTime> ToNaDateTime()
    {
        ThrowIfNot(SeriesDataType.NaDateTime);
        return IsNaSentinel ? default(NaValue<DateTime>) : new DateTime((long)_bits, DateTimeKind.Utc);
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaValue{T}"/> over <see cref="DateTimeOffset"/>; preserves NA-ness across the round-trip.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaDateTimeOffset"/>.</exception>
    public NaValue<DateTimeOffset> ToNaDateTimeOffset()
    {
        ThrowIfNot(SeriesDataType.NaDateTimeOffset);
        return IsNaSentinel ? default(NaValue<DateTimeOffset>) : new DateTimeOffset((long)_bits, TimeSpan.Zero);
    }

    /// <summary>Returns the underlying NA-aware <see cref="NaInt{T}"/> over <see cref="DateTime64"/>.</summary>
    /// <exception cref="InvalidOperationException">The data type is not <see cref="SeriesDataType.NaDateTime64"/>.</exception>
    public NaInt<DateTime64> ToNaDateTime64()
    {
        ThrowIfNot(SeriesDataType.NaDateTime64);
        return IsNaSentinel ? NaInt<DateTime64>.Na : new DateTime64((long)_bits);
    }

    /// <summary>
    /// Returns the value as text, with numbers and dates in <see cref="CultureInfo.InvariantCulture"/>. An NA value
    /// gives <see cref="NaValue.NaValueLabel"/>, and a null <see cref="SeriesDataType.String"/> gives <c>NULL</c>. The
    /// text of a <see cref="DateTime"/> or <see cref="DateTimeOffset"/> leaves out fractions of a second.
    /// </summary>
    public override string ToString()
    {
        return _kind switch
        {
            SeriesDataType.Bool => ToBoolean().ToString(),
            SeriesDataType.Char => ToChar().ToString(),
            SeriesDataType.DateOnly => ToDateOnly().ToString("O", CultureInfo.InvariantCulture),
            SeriesDataType.DateTime => ToDateTime().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.DateTime64 => ToDateTime64().ToString(null, CultureInfo.InvariantCulture),
            SeriesDataType.DateTimeOffset => ToDateTimeOffset().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.Float16 => ToFloat16().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.Float32 => ToFloat32().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.Float64 => ToFloat64().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.Int16 => ToInt16().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.Int32 => ToInt32().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.Int64 => ToInt64().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.Int128 => ToInt128().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.Decimal => ToDecimal().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.NaDecimal => IsNaSentinel
                ? NaValue.NaValueLabel
                : ToNaDecimal().Value.ToString(CultureInfo.InvariantCulture),
            SeriesDataType.UInt128 => ToUInt128().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.Int8 => ToInt8().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.String => _ref?.ToString() ?? NullLabel,
            SeriesDataType.UInt16 => ToUInt16().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.UInt32 => ToUInt32().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.UInt64 => ToUInt64().ToString(CultureInfo.InvariantCulture),
            SeriesDataType.UInt8 => ToUInt8().ToString(CultureInfo.InvariantCulture),
            // NaInt<T> and NaFloat<T> write NaValue.NaValueLabel for NA themselves.
            SeriesDataType.NaBool => ToNaBoolean().ToString(),
            SeriesDataType.NaChar => ToNaChar().ToString(),
            SeriesDataType.NaDateOnly => IsNaSentinel
                ? NaValue.NaValueLabel
                : ToNaDateOnly().Value.ToString("O", CultureInfo.InvariantCulture),
            SeriesDataType.NaDateTime => ToNaDateTime().IsNa
                ? NaValue.NaValueLabel
                : ToNaDateTime().Value.ToString(CultureInfo.InvariantCulture),
            SeriesDataType.NaDateTime64 => ToNaDateTime64().ToString(null, CultureInfo.InvariantCulture),
            SeriesDataType.NaDateTimeOffset => ToNaDateTimeOffset().IsNa
                ? NaValue.NaValueLabel
                : ToNaDateTimeOffset().Value.ToString(CultureInfo.InvariantCulture),
            SeriesDataType.NaFloat16 => ToNaFloat16().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaFloat32 => ToNaFloat32().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaFloat64 => ToNaFloat64().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaInt16 => ToNaInt16().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaInt32 => ToNaInt32().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaInt64 => ToNaInt64().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaInt128 => ToNaInt128().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaUInt128 => ToNaUInt128().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaInt8 => ToNaInt8().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaString => ToNaString().ToString(),
            SeriesDataType.NaUInt16 => ToNaUInt16().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaUInt32 => ToNaUInt32().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaUInt64 => ToNaUInt64().ToString("G", CultureInfo.InvariantCulture),
            SeriesDataType.NaUInt8 => ToNaUInt8().ToString("G", CultureInfo.InvariantCulture),
            _ => _bits.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// Gives the value to a table, which chooses its culture and digits. A number or a date keeps its .NET type. A missing value,
    /// a number that is not one and a null string give the words that <see cref="ToString"/> uses.
    /// </summary>
    /// <remarks>
    /// This type does not implement <see cref="IFormattable"/>. If it did, <c>Console.WriteLine(value)</c> would use the culture
    /// of the machine.
    /// </remarks>
    internal object ToCell()
    {
        if (IsNaSentinel || (_kind is SeriesDataType.NaString && _ref is null))
        {
            return DataContent.Na;
        }

        return _kind switch
        {
            SeriesDataType.Float64 or SeriesDataType.NaFloat64 => DataContent.Number(BitConverter.UInt64BitsToDouble(_bits)),
            SeriesDataType.Float32 or SeriesDataType.NaFloat32 => DataContent.Number(BitConverter.UInt32BitsToSingle((uint)_bits)),
            SeriesDataType.Float16 or SeriesDataType.NaFloat16 => DataContent.Number(BitConverter.UInt16BitsToHalf((ushort)_bits)),
            SeriesDataType.Int8 or SeriesDataType.NaInt8 => (sbyte)_bits,
            SeriesDataType.Int16 or SeriesDataType.NaInt16 => (short)_bits,
            SeriesDataType.Int32 or SeriesDataType.NaInt32 => (int)_bits,
            SeriesDataType.Int64 or SeriesDataType.NaInt64 => (long)_bits,
            SeriesDataType.UInt8 or SeriesDataType.NaUInt8 => (byte)_bits,
            SeriesDataType.UInt16 or SeriesDataType.NaUInt16 => (ushort)_bits,
            SeriesDataType.UInt32 or SeriesDataType.NaUInt32 => (uint)_bits,
            SeriesDataType.UInt64 or SeriesDataType.NaUInt64 => _bits,
            SeriesDataType.Bool or SeriesDataType.NaBool => _bits != 0,
            SeriesDataType.Char or SeriesDataType.NaChar => (char)_bits,
            SeriesDataType.DateOnly or SeriesDataType.NaDateOnly => DateOnly.FromDayNumber((int)_bits),
            SeriesDataType.DateTime or SeriesDataType.NaDateTime => new DateTime((long)_bits, DateTimeKind.Utc),
            SeriesDataType.DateTimeOffset or SeriesDataType.NaDateTimeOffset => new DateTimeOffset((long)_bits, TimeSpan.Zero),
            // A table writes a DateTime by the rules for dates, and knows nothing about a DateTime64.
            SeriesDataType.DateTime64 or SeriesDataType.NaDateTime64 => new DateTime64((long)_bits).UtcDateTime,
            // The rest are the reference itself: text, decimals and 128-bit integers.
            _ => _ref ?? DataContent.Null,
        };
    }

    /// <summary>
    /// Returns whether both values have the same data type and hold the same value. Two NA values of the same type are
    /// equal. Floating-point values compare by their bits, so zero and negative zero differ.
    /// </summary>
    public bool Equals(SeriesValue other)
    {
        return _kind == other._kind
            && _bits == other._bits
            && Equals(_ref, other._ref);
    }

    /// <summary>
    /// Returns whether this value is a <see cref="SeriesDataType.Float64"/> with the same bits as
    /// <paramref name="other"/>. Zero and negative zero therefore differ, and NaN equals only a NaN with the same bits.
    /// </summary>
    // Without the lower priority, value.Equals(1) would convert 1 to a double and so differ from value == 1.
    [OverloadResolutionPriority(-1)]
    public bool Equals(double other)
    {
        return _kind == SeriesDataType.Float64
            && _bits == BitConverter.DoubleToUInt64Bits(other);
    }

    /// <summary>
    /// Returns whether <paramref name="obj"/> is a <see cref="SeriesValue"/> equal to this one. A boxed number is not.
    /// </summary>
    public override bool Equals(object? obj) => obj is SeriesValue other && Equals(other);

    /// <summary>Returns a hash code derived from the data type, the bit pattern and the optional reference.</summary>
    public override int GetHashCode()
    {
        // Mixing the default hash after it has folded a number to 32 bits lets a column
        // of distinct values force every dictionary lookup into the same bucket.
        int hash = _ref switch
        {
            null => SeededHash.Compute(_bits),
            decimal number => SeededHash.Compute(SeededHash.GetBits(number)),
            Int128 number => SeededHash.Compute((UInt128)number),
            UInt128 number => SeededHash.Compute(number),
            _ => _ref.GetHashCode()
        };
        return HashCode.Combine(hash, _kind);
    }

    /// <summary>Equality operator. See <see cref="Equals(SeriesValue)"/>.</summary>
    public static bool operator ==(SeriesValue left, SeriesValue right)
    {
        return left.Equals(right);
    }

    /// <summary>Inequality operator. See <see cref="Equals(SeriesValue)"/>.</summary>
    public static bool operator !=(SeriesValue left, SeriesValue right)
    {
        return !(left == right);
    }

#pragma warning disable CA2225 // Operator overloads have named alternates

    /// <summary>Implicitly wraps an <see cref="sbyte"/> via <see cref="FromInt8(sbyte)"/>.</summary>
    public static implicit operator SeriesValue(sbyte value)
    {
        return FromInt8(value);
    }

    /// <summary>Implicitly wraps a <see cref="short"/> via <see cref="FromInt16(short)"/>.</summary>
    public static implicit operator SeriesValue(short value)
    {
        return FromInt16(value);
    }

    /// <summary>Implicitly wraps an <see cref="int"/> via <see cref="FromInt32(int)"/>.</summary>
    public static implicit operator SeriesValue(int value)
    {
        return FromInt32(value);
    }

    /// <summary>Implicitly wraps a <see cref="long"/> via <see cref="FromInt64(long)"/>.</summary>
    public static implicit operator SeriesValue(long value)
    {
        return FromInt64(value);
    }

    /// <summary>Implicitly wraps an <see cref="Int128"/> via <see cref="FromInt128(Int128)"/>.</summary>
    public static implicit operator SeriesValue(Int128 value)
    {
        return FromInt128(value);
    }

    /// <summary>Implicitly wraps a <see cref="decimal"/> via <see cref="FromDecimal(decimal)"/>.</summary>
    public static implicit operator SeriesValue(decimal value)
    {
        return FromDecimal(value);
    }

    /// <summary>Implicitly wraps a decimal or NA via <see cref="FromNaDecimal"/>.</summary>
    public static implicit operator SeriesValue(NaValue<decimal> value)
    {
        return FromNaDecimal(value);
    }

    /// <summary>Implicitly wraps an <see cref="UInt128"/> via <see cref="FromUInt128(UInt128)"/>.</summary>
    public static implicit operator SeriesValue(UInt128 value)
    {
        return FromUInt128(value);
    }

    /// <summary>Implicitly wraps a <see cref="byte"/> via <see cref="FromUInt8(byte)"/>.</summary>
    public static implicit operator SeriesValue(byte value)
    {
        return FromUInt8(value);
    }

    /// <summary>Implicitly wraps a <see cref="ushort"/> via <see cref="FromUInt16(ushort)"/>.</summary>
    public static implicit operator SeriesValue(ushort value)
    {
        return FromUInt16(value);
    }

    /// <summary>Implicitly wraps a <see cref="uint"/> via <see cref="FromUInt32(uint)"/>.</summary>
    public static implicit operator SeriesValue(uint value)
    {
        return FromUInt32(value);
    }

    /// <summary>Implicitly wraps a <see cref="ulong"/> via <see cref="FromUInt64(ulong)"/>.</summary>
    public static implicit operator SeriesValue(ulong value)
    {
        return FromUInt64(value);
    }

    /// <summary>Implicitly wraps a <see cref="float"/> via <see cref="FromFloat32(float)"/>.</summary>
    public static implicit operator SeriesValue(float value)
    {
        return FromFloat32(value);
    }

    /// <summary>Implicitly wraps a <see cref="double"/> via <see cref="FromFloat64(double)"/>.</summary>
    public static implicit operator SeriesValue(double value)
    {
        return FromFloat64(value);
    }

    /// <summary>Implicitly wraps a <see cref="Half"/> via <see cref="FromFloat16(Half)"/>.</summary>
    public static implicit operator SeriesValue(Half value)
    {
        return FromFloat16(value);
    }

    /// <summary>Implicitly wraps a <see cref="string"/> via <see cref="FromString(string)"/>.</summary>
    public static implicit operator SeriesValue(string value)
    {
        return FromString(value);
    }

    /// <summary>Implicitly wraps a <see cref="char"/> via <see cref="FromChar(char)"/>.</summary>
    public static implicit operator SeriesValue(char value)
    {
        return FromChar(value);
    }

    /// <summary>Implicitly wraps a <see cref="bool"/> via <see cref="FromBoolean(bool)"/>.</summary>
    public static implicit operator SeriesValue(bool value)
    {
        return FromBoolean(value);
    }

    /// <summary>Stores a calendar date through <see cref="FromDateOnly"/>.</summary>
    public static implicit operator SeriesValue(DateOnly value)
    {
        return FromDateOnly(value);
    }

    /// <summary>Implicitly wraps a <see cref="DateTime"/> via <see cref="FromDateTime(DateTime)"/>.</summary>
    /// <remarks>Only the ticks are kept, not the <see cref="DateTimeKind"/>. <see cref="ToDateTime"/> returns them as UTC.</remarks>
    public static implicit operator SeriesValue(DateTime value)
    {
        return FromDateTime(value);
    }

    /// <summary>Implicitly wraps a <see cref="DateTimeOffset"/> via <see cref="FromDateTimeOffset(DateTimeOffset)"/>.</summary>
    /// <remarks>Only the instant is kept. <see cref="ToDateTimeOffset"/> returns it with an offset of zero.</remarks>
    public static implicit operator SeriesValue(DateTimeOffset value)
    {
        return FromDateTimeOffset(value);
    }

    /// <summary>Implicitly wraps a <see cref="DateTime64"/> via <see cref="FromDateTime64(DateTime64)"/>.</summary>
    public static implicit operator SeriesValue(DateTime64 value)
    {
        return FromDateTime64(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="sbyte"/>.</summary>
    public static implicit operator SeriesValue(NaInt<sbyte> value)
    {
        return FromNaInt8(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="short"/>.</summary>
    public static implicit operator SeriesValue(NaInt<short> value)
    {
        return FromNaInt16(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="int"/>.</summary>
    public static implicit operator SeriesValue(NaInt<int> value)
    {
        return FromNaInt32(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="long"/>.</summary>
    public static implicit operator SeriesValue(NaInt<long> value)
    {
        return FromNaInt64(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="Int128"/>.</summary>
    public static implicit operator SeriesValue(NaInt<Int128> value)
    {
        return FromNaInt128(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="UInt128"/>.</summary>
    public static implicit operator SeriesValue(NaInt<UInt128> value)
    {
        return FromNaUInt128(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="byte"/>.</summary>
    public static implicit operator SeriesValue(NaInt<byte> value)
    {
        return FromNaUInt8(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="ushort"/>.</summary>
    public static implicit operator SeriesValue(NaInt<ushort> value)
    {
        return FromNaUInt16(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="uint"/>.</summary>
    public static implicit operator SeriesValue(NaInt<uint> value)
    {
        return FromNaUInt32(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="ulong"/>.</summary>
    public static implicit operator SeriesValue(NaInt<ulong> value)
    {
        return FromNaUInt64(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaFloat{T}"/> over <see cref="float"/>.</summary>
    public static implicit operator SeriesValue(NaFloat<float> value)
    {
        return FromNaFloat32(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaFloat{T}"/> over <see cref="double"/>.</summary>
    public static implicit operator SeriesValue(NaFloat<double> value)
    {
        return FromNaFloat64(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaFloat{T}"/> over <see cref="Half"/>.</summary>
    public static implicit operator SeriesValue(NaFloat<Half> value)
    {
        return FromNaFloat16(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaValue{T}"/> over <see cref="string"/>.</summary>
    public static implicit operator SeriesValue(NaValue<string> value)
    {
        return FromNaString(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaValue{T}"/> over <see cref="char"/>.</summary>
    public static implicit operator SeriesValue(NaValue<char> value)
    {
        return FromNaChar(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaValue{T}"/> over <see cref="bool"/>.</summary>
    public static implicit operator SeriesValue(NaValue<bool> value)
    {
        return FromNaBoolean(value);
    }

    /// <summary>Stores a calendar date or NA through <see cref="FromNaDateOnly"/>.</summary>
    public static implicit operator SeriesValue(NaValue<DateOnly> value)
    {
        return FromNaDateOnly(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaValue{T}"/> over <see cref="DateTime"/>.</summary>
    /// <remarks>Only the ticks are kept, not the <see cref="DateTimeKind"/>. <see cref="ToNaDateTime"/> returns them as UTC.</remarks>
    public static implicit operator SeriesValue(NaValue<DateTime> value)
    {
        return FromNaDateTime(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaValue{T}"/> over <see cref="DateTimeOffset"/>.</summary>
    /// <remarks>Only the instant is kept. <see cref="ToNaDateTimeOffset"/> returns it with an offset of zero.</remarks>
    public static implicit operator SeriesValue(NaValue<DateTimeOffset> value)
    {
        return FromNaDateTimeOffset(value);
    }

    /// <summary>Implicitly wraps an <see cref="NaInt{T}"/> over <see cref="DateTime64"/>.</summary>
    public static implicit operator SeriesValue(NaInt<DateTime64> value)
    {
        return FromNaDateTime64(value);
    }

    /// <summary>Explicitly extracts the <see cref="sbyte"/> value via <see cref="ToInt8"/>.</summary>
    public static explicit operator sbyte(SeriesValue value)
    {
        return value.ToInt8();
    }

    /// <summary>Explicitly extracts the <see cref="short"/> value via <see cref="ToInt16"/>.</summary>
    public static explicit operator short(SeriesValue value)
    {
        return value.ToInt16();
    }

    /// <summary>Explicitly extracts the <see cref="int"/> value via <see cref="ToInt32"/>.</summary>
    public static explicit operator int(SeriesValue value)
    {
        return value.ToInt32();
    }

    /// <summary>Explicitly extracts the <see cref="long"/> value via <see cref="ToInt64"/>.</summary>
    public static explicit operator long(SeriesValue value)
    {
        return value.ToInt64();
    }

    /// <summary>Explicitly extracts the <see cref="Int128"/> value via <see cref="ToInt128"/>.</summary>
    public static explicit operator Int128(SeriesValue value)
    {
        return value.ToInt128();
    }

    /// <summary>Explicitly extracts the <see cref="decimal"/> value via <see cref="ToDecimal"/>.</summary>
    public static explicit operator decimal(SeriesValue value)
    {
        return value.ToDecimal();
    }

    /// <summary>Explicitly extracts the <see cref="UInt128"/> value via <see cref="ToUInt128"/>.</summary>
    public static explicit operator UInt128(SeriesValue value)
    {
        return value.ToUInt128();
    }

    /// <summary>Explicitly extracts the <see cref="byte"/> value via <see cref="ToUInt8"/>.</summary>
    public static explicit operator byte(SeriesValue value)
    {
        return value.ToUInt8();
    }

    /// <summary>Explicitly extracts the <see cref="ushort"/> value via <see cref="ToUInt16"/>.</summary>
    public static explicit operator ushort(SeriesValue value)
    {
        return value.ToUInt16();
    }

    /// <summary>Explicitly extracts the <see cref="uint"/> value via <see cref="ToUInt32"/>.</summary>
    public static explicit operator uint(SeriesValue value)
    {
        return value.ToUInt32();
    }

    /// <summary>Explicitly extracts the <see cref="ulong"/> value via <see cref="ToUInt64"/>.</summary>
    public static explicit operator ulong(SeriesValue value)
    {
        return value.ToUInt64();
    }

    /// <summary>Explicitly extracts the <see cref="float"/> value via <see cref="ToFloat32"/>.</summary>
    public static explicit operator float(SeriesValue value)
    {
        return value.ToFloat32();
    }

    /// <summary>Explicitly extracts the <see cref="double"/> value via <see cref="ToFloat64"/>.</summary>
    public static explicit operator double(SeriesValue value)
    {
        return value.ToFloat64();
    }

    /// <summary>Explicitly extracts the <see cref="Half"/> value via <see cref="ToFloat16"/>.</summary>
    public static explicit operator Half(SeriesValue value)
    {
        return value.ToFloat16();
    }

    /// <summary>Returns the value's invariant string representation via <see cref="ToString"/>.</summary>
    public static explicit operator string(SeriesValue value)
    {
        return value.ToString();
    }

    /// <summary>Explicitly extracts the <see cref="char"/> value via <see cref="ToChar"/>.</summary>
    public static explicit operator char(SeriesValue value)
    {
        return value.ToChar();
    }

    /// <summary>Explicitly extracts the <see cref="bool"/> value via <see cref="ToBoolean"/>.</summary>
    public static explicit operator bool(SeriesValue value)
    {
        return value.ToBoolean();
    }
}
