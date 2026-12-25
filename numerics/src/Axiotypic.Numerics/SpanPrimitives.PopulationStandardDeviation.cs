// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the population standard deviation (square root of the population variance) of a
    /// sequence of at least one number.
    /// </summary>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static T PopulationStandardDeviation<T>(ReadOnlySpan<T> span)
        where T : struct, IRootFunctions<T>
    {
        return PopulationStandardDeviation<T, T>(span);
    }

    /// <summary>
    /// Gets the population standard deviation (square root of the population variance) of a
    /// sequence of at least one number, with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or
    /// <see cref="Decimal32"/> result is computed in <see cref="double"/>. It is accurate for values of any size,
    /// including those whose variance would overflow or vanish.
    /// The squared deviations of <see cref="double"/> values are added in the same order as their mean.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult PopulationStandardDeviation<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        return NumericsNumberHelper.IsStatisticComputedInDouble<TResult>()
            ? TResult.CreateChecked(SampleVariance.Create(span, span.Length).GetStandardDeviation())
            : TResult.Sqrt(PopulationVariance<T, TResult>(span));
    }
}
