// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>Returns the sum divided by the number of values, keeping fractions even for integer inputs.</summary>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">An input overflows during conversion.</exception>
    public static double MeanAsDouble<T>(this ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        return Mean<T, double>(span);
    }

    /// <summary>
    /// Returns the sum divided by the number of values. An integer result drops the fractional part. Use
    /// <c>MeanAsDouble</c> to keep it.
    /// </summary>
    /// <param name="span">The values to calculate the mean of.</param>
    /// <typeparam name="T">The type of the elements.</typeparam>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static T Mean<T>(this ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        return Mean<T, T>(span);
    }

    /// <summary>Returns the arithmetic mean (sum divided by count) as a <typeparamref name="TResult"/>.</summary>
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
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static TResult Mean<T, TResult>(this ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        return Reduction.Mean<T, TResult>(span);
    }

    /// <summary>
    /// Gets the geometric mean <c>exp(mean(log(x)))</c> of a non-empty sequence.
    /// </summary>
    /// <remarks>
    /// For positive values this is the nth root of the product of n values. Use it for successive growth factors. A
    /// 20% gain followed by a 20% loss gives a factor of √(1.2 × 0.8) ≈ 0.98 per period.
    /// Averaging logarithms avoids forming the product. Very large or small values lose up to about three digits. For
    /// IEEE 754 types, finite nonnegative values that include zero give zero, and a negative value gives NaN.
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
    /// For positive values this is the nth root of the product of n values. Use it for successive growth factors. A
    /// 20% gain followed by a 20% loss gives a factor of √(1.2 × 0.8) ≈ 0.98 per period.
    /// A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed
    /// in <see cref="double"/>.
    /// Averaging logarithms avoids forming the product. Very large or small values lose up to about three digits.
    /// Finite nonnegative values that include zero give zero, and a negative value gives NaN.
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

    /// <summary>Gets the harmonic mean <c>n / Σ(1/xᵢ)</c> of a non-empty sequence.</summary>
    /// <remarks>
    /// This is the reciprocal of the average reciprocal. For equal distances traveled at 30 and 60 km/h, the average
    /// speed is 2 / (1/30 + 1/60) = 40 km/h. The slower leg takes twice as long.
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
    /// This is the reciprocal of the average reciprocal. For equal distances traveled at 30 and 60 km/h, the average
    /// speed is 2 / (1/30 + 1/60) = 40 km/h. The slower leg takes twice as long.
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
