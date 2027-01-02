// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

/// <summary>
/// Classifies numeric types and converts their values for generic calculations.
/// </summary>
internal static partial class NumericsNumberHelper
{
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
    /// Returns <see langword="true"/> for <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> and
    /// <see cref="Decimal32"/>. A total of many values overflows or stops growing in them, so a statistic with such a
    /// result is computed in <see cref="double"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNarrowerThanDouble<T>()
    {
        return typeof(T) == typeof(Half)
            || typeof(T) == typeof(BFloat16)
            || typeof(T) == typeof(float)
            || typeof(T) == typeof(Decimal32);
    }

    /// <summary>
    /// Returns <see langword="true"/> for the types whose values all fit in <see cref="double"/>, with or without
    /// NA. For the result of a statistic, use <see cref="IsStatisticComputedInDouble{TResult}"/>.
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
    /// Returns <see langword="true"/> if a mean, median or variance with this type of result, with or without NA, is
    /// computed in <see cref="double"/> and converted. These are the types of <see cref="IsComputedInDouble{T}"/> and
    /// <see cref="Decimal32"/>, whose values a <see cref="double"/> rounds, so it does not count as such an input.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsStatisticComputedInDouble<TResult>()
    {
        return IsComputedInDouble<TResult>() || IsDecimal32<TResult>();
    }

    /// <summary>
    /// Returns <see langword="true"/> for the types whose values all convert to <see cref="double"/> without rounding.
    /// Converting large integers and decimals can merge values that differ, or change the distance between them. The
    /// caller's own type counts as exact if it has at most four bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ConvertsExactlyToDouble<T>()
    {
        return (Unsafe.SizeOf<T>() <= 4 && !IsDecimal32<T>()) || IsComputedInDouble<T>();
    }

    /// <summary>
    /// Returns <see langword="true"/> for <see cref="Decimal32"/>, with or without NA. It has only seven digits, so a
    /// difference between two values that are not close together rounds far more in this type than in
    /// <see cref="double"/>. Use <see cref="SubtractInDecimal128{TX, TY}(TX, TY)"/> instead.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDecimal32<T>()
    {
        return typeof(T) == typeof(Decimal32) || typeof(T) == typeof(NaFloat<Decimal32>);
    }

    /// <summary>Returns <see langword="true"/> for <see cref="Decimal64"/>, with or without NA.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDecimal64<T>()
    {
        return typeof(T) == typeof(Decimal64) || typeof(T) == typeof(NaFloat<Decimal64>);
    }

    /// <summary>
    /// Returns <see langword="true"/> for <see cref="Decimal32"/> and <see cref="Decimal64"/>, with or without NA. They
    /// have too few digits to tell every <see cref="double"/> from its neighbors.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNarrowDecimal<T>()
    {
        return IsDecimal32<T>() || IsDecimal64<T>();
    }

    /// <summary>
    /// Returns <see langword="true"/> for the decimal floating-point types, with or without NA.
    /// <see cref="Decimal128"/> holds every value of the narrower ones.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsDecimalFloatingPoint<T>()
    {
        return IsNarrowDecimal<T>() || typeof(T) == typeof(Decimal128) || typeof(T) == typeof(NaFloat<Decimal128>);
    }

    /// <summary>
    /// Returns <see langword="true"/> for the decimal types with values too small for a <see cref="double"/>, with or
    /// without NA. Scale a small difference between two of them before converting it, or it can lose digits or become
    /// zero.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool HasValuesBelowDouble<T>()
    {
        return IsDecimalFloatingPoint<T>() && !IsDecimal32<T>();
    }

    /// <summary>
    /// Returns <see langword="true"/> for the types that <see cref="SubtractInDecimal128{TX, TY}(TX, TY)"/> converts
    /// without rounding, apart from the digits of a <see cref="double"/> after the first 34.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool FitsDecimal128<T>()
    {
        return ConvertsExactlyToDouble<T>()
            || IsDecimalFloatingPoint<T>()
            || typeof(T) == typeof(decimal)
            || typeof(T) == typeof(long)
            || typeof(T) == typeof(ulong)
            || typeof(T) == typeof(nint)
            || typeof(T) == typeof(nuint);
    }

    /// <summary>
    /// Returns <see langword="true"/> if a mean with a <see cref="Decimal32"/> result needs <see cref="Decimal128"/> for
    /// this type of input. A <see cref="double"/> rounds such values, so large ones that cancel would leave an error that
    /// can hide the others.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsMeanComputedInDecimal128<T, TResult>()
    {
        return IsDecimal32<TResult>()
            && !ConvertsExactlyToDouble<T>()
            && (FitsDecimal128<T>()
                || typeof(T) == typeof(NaInt<long>)
                || typeof(T) == typeof(NaInt<ulong>)
                || typeof(T) == typeof(NaInt<nint>)
                || typeof(T) == typeof(NaInt<nuint>));
    }

