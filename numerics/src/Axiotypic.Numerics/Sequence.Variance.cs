// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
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
