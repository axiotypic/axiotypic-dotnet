// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public partial class Series
{
    private static readonly FrozenDictionary<SeriesDataType, ElementTypeInfo> s_elementTypes =
        new Dictionary<SeriesDataType, ElementTypeInfo>
        {
            [SeriesDataType.Float64] = Element<double>(SeriesDataTypeLabel.Float64, isNumeric: true, double.NaN),
            [SeriesDataType.Float32] = Element<float>(SeriesDataTypeLabel.Float32, isNumeric: true, float.NaN),
            [SeriesDataType.Float16] = Element<Half>(SeriesDataTypeLabel.Float16, isNumeric: true, Half.NaN),
            [SeriesDataType.Int64] = Element<long>(SeriesDataTypeLabel.Int64, isNumeric: true),
            [SeriesDataType.UInt64] = Element<ulong>(SeriesDataTypeLabel.UInt64, isNumeric: true),
            [SeriesDataType.Int32] = Element<int>(SeriesDataTypeLabel.Int32, isNumeric: true),
            [SeriesDataType.UInt32] = Element<uint>(SeriesDataTypeLabel.UInt32, isNumeric: true),
            [SeriesDataType.Int16] = Element<short>(SeriesDataTypeLabel.Int16, isNumeric: true),
            [SeriesDataType.UInt16] = Element<ushort>(SeriesDataTypeLabel.UInt16, isNumeric: true),
            [SeriesDataType.Int8] = Element<sbyte>(SeriesDataTypeLabel.Int8, isNumeric: true),
            [SeriesDataType.UInt8] = Element<byte>(SeriesDataTypeLabel.UInt8, isNumeric: true),
            [SeriesDataType.DateTime64] = Element<DateTime64>(SeriesDataTypeLabel.DateTime64, isNumeric: true),
            [SeriesDataType.DateTime] = Element<DateTime>(SeriesDataTypeLabel.DateTime, isNumeric: false),
            [SeriesDataType.DateTimeOffset] = Element<DateTimeOffset>(SeriesDataTypeLabel.DateTimeOffset, isNumeric: false),
            [SeriesDataType.Bool] = Element<bool>(SeriesDataTypeLabel.Bool, isNumeric: false),
            [SeriesDataType.Char] = Element<char>(SeriesDataTypeLabel.Char, isNumeric: false),
            [SeriesDataType.String] = Element<string>(SeriesDataTypeLabel.String, isNumeric: false),
            [SeriesDataType.NaFloat64] = Element<NaFloat<double>>(SeriesDataTypeLabel.NaFloat64, isNumeric: true, NaFloat<double>.Na),
            [SeriesDataType.NaFloat32] = Element<NaFloat<float>>(SeriesDataTypeLabel.NaFloat32, isNumeric: true, NaFloat<float>.Na),
            [SeriesDataType.NaFloat16] = Element<NaFloat<Half>>(SeriesDataTypeLabel.NaFloat16, isNumeric: true, NaFloat<Half>.Na),
            [SeriesDataType.NaInt64] = Element<NaInt<long>>(SeriesDataTypeLabel.NaInt64, isNumeric: true, NaInt<long>.Na),
            [SeriesDataType.NaUInt64] = Element<NaInt<ulong>>(SeriesDataTypeLabel.NaUInt64, isNumeric: true, NaInt<ulong>.Na),
            [SeriesDataType.NaInt32] = Element<NaInt<int>>(SeriesDataTypeLabel.NaInt32, isNumeric: true, NaInt<int>.Na),
            [SeriesDataType.NaUInt32] = Element<NaInt<uint>>(SeriesDataTypeLabel.NaUInt32, isNumeric: true, NaInt<uint>.Na),
            [SeriesDataType.NaInt16] = Element<NaInt<short>>(SeriesDataTypeLabel.NaInt16, isNumeric: true, NaInt<short>.Na),
            [SeriesDataType.NaUInt16] = Element<NaInt<ushort>>(SeriesDataTypeLabel.NaUInt16, isNumeric: true, NaInt<ushort>.Na),
            [SeriesDataType.NaInt8] = Element<NaInt<sbyte>>(SeriesDataTypeLabel.NaInt8, isNumeric: true, NaInt<sbyte>.Na),
            [SeriesDataType.NaUInt8] = Element<NaInt<byte>>(SeriesDataTypeLabel.NaUInt8, isNumeric: true, NaInt<byte>.Na),
            [SeriesDataType.NaDateTime64] = Element<NaInt<DateTime64>>(SeriesDataTypeLabel.NaDateTime64, isNumeric: true, NaInt<DateTime64>.Na),
            [SeriesDataType.NaDateTime] = Element<NaValue<DateTime>>(SeriesDataTypeLabel.NaDateTime, isNumeric: false),
            [SeriesDataType.NaDateTimeOffset] = Element<NaValue<DateTimeOffset>>(SeriesDataTypeLabel.NaDateTimeOffset, isNumeric: false),
            [SeriesDataType.NaBool] = Element<NaValue<bool>>(SeriesDataTypeLabel.NaBool, isNumeric: false),
            [SeriesDataType.NaChar] = Element<NaValue<char>>(SeriesDataTypeLabel.NaChar, isNumeric: false),
            [SeriesDataType.NaString] = Element<NaValue<string>>(SeriesDataTypeLabel.NaString, isNumeric: false),
            [SeriesDataType.Int128] = Element<Int128>(SeriesDataTypeLabel.Int128, isNumeric: true),
            [SeriesDataType.UInt128] = Element<UInt128>(SeriesDataTypeLabel.UInt128, isNumeric: true),
            [SeriesDataType.NaInt128] = Element<NaInt<Int128>>(SeriesDataTypeLabel.NaInt128, isNumeric: true, NaInt<Int128>.Na),
            [SeriesDataType.NaUInt128] = Element<NaInt<UInt128>>(SeriesDataTypeLabel.NaUInt128, isNumeric: true, NaInt<UInt128>.Na),
            [SeriesDataType.Decimal] = Element<decimal>(SeriesDataTypeLabel.Decimal, isNumeric: true),
            [SeriesDataType.NaDecimal] = Element<NaValue<decimal>>(SeriesDataTypeLabel.NaDecimal, isNumeric: true),
            [SeriesDataType.DateOnly] = Element<DateOnly>(SeriesDataTypeLabel.DateOnly, isNumeric: false),
            [SeriesDataType.NaDateOnly] = Element<NaValue<DateOnly>>(SeriesDataTypeLabel.NaDateOnly, isNumeric: false),
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, SeriesDataType> s_dataTypeByLabel =
        s_elementTypes.ToFrozenDictionary(entry => entry.Value.Label, entry => entry.Key, StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<Type, SeriesDataType> s_dataTypeByType =
        s_elementTypes.ToFrozenDictionary(entry => entry.Value.Type, entry => entry.Key);

    private readonly record struct ElementTypeInfo(Type Type, string Label, bool IsNumeric, FrameSeries Operations);

    // Keep typed binding and copying in the same table as all supported types.
    // This also works under Native AOT without constructing a generic type at run time.
    private static ElementTypeInfo Element<T>(string label, bool isNumeric, T missing = default!) where T : IEquatable<T> =>
        new(typeof(T), label, isNumeric, new FrameSeries<T>(missing));

    internal static ColumnRef CreateColumnReference(string name, SeriesDataType dataType) =>
        s_elementTypes[dataType].Operations.Reference(name);

    internal static FrameSeries OperationsFor(IReadOnlySeries series) =>
        s_elementTypes[GetDataType(series.ItemType)].Operations;

    internal static T Missing<T>() where T : IEquatable<T> =>
        ((FrameSeries<T>)s_elementTypes[GetDataType<T>()].Operations).Missing;

    /// <summary>Gets the label of every data type.</summary>
    internal static ImmutableArray<string> DataTypeLabels => s_dataTypeByLabel.Keys;

    /// <summary>
    /// Returns the string label that identifies <paramref name="dataType"/> in
    /// JSON serialization (e.g. <c>"float64"</c> for <see cref="SeriesDataType.Float64"/>).
    /// </summary>
    /// <exception cref="KeyNotFoundException"><paramref name="dataType"/> is not a defined tag.</exception>
    public static string GetDataTypeLabel(SeriesDataType dataType)
    {
        return s_elementTypes[dataType].Label;
    }

    /// <summary>
    /// Returns the <see cref="SeriesDataType"/> identified by the JSON
    /// <paramref name="label"/> (case-insensitive ordinal match).
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">Thrown when <paramref name="label"/>
    /// does not match a known data-type label.</exception>
    public static SeriesDataType GetDataType(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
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
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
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
            + $"{s_elementTypes.Count} types that {nameof(SeriesDataType)} tags; generic code can check "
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
        type = s_elementTypes.TryGetValue(dataType, out var info) ? info.Type : null;
        return type is not null;
    }

    /// <summary>
    /// Attempts to map runtime <paramref name="type"/> to its
    /// <see cref="SeriesDataType"/>.
    /// </summary>
    /// <param name="type">The runtime element type.</param>
    /// <param name="dataType">When the method returns, the matching
    /// <see cref="SeriesDataType"/>; otherwise the default value.</param>
    /// <returns><see langword="true"/> when a mapping exists, otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public static bool TryGetDataType(Type type, out SeriesDataType dataType)
    {
        ArgumentNullException.ThrowIfNull(type);
        return s_dataTypeByType.TryGetValue(type, out dataType);
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="dataType"/>
    /// represents a numeric element type: an integer, a floating-point number, a
    /// <see cref="decimal"/>, a <see cref="DateTime64"/>, or an NA-aware variant of one.
    /// </summary>
    public static bool IsNumericType(SeriesDataType dataType)
    {
        return s_elementTypes.TryGetValue(dataType, out var info) && info.IsNumeric;
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="type"/> represents a
    /// numeric element type, as <see cref="IsNumericType(SeriesDataType)"/> defines it.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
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
        // Later NA tags lie outside the original range.
        return dataType is (>= SeriesDataType.NaFloat64 and <= SeriesDataType.NaString)
            or SeriesDataType.NaInt128
            or SeriesDataType.NaUInt128
            or SeriesDataType.NaDecimal
            or SeriesDataType.NaDateOnly;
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
