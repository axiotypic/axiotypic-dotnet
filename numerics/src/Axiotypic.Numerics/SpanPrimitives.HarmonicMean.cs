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
    /// IEEE 754 reciprocals of zero produce <c>±∞</c>; a single infinity in the
    /// reciprocal sum yields zero. Decimal division by zero throws
    /// <see cref="DivideByZeroException"/>.
    /// </remarks>
    public static T HarmonicMean<T>(ReadOnlySpan<T> sequence)
        where T : struct, IFloatingPoint<T>
    {
        return HarmonicMean<T, T>(sequence);
    }

    /// <summary>
    /// Gets the harmonic mean <c>n / Σ(1/xᵢ)</c> of a non-empty sequence.
    /// </summary>
    /// <remarks>
    /// A <see cref="Half"/>, <see cref="BFloat16"/> or <see cref="float"/> result is computed in
    /// <see cref="double"/>. IEEE 754 reciprocals of zero produce <c>±∞</c>; a single infinity in the reciprocal sum
    /// yields zero. Decimal division by zero throws <see cref="DivideByZeroException"/>.
    /// </remarks>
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
