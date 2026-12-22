// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>
    /// Returns the sample variance of <paramref name="sequence"/>. When
    /// <paramref name="mean"/> is supplied the centering pass is skipped.
    /// </summary>
    public static T Variance<T>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return Variance<T, T>(sequence, mean);
    }

    /// <summary>Returns the sample variance using <typeparamref name="TResult"/> for accumulation.</summary>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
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
