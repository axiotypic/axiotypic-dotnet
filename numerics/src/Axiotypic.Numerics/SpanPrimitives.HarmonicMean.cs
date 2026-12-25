// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the harmonic mean of a non-empty sequence: <c>n / Σ(1/xᵢ)</c>.
    /// </summary>
    /// <remarks>
    /// For an IEEE 754 type, a zero gives a mean of zero, and zeros of both signs give NaN.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    /// <exception cref="DivideByZeroException"><typeparamref name="T"/> is <see cref="decimal"/>, and a value or the
    /// sum of the reciprocals is zero.</exception>
    public static T HarmonicMean<T>(ReadOnlySpan<T> sequence)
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
    public static TResult HarmonicMean<T, TResult>(ReadOnlySpan<T> sequence)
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
