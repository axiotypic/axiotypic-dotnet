// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a sequence of at least one number.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="span">The sequence of elements to use for the calculation.</param>
    /// <param name="mean">An optional precomputed arithmetic mean. When supplied, the
    /// first pass over <paramref name="span"/> is skipped and the supplied value is
    /// used as the centre of the squared deviations.</param>
    public static T PopulationVariance<T>(ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return PopulationVariance<T, T>(span, mean);
    }

    /// <summary>
    /// Gets the population variance (divided by <c>n</c>) of a sequence of at least one number,
    /// accumulating into <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/> or <see cref="Half"/> result, with or without NA, is computed in
    /// <see cref="double"/>. Unless a mean is supplied, small differences between large values are kept.
    /// </remarks>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    public static TResult PopulationVariance<T, TResult>(ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        if (mean is null && NumericsNumberHelper.IsComputedInDouble<TResult>())
        {
            return TResult.CreateChecked(SampleVariance.Create(span, span.Length).GetVariance());
        }

        return SumSquaredDeviations<T, TResult>(span, mean) / TResult.CreateChecked(span.Length);
    }
}
