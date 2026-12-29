// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>Returns the harmonic mean, the reciprocal of the average of the reciprocals.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="DivideByZeroException">The result type is <see cref="decimal"/> and a value or the sum
    /// of the reciprocals is zero.</exception>
    public static T HarmonicMean<T>(IEnumerable<T> sequence)
        where T : struct, IFloatingPoint<T>
    {
        return HarmonicMean<T, T>(sequence);
    }

    /// <summary>Returns <c>n / sum(1/x)</c>, converted to <typeparamref name="TResult"/>.</summary>
    /// <remarks>
    /// A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed
    /// in <see cref="double"/>. IEEE reciprocals of zero produce infinity. Decimal division by zero throws.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    /// <exception cref="DivideByZeroException">The result type is <see cref="decimal"/> and a value or the sum
    /// of the reciprocals is zero.</exception>
    public static TResult HarmonicMean<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (sequence.TryGetSpan(out var span))
        {
            return Stats.HarmonicMean<T, TResult>(span);
        }

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(HarmonicMean<T, double>(sequence));
        }

        var accumulator = new HarmonicMeanAccumulator<TResult>();
        var count = 0L;
        foreach (var value in sequence)
        {
            accumulator.Add(NumericsNumberHelper.ConvertInputChecked<T, TResult>(value));
            count = checked(count + 1);
        }

        if (count == 0)
        {
            EmptySequenceException.Throw();
        }

        return accumulator.GetMean(count);
    }
}
