// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// sequence of at least two numbers.
    /// </summary>
    /// <exception cref="NumericsArgumentException">The sequence has fewer than two values.</exception>
    public static T StandardDeviation<T>(ReadOnlySpan<T> span)
        where T : struct, IRootFunctions<T>
    {
        return StandardDeviation<T, T>(span);
    }

    /// <summary>
    /// Gets the sample standard deviation (square root of the sample variance) of a
    /// sequence of at least two numbers, with a result of type <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or
    /// <see cref="Decimal32"/> result is computed in <see cref="double"/>. It is accurate for values of any size,
    /// including those whose variance would overflow or vanish.
    /// The squared deviations of <see cref="double"/> values are added in the same order as their mean.
    /// </remarks>
    /// <exception cref="NumericsArgumentException">The sequence has fewer than two values.</exception>
    public static TResult StandardDeviation<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        if (span.Length < 2)
        {
            NumericsArgumentException.Throw("A sample standard deviation needs at least two values.");
        }

        return NumericsNumberHelper.IsStatisticComputedInDouble<TResult>()
            ? TResult.CreateChecked(SampleVariance.Create(span, span.Length - 1).GetStandardDeviation())
            : TResult.Sqrt(Variance<T, TResult>(span));
    }
}
