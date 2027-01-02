// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>Returns the population variance as a <see cref="double"/>, dividing by <c>n</c>.</summary>
    /// <param name="sequence">The numbers.</param>
    /// <param name="mean">The center for the squared deviations. Omit it to compute the mean in
    /// <see cref="double"/>. A supplied fraction is kept even for integer inputs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double PopulationVarianceAsDouble<T>(IEnumerable<T> sequence, double? mean = null)
        where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        return Stats.PopulationVarianceAsDouble(AsSpanOrCopy(sequence), mean);
    }

    /// <summary>
    /// Returns the population variance of <paramref name="sequence"/>. A supplied <paramref name="mean"/> is the center
    /// of the squared deviations, and saves the pass that computes it.
    /// </summary>
    /// <remarks>
    /// For n values the divisor is <c>n</c>. Use <c>PopulationVarianceAsDouble</c> for integer data to keep fractions.
    /// For <see cref="Complex"/> values this adds the squares of the deviations, not of their absolute values. For the
    /// average squared distance from the mean, use <c>PopulationComplexVariance</c> in <see cref="Stats"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static T PopulationVariance<T>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return PopulationVariance<T, T>(sequence, mean);
    }

    /// <summary>
    /// Returns the population variance as a <typeparamref name="TResult"/>. The sum of squared deviations from the
    /// mean is divided by <c>n</c> for n values.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    public static TResult PopulationVariance<T, TResult>(IEnumerable<T> sequence, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        return Stats.PopulationVariance<T, TResult>(AsSpanOrCopy(sequence), mean);
    }
}
