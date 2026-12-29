// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>
    /// Returns the maximum value in <paramref name="values"/> using the type's natural ordering. If a value is NaN
    /// or NA, so is the result.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="values"/> is empty.</exception>
    public static T Max<T>(IEnumerable<T> values)
        where T : struct, INumber<T>
    {
        if (!TryGetMax(values, out var result))
        {
            ThrowHelper.ThrowInvalidOperationException("Sequence contains no elements.");
        }

        return result;
    }

    /// <summary>
    /// Returns the maximum value in <paramref name="values"/>, propagating NaN
    /// to the result when any element is NaN. Returns <see cref="IFloatingPointIeee754{TSelf}.NaN"/>
    /// when the sequence is empty.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    public static T MaxFloatingPoint<T>(this IEnumerable<T> values)
        where T : struct, IFloatingPointIeee754<T>
    {
        return TryGetMax(values, out var result) ? result : T.NaN;
    }

    /// <summary>Gets the maximum, or a missing value if there is one, unless there are no values.</summary>
    private static bool TryGetMax<T>(IEnumerable<T> values, out T result)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        result = default;

        if (values.TryGetSpan(out var span))
        {
            if (span.IsEmpty)
            {
                return false;
            }

            result = ElementwiseKernels.Max(span);
            return true;
        }

        using var e = values.GetEnumerator();

        if (!e.MoveNext())
        {
            return false;
        }

        result = e.Current;

        while (!T.IsNaN(result) && e.MoveNext())
        {
            var x = e.Current;
            result = T.IsNaN(x) ? x : T.Max(result, x);
        }

        return true;
    }
}
