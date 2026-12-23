// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>Finds the elements at given positions in the sorted order without sorting every element.</summary>
internal static class Selection
{
    // Sorting this few elements takes less time than another partition.
    private const int SortLength = 32;

    /// <summary>
    /// Reorders <paramref name="values"/> so that the elements at <paramref name="lower"/> and
    /// <paramref name="upper"/> are the ones that sorting would put there. The two positions are the same or
    /// next to each other. Afterwards no element before <paramref name="lower"/> is larger than the one there, and
    /// none after <paramref name="upper"/> is smaller than the one there.
    /// </summary>
    /// <remarks>
    /// The time is linear for most inputs. The number of partitions is limited, and what then remains is sorted, so
    /// that the worst case grows as a sort does. No value may be NaN or NA.
    /// </remarks>
    public static void Place<T>(Span<T> values, int lower, int upper)
        where T : struct, INumber<T>
    {
        Place(values, lower, upper, 2 * BitOperations.Log2((uint)values.Length));
    }

    /// <summary>Does the same with at most <paramref name="partitions"/> partitions before the sort.</summary>
    internal static void Place<T>(Span<T> values, int lower, int upper, int partitions)
        where T : struct, INumber<T>
    {
        Debug.Assert(lower >= 0 && upper < values.Length && upper - lower is 0 or 1);
        var start = 0;
        var end = values.Length;

        while (end - start > SortLength && partitions-- > 0)
        {
            var (left, right) = Partition(values[start..end]);

            if (upper < start + left)
            {
                end = start + left;
            }
            else if (upper >= start + right)
            {
                start += right;
            }
            else
            {
                // The elements between the two parts equal the pivot, and upper is one of them.
                start = upper;
                end = upper + 1;
            }
        }

        values[start..end].Sort();

        if (lower < start)
        {
            // Nothing before start is above the element at upper, so the largest there comes just before it.
            var largest = 0;
            for (var i = 1; i < start; i++)
            {
                if (values[largest] < values[i])
                {
                    largest = i;
                }
            }

            (values[lower], values[largest]) = (values[largest], values[lower]);
        }
    }

    /// <summary>
    /// Moves the smaller elements to the front and the larger to the back. Returns the length of the front part
    /// and the start of the back part. Any elements between them equal the pivot.
    /// </summary>
    private static (int Left, int Right) Partition<T>(Span<T> values)
        where T : struct, INumber<T>
    {
        var last = values.Length - 1;
        ref var first = ref values[0];
        ref var middle = ref values[last / 2];
        ref var end = ref values[last];

        // The median of three is the pivot. The other two stop the scans at each end.
        if (middle < first)
        {
            (first, middle) = (middle, first);
        }

        if (end < first)
        {
            (first, end) = (end, first);
        }

        if (end < middle)
        {
            (middle, end) = (end, middle);
        }

        var pivot = middle;
        var i = 1;
        var j = last - 1;

        while (i <= j)
        {
            while (values[i] < pivot)
            {
                i++;
            }

            while (pivot < values[j])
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

        return (j + 1, i);
    }
}
