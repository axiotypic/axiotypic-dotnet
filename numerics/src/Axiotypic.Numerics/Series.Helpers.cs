// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Numerics;

public partial class Series
{
    private static readonly FrozenDictionary<SeriesDataType, string> s_labelLookup = new Dictionary<SeriesDataType, string>()
    {
        [SeriesDataType.Bool] = SeriesDataTypeLabel.Bool,
        [SeriesDataType.Char] = SeriesDataTypeLabel.Char,
        [SeriesDataType.DateTime] = SeriesDataTypeLabel.DateTime,
        [SeriesDataType.DateTime64] = SeriesDataTypeLabel.DateTime64,
        [SeriesDataType.DateTimeOffset] = SeriesDataTypeLabel.DateTimeOffset,
        [SeriesDataType.Float16] = SeriesDataTypeLabel.Float16,
        [SeriesDataType.Float32] = SeriesDataTypeLabel.Float32,
        [SeriesDataType.Float64] = SeriesDataTypeLabel.Float64,
        [SeriesDataType.Int8] = SeriesDataTypeLabel.Int8,
        [SeriesDataType.Int16] = SeriesDataTypeLabel.Int16,
        [SeriesDataType.Int32] = SeriesDataTypeLabel.Int32,
        [SeriesDataType.Int64] = SeriesDataTypeLabel.Int64,
        [SeriesDataType.String] = SeriesDataTypeLabel.String,
        [SeriesDataType.UInt8] = SeriesDataTypeLabel.UInt8,
        [SeriesDataType.UInt16] = SeriesDataTypeLabel.UInt16,
        [SeriesDataType.UInt32] = SeriesDataTypeLabel.UInt32,
        [SeriesDataType.UInt64] = SeriesDataTypeLabel.UInt64,

        [SeriesDataType.NaBool] = SeriesDataTypeLabel.NaBool,
        [SeriesDataType.NaChar] = SeriesDataTypeLabel.NaChar,
        [SeriesDataType.NaDateTime] = SeriesDataTypeLabel.NaDateTime,
        [SeriesDataType.NaDateTime64] = SeriesDataTypeLabel.NaDateTime64,
        [SeriesDataType.NaDateTimeOffset] = SeriesDataTypeLabel.NaDateTimeOffset,
        [SeriesDataType.NaFloat16] = SeriesDataTypeLabel.NaFloat16,
        [SeriesDataType.NaFloat32] = SeriesDataTypeLabel.NaFloat32,
        [SeriesDataType.NaFloat64] = SeriesDataTypeLabel.NaFloat64,
        [SeriesDataType.NaInt8] = SeriesDataTypeLabel.NaInt8,
        [SeriesDataType.NaInt16] = SeriesDataTypeLabel.NaInt16,
        [SeriesDataType.NaInt32] = SeriesDataTypeLabel.NaInt32,
        [SeriesDataType.NaInt64] = SeriesDataTypeLabel.NaInt64,
        [SeriesDataType.NaUInt8] = SeriesDataTypeLabel.NaUInt8,
        [SeriesDataType.NaUInt16] = SeriesDataTypeLabel.NaUInt16,
        [SeriesDataType.NaUInt32] = SeriesDataTypeLabel.NaUInt32,
        [SeriesDataType.NaUInt64] = SeriesDataTypeLabel.NaUInt64,

        [SeriesDataType.NaString] = SeriesDataTypeLabel.NaString,
        [SeriesDataType.Int128] = SeriesDataTypeLabel.Int128,
        [SeriesDataType.Decimal] = SeriesDataTypeLabel.Decimal,
        [SeriesDataType.UInt128] = SeriesDataTypeLabel.UInt128,
        [SeriesDataType.NaInt128] = SeriesDataTypeLabel.NaInt128,
        [SeriesDataType.NaUInt128] = SeriesDataTypeLabel.NaUInt128,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, SeriesDataType> s_dataTypeByLabel =
        s_labelLookup
        .ToDictionary(kvp => kvp.Value, kvp => kvp.Key)
        .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<SeriesDataType, Type> s_typeLookup = new Dictionary<SeriesDataType, Type>()
    {
        [SeriesDataType.Bool] = typeof(bool),
        [SeriesDataType.Char] = typeof(char),
        [SeriesDataType.DateTime] = typeof(DateTime),
        [SeriesDataType.DateTime64] = typeof(DateTime64),
        [SeriesDataType.DateTimeOffset] = typeof(DateTimeOffset),
        [SeriesDataType.Float16] = typeof(Half),
        [SeriesDataType.Float32] = typeof(float),
        [SeriesDataType.Float64] = typeof(double),
        [SeriesDataType.Int8] = typeof(sbyte),
        [SeriesDataType.Int16] = typeof(short),
        [SeriesDataType.Int32] = typeof(int),
        [SeriesDataType.Int64] = typeof(long),
        [SeriesDataType.String] = typeof(string),
        [SeriesDataType.UInt8] = typeof(byte),
        [SeriesDataType.UInt16] = typeof(ushort),
        [SeriesDataType.UInt32] = typeof(uint),
        [SeriesDataType.UInt64] = typeof(ulong),

        [SeriesDataType.NaBool] = typeof(NaValue<bool>),
        [SeriesDataType.NaChar] = typeof(NaValue<char>),
        [SeriesDataType.NaDateTime] = typeof(NaValue<DateTime>),
        [SeriesDataType.NaDateTime64] = typeof(NaInt<DateTime64>),
        [SeriesDataType.NaDateTimeOffset] = typeof(NaValue<DateTimeOffset>),
        [SeriesDataType.NaFloat16] = typeof(NaFloat<Half>),
        [SeriesDataType.NaFloat32] = typeof(NaFloat<float>),
        [SeriesDataType.NaFloat64] = typeof(NaFloat<double>),
        [SeriesDataType.NaInt8] = typeof(NaInt<sbyte>),
        [SeriesDataType.NaInt16] = typeof(NaInt<short>),
        [SeriesDataType.NaInt32] = typeof(NaInt<int>),
        [SeriesDataType.NaInt64] = typeof(NaInt<long>),
        [SeriesDataType.NaString] = typeof(NaValue<string>),
        [SeriesDataType.Int128] = typeof(Int128),
        [SeriesDataType.Decimal] = typeof(decimal),
        [SeriesDataType.UInt128] = typeof(UInt128),
        [SeriesDataType.NaInt128] = typeof(NaInt<Int128>),
        [SeriesDataType.NaUInt128] = typeof(NaInt<UInt128>),
        [SeriesDataType.NaUInt8] = typeof(NaInt<byte>),
        [SeriesDataType.NaUInt16] = typeof(NaInt<ushort>),
        [SeriesDataType.NaUInt32] = typeof(NaInt<uint>),
        [SeriesDataType.NaUInt64] = typeof(NaInt<ulong>),
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<Type, SeriesDataType> s_dataTypeByType =
        s_typeLookup
        .ToDictionary(kvp => kvp.Value, kvp => kvp.Key)
        .ToFrozenDictionary();

    private static readonly FrozenSet<SeriesDataType> s_numericTypes = new[]
    {
        SeriesDataType.DateTime64,
        SeriesDataType.Float16,
        SeriesDataType.Float32,
        SeriesDataType.Float64,
        SeriesDataType.Int8,
        SeriesDataType.Int16,
        SeriesDataType.Int32,
        SeriesDataType.Int64,
        SeriesDataType.UInt8,
        SeriesDataType.UInt16,
        SeriesDataType.UInt32,
        SeriesDataType.UInt64,
        SeriesDataType.NaDateTime64,
        SeriesDataType.NaFloat16,
        SeriesDataType.NaFloat32,
        SeriesDataType.NaFloat64,
        SeriesDataType.NaInt8,
        SeriesDataType.NaInt16,
        SeriesDataType.NaInt32,
        SeriesDataType.NaInt64,
        SeriesDataType.NaUInt8,
        SeriesDataType.NaUInt16,
        SeriesDataType.NaUInt32,
        SeriesDataType.NaUInt64,
        SeriesDataType.Int128,
        SeriesDataType.Decimal,
        SeriesDataType.UInt128,
        SeriesDataType.NaInt128,
        SeriesDataType.NaUInt128,
    }.ToFrozenSet();

    /// <summary>
    /// Returns the string label that identifies <paramref name="dataType"/> in
    /// JSON serialization (e.g. <c>"float64"</c> for <see cref="SeriesDataType.Float64"/>).
    /// </summary>
    public static string GetDataTypeLabel(SeriesDataType dataType)
    {
        return s_labelLookup[dataType];
    }

    /// <summary>
    /// Returns the <see cref="SeriesDataType"/> identified by the JSON
    /// <paramref name="label"/> (case-insensitive ordinal match).
    /// </summary>
    /// <exception cref="KeyNotFoundException">Thrown when <paramref name="label"/>
    /// does not match a known data-type label.</exception>
    public static SeriesDataType GetDataType(string label)
    {
        return s_dataTypeByLabel[label];
    }

    internal static bool TryGetDataType(string label, out SeriesDataType dataType)
    {
        return s_dataTypeByLabel.TryGetValue(label, out dataType);
    }

    /// <summary>
    /// Returns the <see cref="SeriesDataType"/> for element type
    /// <typeparamref name="T"/>.
    /// </summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a
    /// supported element type. See <see cref="Series{T}.IsSupported"/> for a non-throwing check.</exception>
    public static SeriesDataType GetDataType<T>()
    {
        return SeriesElementType<T>.IsSupported
            ? SeriesElementType<T>.DataType
            : throw NotSupportedElementType(typeof(T));
    }

    /// <summary>
    /// Returns the <see cref="SeriesDataType"/> for runtime element type
    /// <paramref name="type"/>.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="type"/> is not a
    /// supported element type.</exception>
    public static SeriesDataType GetDataType(Type type)
    {
        if (TryGetDataType(type, out var dataType))
        {
            return dataType;
        }

        throw NotSupportedElementType(type);
    }

    /// <summary>
    /// Throws when a series cannot hold <typeparamref name="T"/>. Creation paths call it before
    /// they allocate or copy, so an unsupported type fails before any work is done.
    /// </summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    internal static void ThrowIfNotSupported<T>()
    {
        if (!SeriesElementType<T>.IsSupported)
        {
            throw NotSupportedElementType(typeof(T));
        }
    }

    private static ArgumentException NotSupportedElementType(Type type)
    {
        return new ArgumentException(
            $"Type {type} is not a supported series element type. A series holds one of the "
            + $"{s_typeLookup.Count} types that {nameof(SeriesDataType)} tags; generic code can check "
            + "Series<T>.IsSupported first.");
    }

    /// <summary>
    /// Returns the runtime element <see cref="Type"/> for the given
    /// <paramref name="dataType"/>.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="dataType"/>
    /// has no corresponding runtime type.</exception>
    public static Type GetType(SeriesDataType dataType)
    {
        if (TryGetType(dataType, out var type))
        {
            return type;
        }

        throw new ArgumentException($"SeriesDataType {dataType} is not a supported data type.");
    }

    /// <summary>
    /// Attempts to map <paramref name="dataType"/> to its runtime
    /// element <see cref="Type"/>.
    /// </summary>
    /// <param name="dataType">The data-type tag.</param>
    /// <param name="type">When the method returns, the matching <see cref="Type"/>
    /// or <see langword="null"/> if no mapping was found.</param>
    /// <returns><see langword="true"/> when a mapping exists, otherwise <see langword="false"/>.</returns>
    public static bool TryGetType(SeriesDataType dataType, [NotNullWhen(true)] out Type? type)
    {
        return s_typeLookup.TryGetValue(dataType, out type);
    }

    /// <summary>
    /// Attempts to map runtime <paramref name="type"/> to its
    /// <see cref="SeriesDataType"/>.
    /// </summary>
    /// <param name="type">The runtime element type.</param>
    /// <param name="dataType">When the method returns, the matching
    /// <see cref="SeriesDataType"/>; otherwise the default value.</param>
    /// <returns><see langword="true"/> when a mapping exists, otherwise <see langword="false"/>.</returns>
    public static bool TryGetDataType(Type type, out SeriesDataType dataType)
    {
        return s_dataTypeByType.TryGetValue(type, out dataType);
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="dataType"/>
    /// represents a numeric element type: an integer, a floating-point number, a
    /// <see cref="decimal"/>, a <see cref="DateTime64"/>, or an NA-aware variant of one.
    /// </summary>
    public static bool IsNumericType(SeriesDataType dataType)
    {
        return s_numericTypes.Contains(dataType);
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="type"/> represents a
    /// numeric element type, as <see cref="IsNumericType(SeriesDataType)"/> defines it.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="type"/> is not a
    /// supported element type.</exception>
    public static bool IsNumericType(Type type)
    {
        return IsNumericType(GetDataType(type));
    }

    /// <summary>
    /// Returns <see langword="true"/> when <typeparamref name="T"/> represents
    /// a numeric element type.
    /// </summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a
    /// supported element type.</exception>
    public static bool IsNumericType<T>()
    {
        return IsNumericType(typeof(T));
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="dataType"/> is one of the NA-aware tags,
    /// whose element type can represent a missing value.
    /// </summary>
    public static bool IsNullableType(SeriesDataType dataType)
    {
        // The NA tags are one run, plus the two 128-bit ones that were added after it.
        return dataType is (>= SeriesDataType.NaFloat64 and <= SeriesDataType.NaString)
            or SeriesDataType.NaInt128
            or SeriesDataType.NaUInt128;
    }

    /// <summary>
    /// The hash code of a series of either form, from the two things about it that never change.
    /// See <see cref="Series{T}.GetHashCode"/>.
    /// </summary>
    internal static int SeriesHash(SeriesDataType dataType, int length)
    {
        return HashCode.Combine(dataType, length);
    }

    /// <summary>Allocates the storage for a new series of <paramref name="length"/> elements.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    internal static T[] NewArray<T>(int length)
    {
        ThrowIfNotSupported<T>();
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        return new T[length];
    }

    /// <summary>Copies <paramref name="values"/> into new storage for a series.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a supported element type.</exception>
    internal static T[] CopyToNewArray<T>(ReadOnlySpan<T> values)
    {
        ThrowIfNotSupported<T>();
        return values.ToArray();
    }
}

/// <summary>
/// The tag lookup for one element type, made once. The series constructors read it on every
/// creation, and <see cref="Series{T}.IsSupported"/> exposes it.
/// </summary>
internal static class SeriesElementType<T>
{
    private static readonly SeriesDataType? s_dataType =
        Series.TryGetDataType(typeof(T), out var dataType) ? dataType : null;

    /// <summary>Whether a series can hold <typeparamref name="T"/>.</summary>
    public static bool IsSupported => s_dataType.HasValue;

    /// <summary>The tag of <typeparamref name="T"/>. Meaningful only when <see cref="IsSupported"/> is true.</summary>
    public static SeriesDataType DataType => s_dataType.GetValueOrDefault();
}
