// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Measurements.Numerics;

/// <summary>Finds the value that a sort would leave at a position, usually without sorting.</summary>
/// <remarks>
/// Selection partitions around a median of three and sorts a short range, or one that partitions badly. Values that
/// compare equal but are stored differently, such as -0.0 and 0.0 or 1.0m and 1.00m, might not leave the same one at
/// the position as <see cref="Array.Sort{T}(T[])"/>. So a floating-point sample with zeros of both signs or a NaN is
/// sorted, and so is a decimal sample with a value equal to the selected one but of another scale or sign. Short
/// samples and types not listed here are always sorted.
/// </remarks>
internal static class OrderStatistic
{
    // A range of at most this many values is sorted rather than partitioned.
    private const int ShortLength = 16;

    /// <summary>Returns the value at <paramref name="index"/> of the sorted values, which stay in their order.</summary>
    public static T Find<T>(ReadOnlySpan<T> values, int index)
    {
        if (values.Length <= ShortLength || !CanSelect<T>() || HasZerosOfBothSignsOrNaN(values))
        {
            return Sort(values)[index];
        }

        var copy = values.ToArray();
        Select(copy, index);
        var value = copy[index];

        return HasDecimalTwin(values, value) ? Sort(values)[index] : value;
    }

    private static T[] Sort<T>(ReadOnlySpan<T> values)
    {
        var sorted = values.ToArray();
        Array.Sort(sorted);
        return sorted;
    }

    // Equal values of these types are stored alike, except for the cases checked below.
    private static bool CanSelect<T>()
    {
        return typeof(T) == typeof(sbyte) || typeof(T) == typeof(byte)
            || typeof(T) == typeof(short) || typeof(T) == typeof(ushort)
            || typeof(T) == typeof(int) || typeof(T) == typeof(uint)
            || typeof(T) == typeof(long) || typeof(T) == typeof(ulong)
            || typeof(T) == typeof(nint) || typeof(T) == typeof(nuint)
            || typeof(T) == typeof(Int128) || typeof(T) == typeof(UInt128)
            || typeof(T) == typeof(char)
            || typeof(T) == typeof(double) || typeof(T) == typeof(float) || typeof(T) == typeof(Half)
            || typeof(T) == typeof(decimal);
    }

    // The zeros compare equal, and so do all NaNs.
    private static bool HasZerosOfBothSignsOrNaN<T>(ReadOnlySpan<T> values)
    {
        if (typeof(T) != typeof(double) && typeof(T) != typeof(float) && typeof(T) != typeof(Half))
        {
            return false;
        }

        var negative = false;
        var positive = false;
        foreach (var item in values)
        {
            // The conversion keeps the sign of a zero and keeps NaN.
            var value = typeof(T) == typeof(double) ? (double)(object)item!
                : typeof(T) == typeof(float) ? (float)(object)item!
                : (double)(Half)(object)item!;

            if (double.IsNaN(value))
            {
                return true;
            }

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

    // Leaves the value that belongs at index there, with no greater value before it and no smaller one after it.
    private static void Select<T>(Span<T> values, int index)
    {
        var low = 0;
        var high = values.Length - 1;
        var depth = 2 * BitOperations.Log2((uint)values.Length);

        while (high - low >= ShortLength)
        {
            if (depth-- == 0)
            {
                values[low..(high + 1)].Sort();
                return;
            }

            // Order the first, middle and last values, so that each scan below stops inside the range.
            var middle = low + ((high - low) / 2);
            SwapIfGreater(values, low, middle);
            SwapIfGreater(values, low, high);
            SwapIfGreater(values, middle, high);
            var pivot = values[middle];

            var i = low;
            var j = high;
            while (i <= j)
            {
                while (Comparer<T>.Default.Compare(values[i], pivot) < 0)
                {
                    i++;
                }

                while (Comparer<T>.Default.Compare(pivot, values[j]) < 0)
                {
                    j--;
                }

                if (i <= j)
                {
                    (values[i], values[j]) = (values[j], values[i]);
                    i++;
                    j--;
                }
            }

            // Values up to j are at most the pivot, values from i are at least the pivot, and any between equal it.
            if (index <= j)
            {
                high = j;
            }
            else if (index >= i)
            {
                low = i;
            }
            else
            {
                return;
            }
        }

        values[low..(high + 1)].Sort();
    }

    private static void SwapIfGreater<T>(Span<T> values, int first, int second)
    {
        if (Comparer<T>.Default.Compare(values[first], values[second]) > 0)
        {
            (values[first], values[second]) = (values[second], values[first]);
        }
    }
}
