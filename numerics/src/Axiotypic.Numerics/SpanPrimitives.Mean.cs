// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>Returns the arithmetic mean as a <see cref="double"/>.</summary>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double MeanAsDouble<T>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        return Mean<T, double>(span);
    }

    /// <summary>
    /// Calculates the sample arithmetic mean of a sequence. If the sequence is empty,
    /// an <see cref="EmptySequenceException"/> is thrown.
    /// </summary>
    /// <param name="span">The values to calculate the mean of.</param>
    /// <typeparam name="T">The type of the elements.</typeparam>
    public static T Mean<T>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        return Mean<T, T>(span);
    }

    /// <summary>
    /// Calculates the sample arithmetic mean of a sequence. If the sequence is empty,
    /// an <see cref="EmptySequenceException"/> is thrown.
    /// </summary>
    /// <param name="span">The values to calculate the mean of.</param>
    /// <typeparam name="T">The type of the elements.</typeparam>
    /// <typeparam name="TResult">The type of the result.</typeparam>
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
    public static TResult Mean<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        if (NumericsNumberHelper.IsMeanComputedInDecimal128<T, TResult>())
        {
            return TResult.CreateChecked(Mean<T, Decimal128>(span));
        }

        if (NumericsNumberHelper.IsStatisticComputedInDouble<TResult>())
        {
            return TResult.CreateChecked(FloatingReduction.Apply<T, double, FloatingMean>(span, default));
        }

        var sum = SumChecked<T, TResult>(span);
        return sum / TResult.CreateChecked(span.Length);
    }

    private readonly struct FloatingMean : FloatingReduction.IOperation<double>
    {
        public double Missing => double.NaN;

        public double Invoke<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T>
        {
            if (TrySumInt32Exactly(values, out var sum))
            {
                return sum / values.Length;
            }

            if (typeof(T) == typeof(double))
            {
                return MeanAccumulator.Mean(SpanViews.As<T, double>(values));
            }

            var mean = new MeanAccumulator();

            foreach (var item in values)
            {
                if (NumericsNumberHelper.IsKnownFloatingPointIeee754Type<T>() && T.IsNaN(item))
                {
                    return double.NaN;
                }

                mean.Add(NumericsNumberHelper.ConvertInputChecked<T, double>(item));
            }

            return mean.GetMean();
        }
    }
}
