// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>Returns the sample standard deviation of a sequence of at least two values.</summary>
    public static T StandardDeviation<T>(IEnumerable<T> sequence)
        where T : struct, IRootFunctions<T>
    {
        return StandardDeviation<T, T>(sequence);
    }

    /// <summary>Returns the square root of sample variance, using <typeparamref name="TResult"/>.</summary>
    public static TResult StandardDeviation<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (sequence.TryGetSpan(out var span))
        {
            return SpanPrimitives.StandardDeviation<T, TResult>(span);
        }

        return SpanPrimitives.StandardDeviation<T, TResult>([.. sequence]);
    }
}
