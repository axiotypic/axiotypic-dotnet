// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>Returns the sample variance as a <see cref="double"/>, dividing by <c>n - 1</c>.</summary>
    /// <param name="sequence">The numbers.</param>
    /// <param name="mean">The center for the squared deviations. Omit it to compute the mean in
    /// <see cref="double"/>. A supplied fraction is kept even for integer inputs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double VarianceAsDouble<T>(IEnumerable<T> sequence, double? mean = null)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        return Stats.VarianceAsDouble(AsSpanOrCopy(sequence), mean);
    }

    /// <summary>
    /// Returns the sample variance of <paramref name="sequence"/>. A supplied <paramref name="mean"/> is the center
    /// of the squared deviations, and saves the pass that computes it.
    /// </summary>
    /// <remarks>
    /// For n values the divisor is <c>n - 1</c>. Use <c>VarianceAsDouble</c> for integer data to keep fractions.
    /// For <see cref="Complex"/> values this adds the squares of the deviations, not of their absolute values. For the
    /// average squared distance from the mean, use <c>ComplexVariance</c> in <see cref="Stats"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    public static T Variance<T>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return Variance<T, T>(sequence, mean);
    }

    /// <summary>
    /// Returns the sample variance as a <typeparamref name="TResult"/>. The sum of squared deviations from the mean is
    /// divided by <c>n - 1</c> for n values.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    public static TResult Variance<T, TResult>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        return Stats.Variance<T, TResult>(AsSpanOrCopy(sequence), mean);
    }

    // The variances and standard deviations read their input twice, so they copy a source that has no span.
    private static ReadOnlySpan<T> AsSpanOrCopy<T>(IEnumerable<T> sequence)
        where T : struct, IEquatable<T>
        => sequence.TryGetSpan(out var span) ? span : sequence.ToArray();
}
