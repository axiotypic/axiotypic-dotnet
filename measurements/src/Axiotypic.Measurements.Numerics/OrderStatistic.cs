// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Measurements.Numerics;

/// <summary>Finds the value that a sort would leave at a position, usually without sorting.</summary>
/// <remarks>
/// Values that compare equal but are stored differently, such as -0.0 and 0.0 or 1.0m and 1.00m, might not leave the
/// same one at the position as <see cref="Array.Sort{T}(T[])"/>. So a floating-point sample with zeros of both signs is
/// sorted, and so is a decimal sample with a value equal to the selected one but of another scale or sign.
/// </remarks>
internal static class OrderStatistic
{
    /// <summary>Returns the value at <paramref name="index"/> in sorted order without changing the input.</summary>
    /// <remarks>No value may be NaN. A projection rejects it.</remarks>
    public static T Find<T>(ReadOnlySpan<T> values, int index)
    {
        var copy = values.ToArray();
        if (!HasZerosOfBothSigns(values) && TryPlace(copy, index))
        {
            if (!HasDecimalTwin(values, copy[index]))
            {
                return copy[index];
            }

            // Selection rearranged the values. Restore their order so sorting breaks ties as it would on the input.
            values.CopyTo(copy);
        }

        Array.Sort(copy);
        return copy[index];
    }

    // The numeric types that a series can hold. Selection needs a constraint that a column's type does not have.
    private static bool TryPlace<T>(T[] values, int index) =>
        TryPlace<T, int>(values, index) || TryPlace<T, double>(values, index) || TryPlace<T, decimal>(values, index)
        || TryPlace<T, sbyte>(values, index) || TryPlace<T, byte>(values, index)
        || TryPlace<T, short>(values, index) || TryPlace<T, ushort>(values, index)
        || TryPlace<T, uint>(values, index)
        || TryPlace<T, long>(values, index) || TryPlace<T, ulong>(values, index)
        || TryPlace<T, Int128>(values, index) || TryPlace<T, UInt128>(values, index)
        || TryPlace<T, float>(values, index) || TryPlace<T, Half>(values, index)
        || TryPlace<T, char>(values, index) || TryPlace<T, DateTime64>(values, index);

    private static bool TryPlace<T, TNumber>(T[] values, int index) where TNumber : struct, INumber<TNumber>
    {
        // Do not test the array itself. The runtime also lets a uint[] pass for an int[].
        if (typeof(T) != typeof(TNumber))
        {
            return false;
        }

        Selection.Place<TNumber>((TNumber[])(object)values, index, index);
        return true;
    }

    private static bool HasZerosOfBothSigns<T>(ReadOnlySpan<T> values)
    {
        if (typeof(T) != typeof(double) && typeof(T) != typeof(float) && typeof(T) != typeof(Half))
        {
            return false;
        }

        var negative = false;
        var positive = false;
        foreach (var item in values)
        {
            // The conversion keeps the sign of a zero.
            var value = typeof(T) == typeof(double) ? (double)(object)item!
                : typeof(T) == typeof(float) ? (float)(object)item!
                : (double)(Half)(object)item!;

            if (value == 0)
            {
                negative |= double.IsNegative(value);
                positive |= !double.IsNegative(value);
                if (negative && positive)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Equal decimals with the same scale and sign have the same digits.
    private static bool HasDecimalTwin<T>(ReadOnlySpan<T> values, T value)
    {
        if (typeof(T) != typeof(decimal))
        {
            return false;
        }

        var selected = (decimal)(object)value!;
        foreach (var item in values)
        {
            var other = (decimal)(object)item!;
            if ((other.Scale != selected.Scale || decimal.IsNegative(other) != decimal.IsNegative(selected))
                && other == selected)
            {
                return true;
            }
        }

        return false;
    }
}
