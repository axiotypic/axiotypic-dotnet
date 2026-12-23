// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>
    /// Returns the population variance of <paramref name="sequence"/>. A supplied <paramref name="mean"/> is the center
    /// of the squared deviations, and saves the pass that computes it.
    /// </summary>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static T PopulationVariance<T>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return PopulationVariance<T, T>(sequence, mean);
    }

    /// <summary>
    /// Returns the population variance of <paramref name="sequence"/> using <typeparamref name="TResult"/>
    /// for accumulation and the result.
    /// </summary>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    public static TResult PopulationVariance<T, TResult>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        return SpanPrimitives.PopulationVariance<T, TResult>(AsSpanOrCopy(sequence), mean);
    }
}
