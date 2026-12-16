// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>
    /// Returns the population variance of <paramref name="sequence"/>. When
    /// <paramref name="mean"/> is supplied the centring pass is skipped.
    /// </summary>
    public static T PopulationVariance<T>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if (sequence.TryGetSpan(out var span))
        {
            return SpanPrimitives.PopulationVariance(span, mean);
        }

        return SpanPrimitives.PopulationVariance<T>([.. sequence], mean);
    }

    /// <summary>
    /// Returns the population variance of <paramref name="sequence"/> using <typeparamref name="TResult"/>
    /// for accumulation and the result.
    /// </summary>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult PopulationVariance<T, TResult>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if (sequence.TryGetSpan(out var span))
        {
            return SpanPrimitives.PopulationVariance<T, TResult>(span, mean);
        }

        return SpanPrimitives.PopulationVariance<T, TResult>([.. sequence], mean);
    }
}
