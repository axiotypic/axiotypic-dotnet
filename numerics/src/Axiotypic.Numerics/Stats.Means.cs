// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Stats
{
    /// <summary>Returns the arithmetic mean as a <see cref="double"/>.</summary>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double MeanAsDouble<T>(this ReadOnlySpan<T> span)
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
    public static T Mean<T>(this ReadOnlySpan<T> span)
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
    public static TResult Mean<T, TResult>(this ReadOnlySpan<T> span)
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

    /// <summary>
    /// Gets the geometric mean <c>exp(mean(log(x)))</c> of a non-empty sequence.
    /// </summary>
    /// <remarks>
    /// The logarithms keep the product in range. Very large or small values lose up to about three digits. For IEEE 754
    /// types, finite nonnegative values that include zero give zero, and a negative value gives NaN.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static T GeometricMean<T>(this ReadOnlySpan<T> sequence)
        where T : struct, ILogarithmicFunctions<T>, IExponentialFunctions<T>
    {
        return GeometricMean<T, T>(sequence);
    }

    /// <summary>
    /// Gets the geometric mean <c>exp(mean(log(x)))</c> of a non-empty sequence.
    /// </summary>
    /// <remarks>
    /// A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed
    /// in <see cref="double"/>.
    /// The logarithms keep the product in range. Very large or small values lose up to about three digits. Finite
    /// nonnegative values that include zero give zero, and a negative value gives NaN.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult GeometricMean<T, TResult>(this ReadOnlySpan<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, ILogarithmicFunctions<TResult>, IExponentialFunctions<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(sequence);

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(GeometricMean<T, double>(sequence));
        }

        var accumulator = new GeometricMeanAccumulator<TResult>();
        foreach (var value in sequence)
        {
            accumulator.Add(TResult.CreateChecked(value));
        }

        return accumulator.GetMean(sequence.Length);
    }

    /// <summary>
    /// Gets the harmonic mean of a non-empty sequence: <c>n / Σ(1/xᵢ)</c>.
    /// </summary>
    /// <remarks>
    /// For an IEEE 754 type, a zero gives a mean of zero, and zeros of both signs give NaN.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="DivideByZeroException"><typeparamref name="T"/> is <see cref="decimal"/>, and a value or the
    /// sum of the reciprocals is zero.</exception>
    public static T HarmonicMean<T>(this ReadOnlySpan<T> sequence)
        where T : struct, IFloatingPoint<T>
    {
        return HarmonicMean<T, T>(sequence);
    }

    /// <summary>
    /// Gets the harmonic mean <c>n / Σ(1/xᵢ)</c> of a non-empty sequence.
    /// </summary>
    /// <remarks>
    /// A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed
    /// in <see cref="double"/>. For an IEEE 754 result, a zero gives a mean of zero, and zeros of both signs give NaN.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="DivideByZeroException"><typeparamref name="TResult"/> is <see cref="decimal"/>, and a value or
    /// the sum of the reciprocals is zero.</exception>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult HarmonicMean<T, TResult>(this ReadOnlySpan<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(sequence);

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(HarmonicMean<T, double>(sequence));
        }

        var accumulator = new HarmonicMeanAccumulator<TResult>();
        foreach (var value in sequence)
        {
            accumulator.Add(NumericsNumberHelper.ConvertInputChecked<T, TResult>(value));
        }

        return accumulator.GetMean(sequence.Length);
    }
}