    /// <summary>
    /// Returns <see langword="true"/> for the types that have no value outside the normal range of a
    /// <see cref="double"/>, apart from those it holds exactly. The answer for any other type of more than four bytes,
    /// such as one of the caller's own, is <see langword="false"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool StaysInTheRangeOfDouble<T>()
    {
        return ConvertsExactlyToDouble<T>()
            || IsDecimal32<T>()
            || typeof(T) == typeof(decimal)
            || typeof(T) == typeof(long)
            || typeof(T) == typeof(ulong)
            || typeof(T) == typeof(nint)
            || typeof(T) == typeof(nuint)
            || typeof(T) == typeof(Int128)
            || typeof(T) == typeof(UInt128)
            || typeof(T) == typeof(NaInt<long>)
            || typeof(T) == typeof(NaInt<ulong>)
            || typeof(T) == typeof(NaInt<Int128>)
            || typeof(T) == typeof(NaInt<UInt128>);
    }

    /// <summary>
    /// Returns <see langword="true"/> for the types that hold only whole numbers. They cannot hold a half. This needs no
    /// list of types, and the caller can bring its own.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsIntegerType<T>()
        where T : struct, INumberBase<T>
    {
        return T.IsInteger(T.One / (T.One + T.One));
    }

    /// <summary>Gets the scaled distance of a value from an origin.</summary>
    internal static double GetDistance<T>(T item, double origin, double scale)
        where T : struct, INumberBase<T>
    {
        if (IsNarrowDecimal<T>())
        {
            // These types would round the origin.
            return GetNarrowDecimalDistance(item, origin, scale);
        }

        if (!ConvertsExactlyToDouble<T>() && double.IsFinite(origin))
        {
            var nearest = T.CreateSaturating(origin);

            // Opposite signs add magnitudes, so converting them first loses nothing that matters.
            if (T.IsNegative(item) == T.IsNegative(nearest))
            {
                var distance = SubtractInOwnType(item, nearest);
                var rounded = ConvertInputChecked<T, double>(nearest);
                if (Math.Abs(rounded) >= (1L << 53) && T.IsInteger(nearest))
                {
                    // A saturated integer can round back to an out-of-range origin, as long.MaxValue
                    // does at 2^63. Half the rounded value fits and is integral. Subtract it twice
                    // in the input type to recover the rounding error, even at the 128-bit limits.
                    var half = typeof(T) == typeof(decimal)
                        ? T.CreateChecked((Int128)(rounded * 0.5))
                        : T.CreateChecked(rounded * 0.5);
                    distance += SubtractInOwnType(nearest - half, half);
                }

                return (distance - (origin - rounded)) * scale;
            }
        }

        return (ConvertInputChecked<T, double>(item) * scale) - (origin * scale);
    }

    /// <summary>
    /// Subtracts values of the same sign before conversion to keep differences between close integers and
    /// decimals.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double SubtractSameSign<T>(T value, T origin)
        where T : struct, INumberBase<T>
    {
        // The choice is apart from the subtraction so that the compiler still inlines that for the other types.
        return IsDecimal32<T>() ? SubtractInDecimal128(value, origin) : SubtractInOwnType(value, origin);
    }

    /// <summary>
    /// Subtracts values of the same sign before conversion. Subtracting the smaller magnitude from the larger also
    /// works for unsigned types.
    /// </summary>
    private static double SubtractInOwnType<T>(T value, T origin)
        where T : struct, INumberBase<T>
    {
        return T.MaxMagnitude(value, origin) == value
            ? ConvertInputChecked<T, double>(value - origin)
            : -ConvertInputChecked<T, double>(origin - value);
    }

    /// <summary>
    /// Subtracts two numbers of any signs in <see cref="Decimal128"/>, which holds every value of the narrower decimal
    /// floating-point types and the first 34 digits of a <see cref="double"/>. Converting a <see cref="double"/> to it
    /// is slow, so do not repeat that for each value of a sample.
    /// </summary>
    internal static double SubtractInDecimal128<TX, TY>(TX x, TY y)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        return (double)(ConvertToDecimal128(x) - ConvertToDecimal128(y));
    }

    /// <summary>
    /// Subtracts as <see cref="SubtractInDecimal128{TX, TY}(TX, TY)"/> does, and scales the difference before it
    /// becomes a <see cref="double"/>. A subnormal difference then keeps its digits.
    /// </summary>
    internal static double SubtractInDecimal128<TX, TY>(TX x, TY y, double scale)
        where TX : struct, INumberBase<TX>
        where TY : struct, INumberBase<TY>
    {
        return (double)((ConvertToDecimal128(x) - ConvertToDecimal128(y)) * (Decimal128)scale);
    }

    /// <summary>
    /// Returns <see langword="true"/> if a <see cref="Decimal128"/> is certain to hold a number exactly. The answer is
    /// <see langword="false"/> for some that it does hold.
    /// </summary>
    internal static bool IsExactInDecimal128(double value)
    {
        // A multiple of 2⁻²⁰ has at most 20 digits after the point, and a number below 2⁴⁰ has at most 13 before it.
        return Math.Abs(value) < (1L << 40) && double.IsInteger(value * (1L << 20));
    }

    /// <summary>Converts a value of one of the types that <see cref="FitsDecimal128{T}"/> names.</summary>
    internal static Decimal128 ConvertToDecimal128<T>(T item)
        where T : struct, INumberBase<T>
    {
        // The caller's own small type may convert only to a double, which holds it exactly.
        return ConvertsExactlyToDouble<T>()
            ? (Decimal128)ConvertInputChecked<T, double>(item)
            : ConvertInputChecked<T, Decimal128>(item);
    }
}
