// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Type-classification helpers used internally by <c>Axiotypic.Numerics</c> to
/// dispatch on numeric / floating-point / NA-aware element types without
/// resorting to reflection (which is incompatible with AOT/trimming).
/// </summary>
internal static partial class NumericsNumberHelper
{
    private static readonly FrozenSet<Type> s_knownNumberTypes = FrozenSet.Create(
    [
        typeof(byte),
        typeof(sbyte),
        typeof(short),
        typeof(ushort),
        typeof(int),
        typeof(uint),
        typeof(long),
        typeof(ulong),
        typeof(Int128),
        typeof(UInt128),
        typeof(Half),
        typeof(float),
        typeof(double),
        typeof(decimal),
        typeof(DateTime64),

        typeof(NaInt<byte>),
        typeof(NaInt<sbyte>),
        typeof(NaInt<short>),
        typeof(NaInt<ushort>),
        typeof(NaInt<int>),
        typeof(NaInt<uint>),
        typeof(NaInt<long>),
        typeof(NaInt<ulong>),
        typeof(NaInt<Int128>),
        typeof(NaInt<UInt128>),
        typeof(NaFloat<Half>),
        typeof(NaFloat<float>),
        typeof(NaFloat<double>),
        typeof(NaInt<DateTime64>),
    ]);

    /// <summary>
    /// Determines if the specified type is known to implement <see cref="INumber{TSelf}"/>.
    /// This is hardcoded to avoid reflection and possible trimming issues.
    /// </summary>
    public static bool IsKnownNumberType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return s_knownNumberTypes.Contains(type);
    }

    /// <summary>
    /// Determines if the specified type is known to implement <see cref="INumber{TSelf}"/>.
    /// This is hardcoded to avoid reflection and possible trimming issues.
    /// </summary>
    public static bool IsKnownNumberType<T>()
    {
        return IsKnownNumberType(typeof(T));
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="type"/> is <see cref="float"/>, <see cref="double"/>,
    /// <see cref="Half"/> or <see cref="BFloat16"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsKnownFloatingPointIeee754Type(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type == typeof(float)
            || type == typeof(double)
            || type == typeof(Half)
            || type == typeof(BFloat16);
    }

    /// <summary>Generic-arg overload of <see cref="IsKnownFloatingPointIeee754Type(Type)"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsKnownFloatingPointIeee754Type<T>()
    {
        return IsKnownFloatingPointIeee754Type(typeof(T));
    }

    /// <summary>
    /// Returns <see langword="true"/> for <see cref="Half"/>, <see cref="BFloat16"/> and <see cref="float"/>. A total
    /// of many values overflows or stops growing in them, so a statistic with such a result is computed in
    /// <see cref="double"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNarrowerThanDouble<T>()
    {
        return typeof(T) == typeof(Half) || typeof(T) == typeof(BFloat16) || typeof(T) == typeof(float);
    }

    /// <summary>
    /// Returns <see langword="true"/> for the types whose values all fit in <see cref="double"/>, with or without
    /// NA. A mean or variance with such a result is computed in <see cref="double"/> and converted.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsComputedInDouble<T>()
    {
        return typeof(T) == typeof(double)
            || typeof(T) == typeof(float)
            || typeof(T) == typeof(Half)
            || typeof(T) == typeof(BFloat16)
            || typeof(T) == typeof(NaFloat<double>)
            || typeof(T) == typeof(NaFloat<float>)
            || typeof(T) == typeof(NaFloat<Half>)
            || typeof(T) == typeof(NaFloat<BFloat16>);
    }

    /// <summary>
    /// Returns <see langword="true"/> for the types whose values all convert to <see cref="double"/> without rounding.
    /// Converting large integers and decimals can merge values that differ.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ConvertsExactlyToDouble<T>()
    {
        return Unsafe.SizeOf<T>() <= 4 || IsComputedInDouble<T>();
    }

    /// <summary>Gets the scaled distance of a value from an origin.</summary>
    internal static double GetDistance<T>(T item, double origin, double scale)
        where T : struct, INumberBase<T>
    {
        if (!ConvertsExactlyToDouble<T>() && double.IsFinite(origin))
        {
            var nearest = T.CreateSaturating(origin);

            // Opposite signs add magnitudes, so converting them first loses nothing that matters.
            if (T.IsNegative(item) == T.IsNegative(nearest))
            {
                var distance = SubtractSameSign(item, nearest);
                var rounded = ConvertInputChecked<T, double>(nearest);
                if (Math.Abs(rounded) >= (1L << 53) && T.IsInteger(nearest))
                {
                    // A saturated integer can round back to an out-of-range origin, as long.MaxValue
                    // does at 2^63. Half the rounded value fits and is integral. Subtract it twice
                    // in the input type to recover the rounding error, even at the 128-bit limits.
                    var half = typeof(T) == typeof(decimal)
                        ? T.CreateChecked((Int128)(rounded * 0.5))
                        : T.CreateChecked(rounded * 0.5);
                    distance += SubtractSameSign(nearest - half, half);
                }

                return (distance - (origin - rounded)) * scale;
            }
        }

        return (ConvertInputChecked<T, double>(item) * scale) - (origin * scale);
    }

    /// <summary>
    /// Subtracts values of the same sign before conversion to keep differences between close integers and
    /// decimals. Subtracting the smaller magnitude from the larger also works for unsigned types.
    /// </summary>
    internal static double SubtractSameSign<T>(T value, T origin)
        where T : struct, INumberBase<T>
    {
        return T.MaxMagnitude(value, origin) == value
            ? ConvertInputChecked<T, double>(value - origin)
            : -ConvertInputChecked<T, double>(origin - value);
    }
}
