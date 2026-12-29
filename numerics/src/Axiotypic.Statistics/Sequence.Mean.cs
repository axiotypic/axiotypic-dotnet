// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>Returns the sum divided by the number of values, keeping fractions even for integer inputs.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double MeanAsDouble<T>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
    {
        return Mean<T, double>(sequence);
    }

    /// <summary>
    /// Returns the sum divided by the number of values. An integer result drops the fractional part. Use
    /// <c>MeanAsDouble</c> to keep it.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="sequence">The sequence of elements to use for the calculation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static T Mean<T>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
    {
        return Mean<T, T>(sequence);
    }

    /// <summary>Returns the arithmetic mean (sum divided by count) as a <typeparamref name="TResult"/>.</summary>
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/>, <see cref="Half"/>, <see cref="BFloat16"/> or
    /// <see cref="Decimal32"/> result, with or without NA, is computed in <see cref="double"/>. If every value is
    /// finite in <see cref="double"/>, so is the mean there, even when the sum is not. For a <see cref="Decimal32"/>
    /// result, decimals and integers of up to 64 bits that a <see cref="double"/> would round are added in
    /// <see cref="Decimal128"/> instead.
    /// Eight or more <see cref="double"/> values, with or without NA, are added in eight interleaved running sums,
    /// which give the same result on every processor and for a span, series or sequence. Fewer values, and other
    /// element types, are added from left to right.
    /// </remarks>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <see langword="null"/>.</exception>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static TResult Mean<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if (sequence.TryGetSpan(out var span))
        {
            return Stats.Mean<T, TResult>(span);
        }

        if (NumericsNumberHelper.IsMeanComputedInDecimal128<T, TResult>())
        {
            return TResult.CreateChecked(Mean<T, Decimal128>(sequence));
        }

        if (NumericsNumberHelper.IsStatisticComputedInDouble<TResult>())
        {
            // Doubles add in the order a span of them uses, so both give the same mean.
            if (typeof(T) == typeof(double) || typeof(T) == typeof(NaFloat<double>))
            {
                var result = MeanAccumulator.Mean(sequence, out var count);

                if (count == 0)
                {
                    EmptySequenceException.Throw();
                }

                return TResult.CreateChecked(result);
            }

            var mean = new MeanAccumulator();

            foreach (var item in sequence)
            {
                mean.Add(NumericsNumberHelper.ConvertInputChecked<T, double>(item));
            }

            if (mean.Count == 0)
            {
                EmptySequenceException.Throw();
            }

            return TResult.CreateChecked(mean.GetMean());
        }

        var sum = SumChecked<T, TResult>(sequence, out var size);

        if (size == 0)
        {
            EmptySequenceException.Throw();
        }

        return sum / TResult.CreateChecked(size);
    }
}
