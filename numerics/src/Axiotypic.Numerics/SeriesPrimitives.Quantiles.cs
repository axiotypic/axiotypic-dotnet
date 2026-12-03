// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>
    /// Divides the data into <paramref name="n"/> continuous intervals with equal
    /// probability and returns the <c>n - 1</c> cut points separating the intervals, in a new array.
    /// To write the cut points into an existing buffer, call <c>SpanPrimitives.Quantiles</c>.
    /// </summary>
    public static T[] Quantiles<T>(this IReadOnlySeries<T> series, int n = 4)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 2);
        var span = series.AsReadOnlySpan();

        // Before the result is allocated, so that refusing an empty series costs the same for any n.
        EmptySequenceException.ThrowIfEmpty(span);

        var result = new T[n - 1];
        SpanPrimitives.Quantiles(span, result);
        return result;
    }
}
