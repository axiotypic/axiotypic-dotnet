// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>
    /// Returns the minimum value in <paramref name="values"/> using the type's natural ordering. If a value is NaN
    /// or NA, so is the result.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="values"/> is empty.</exception>
    public static T Min<T>(IEnumerable<T> values)
        where T : struct, INumber<T>
    {
        if (!TryGetMin(values, out var result))
        {
            ThrowHelper.ThrowInvalidOperationException("Sequence contains no elements.");
        }

        return result;
    }

    /// <summary>
    /// Returns the minimum value in <paramref name="values"/>, propagating NaN
    /// to the result when any element is NaN. Returns <see cref="IFloatingPointIeee754{TSelf}.NaN"/>
    /// when the sequence is empty.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    public static T MinFloatingPoint<T>(this IEnumerable<T> values)
        where T : struct, IFloatingPointIeee754<T>
    {
        return TryGetMin(values, out var result) ? result : T.NaN;
    }

    /// <summary>Gets the minimum, or a missing value if there is one, unless there are no values.</summary>
    private static bool TryGetMin<T>(IEnumerable<T> values, out T result)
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

            result = ElementwiseKernels.Min(span);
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
            result = T.IsNaN(x) ? x : T.Min(result, x);
        }

        return true;
    }
}
