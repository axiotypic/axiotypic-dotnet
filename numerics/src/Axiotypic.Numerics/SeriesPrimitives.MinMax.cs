// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SeriesPrimitives
{
    /// <summary>Returns the largest element.</summary>
    /// <remarks>
    /// The call goes to <see cref="TensorPrimitives"/>: a NaN element makes the result NaN. This member
    /// exists so that <c>series.Max()</c> does not bind to LINQ, which enumerates the series.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="x"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="x"/> is empty.</exception>
    public static T Max<T>(this IReadOnlySeries<T> x)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        return TensorPrimitives.Max(x.AsReadOnlySpan());
    }

    /// <summary>Returns the smallest element.</summary>
    /// <remarks>
    /// The call goes to <see cref="TensorPrimitives"/>: a NaN element makes the result NaN. This member
    /// exists so that <c>series.Min()</c> does not bind to LINQ, which enumerates the series.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="x"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="x"/> is empty.</exception>
    public static T Min<T>(this IReadOnlySeries<T> x)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(x);
        return TensorPrimitives.Min(x.AsReadOnlySpan());
    }
}
