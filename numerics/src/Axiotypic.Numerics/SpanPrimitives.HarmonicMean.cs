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
    /// Gets the harmonic mean of a non-empty sequence, accumulating into
    /// <typeparamref name="TResult"/>: <c>n / Σ(1/xᵢ)</c>.
    /// </summary>
    /// <remarks>
    /// IEEE 754 reciprocals of zero produce <c>±∞</c>; a single infinity in the
    /// reciprocal sum yields zero. Decimal division by zero throws
    /// <see cref="DivideByZeroException"/>.
    /// </remarks>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult HarmonicMean<T, TResult>(ReadOnlySpan<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(sequence);

        // https://en.wikipedia.org/wiki/Harmonic_mean
        var reciprocalSum = TResult.AdditiveIdentity;
        for (var i = 0; i < sequence.Length; i++)
        {
            reciprocalSum += TResult.One / NumericsNumberHelper.ConvertInputChecked<T, TResult>(sequence[i]);
        }

        return TResult.CreateChecked(sequence.Length) / reciprocalSum;
    }
}
