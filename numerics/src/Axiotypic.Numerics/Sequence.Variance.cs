// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>
    /// Returns the sample variance of <paramref name="sequence"/>. When
    /// <paramref name="mean"/> is supplied the centring pass is skipped.
    /// </summary>
    public static T Variance<T>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if (sequence.TryGetSpan(out var span))
        {
            return SpanPrimitives.Variance(span, mean);
        }

        return SpanPrimitives.Variance([.. sequence], mean);
    }

    /// <summary>Returns the sample variance using <typeparamref name="TResult"/> for accumulation.</summary>
    public static TResult Variance<T, TResult>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (sequence.TryGetSpan(out var span))
        {
            return SpanPrimitives.Variance<T, TResult>(span, mean);
        }
        return SpanPrimitives.Variance<T, TResult>([.. sequence], mean);
    }
}
