// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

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
    public static TResult HarmonicMean<T, TResult>(ReadOnlySpan<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(sequence);

        // https://en.wikipedia.org/wiki/Harmonic_mean
        var reciprocalSum = TResult.AdditiveIdentity;
        for (var i = 0; i < sequence.Length; i++)
        {
            reciprocalSum += TResult.One / TResult.CreateChecked(sequence[i]);
        }

        return TResult.CreateChecked(sequence.Length) / reciprocalSum;
    }
}
