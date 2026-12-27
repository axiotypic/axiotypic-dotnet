// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>Returns the population variance as a <see cref="double"/>, dividing by <c>n</c>.</summary>
    /// <param name="span">The numbers.</param>
    /// <param name="mean">The center for the squared deviations. Omit it to compute the mean in
    /// <see cref="double"/>. A supplied fraction is kept even for integer inputs.</param>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double PopulationVarianceAsDouble<T>(ReadOnlySpan<T> span, double? mean = null)
        where T : struct, INumberBase<T>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        return SampleVariance.CreateWithDoubleMean(span, span.Length, mean).GetVariance();
    }

    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a sequence of at least one number.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="span">The sequence of elements to use for the calculation.</param>
    /// <param name="mean">An optional precomputed arithmetic mean. When supplied, the
    /// first pass over <paramref name="span"/> is skipped and the supplied value is
    /// used as the center of the squared deviations.</param>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static T PopulationVariance<T>(ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return PopulationVariance<T, T>(span, mean);
    }

    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a sequence of at least one number,
    /// with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or
    /// <see cref="Decimal32"/> result, with or without NA, is computed in <see cref="double"/>. Small differences
    /// between large values are kept even with a supplied mean.
    /// The squared deviations of <see cref="double"/> values are added in the same order as their mean.
    /// </remarks>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult PopulationVariance<T, TResult>(ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        return GetVariance<T, TResult>(span, mean, span.Length);
    }
}
