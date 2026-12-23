// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Conversion extensions over generic-math <see cref="INumber{T}"/> values that
/// surface the three standard <c>Create*</c> conversion modes (checked,
/// saturating, truncating) for the most common integer targets.
/// </summary>
public static class NumberExtensions
{
    /// <summary>Converts <paramref name="value"/> to <see cref="int"/> with overflow checking.</summary>
    /// <exception cref="OverflowException"><paramref name="value"/> is outside <see cref="int"/>'s range, or is NaN or
    /// NA.</exception>
    public static int ToInt32Checked<T>(this T value)
        where T : struct, INumber<T>
    {
        return int.CreateChecked(value);
    }

    /// <summary>Converts <paramref name="value"/> to <see cref="int"/>, saturating at <see cref="int.MinValue"/>/<see cref="int.MaxValue"/> on overflow. NaN and NA become 0.</summary>
    public static int ToInt32Saturating<T>(this T value)
        where T : struct, INumber<T>
    {
        return int.CreateSaturating(value);
    }

    /// <summary>
    /// Converts <paramref name="value"/> to <see cref="int"/>. On overflow, an integer keeps its low bits, and a
    /// floating-point or <see cref="decimal"/> value saturates. NaN and NA become 0.
    /// </summary>
    public static int ToInt32Truncating<T>(this T value)
        where T : struct, INumber<T>
    {
        return int.CreateTruncating(value);
    }

    /// <summary>Converts <paramref name="value"/> to <see cref="uint"/> with overflow checking.</summary>
    /// <exception cref="OverflowException"><paramref name="value"/> is outside <see cref="uint"/>'s range, or is NaN or
    /// NA.</exception>
    public static uint ToUInt32Checked<T>(this T value)
        where T : struct, INumber<T>
    {
        return uint.CreateChecked(value);
    }

    /// <summary>Converts <paramref name="value"/> to <see cref="uint"/>, saturating at <c>0</c>/<see cref="uint.MaxValue"/> on overflow. NaN and NA become 0.</summary>
    public static uint ToUInt32Saturating<T>(this T value)
        where T : struct, INumber<T>
    {
        return uint.CreateSaturating(value);
    }

    /// <summary>
    /// Converts <paramref name="value"/> to <see cref="uint"/>. On overflow, an integer keeps its low bits, and a
    /// floating-point or <see cref="decimal"/> value saturates. NaN and NA become 0.
    /// </summary>
    public static uint ToUInt32Truncating<T>(this T value)
        where T : struct, INumber<T>
    {
        return uint.CreateTruncating(value);
    }

    /// <summary>Converts <paramref name="value"/> to <see cref="long"/> with overflow checking.</summary>
    /// <exception cref="OverflowException"><paramref name="value"/> is outside <see cref="long"/>'s range, or is NaN or
    /// NA.</exception>
    public static long ToInt64Checked<T>(this T value)
        where T : struct, INumber<T>
    {
        return long.CreateChecked(value);
    }

    /// <summary>Converts <paramref name="value"/> to <see cref="long"/>, saturating at <see cref="long.MinValue"/>/<see cref="long.MaxValue"/> on overflow. NaN and NA become 0.</summary>
    public static long ToInt64Saturating<T>(this T value)
        where T : struct, INumber<T>
    {
        return long.CreateSaturating(value);
    }

    /// <summary>
    /// Converts <paramref name="value"/> to <see cref="long"/>. On overflow, an integer keeps its low bits, and a
    /// floating-point or <see cref="decimal"/> value saturates. NaN and NA become 0.
    /// </summary>
    public static long ToInt64Truncating<T>(this T value)
        where T : struct, INumber<T>
    {
        return long.CreateTruncating(value);
    }

    /// <summary>Converts <paramref name="value"/> to <see cref="ulong"/> with overflow checking.</summary>
    /// <exception cref="OverflowException"><paramref name="value"/> is outside <see cref="ulong"/>'s range, or is NaN or
    /// NA.</exception>
    public static ulong ToUInt64Checked<T>(this T value)
        where T : struct, INumber<T>
    {
        return ulong.CreateChecked(value);
    }

    /// <summary>Converts <paramref name="value"/> to <see cref="ulong"/>, saturating at <c>0</c>/<see cref="ulong.MaxValue"/> on overflow. NaN and NA become 0.</summary>
    public static ulong ToUInt64Saturating<T>(this T value)
        where T : struct, INumber<T>
    {
        return ulong.CreateSaturating(value);
    }

    /// <summary>
    /// Converts <paramref name="value"/> to <see cref="ulong"/>. On overflow, an integer keeps its low bits, and a
    /// floating-point or <see cref="decimal"/> value saturates. NaN and NA become 0.
    /// </summary>
    public static ulong ToUInt64Truncating<T>(this T value)
        where T : struct, INumber<T>
    {
        return ulong.CreateTruncating(value);
    }
}
