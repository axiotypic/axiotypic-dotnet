// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// sequence of at least two numbers.
    /// </summary>
    public static T StandardDeviation<T>(ReadOnlySpan<T> span)
        where T : struct, IRootFunctions<T>
    {
        return StandardDeviation<T, T>(span);
    }

    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// sequence of at least two numbers, accumulating into <typeparamref name="TResult"/>.
    /// </summary>
    public static TResult StandardDeviation<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        return TResult.Sqrt(Variance<T, TResult>(span));
    }
}
