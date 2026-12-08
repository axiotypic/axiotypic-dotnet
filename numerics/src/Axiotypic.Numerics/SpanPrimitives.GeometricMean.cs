// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the geometric mean of a non-empty sequence, computed as <c>exp(mean(log(x)))</c>
    /// for numerical stability.
    /// </summary>
    /// <remarks>
    /// For IEEE 754 types, finite nonnegative inputs that include zero produce zero.
    /// A negative input produces <c>NaN</c>, which propagates to the result.
    /// </remarks>
    public static T GeometricMean<T>(ReadOnlySpan<T> sequence)
        where T : struct, ILogarithmicFunctions<T>, IExponentialFunctions<T>
    {
        return GeometricMean<T, T>(sequence);
    }

    /// <summary>
    /// Gets the geometric mean of a non-empty sequence, accumulating into
    /// <typeparamref name="TResult"/>, computed as <c>exp(mean(log(x)))</c> for numerical
    /// stability.
    /// </summary>
    public static TResult GeometricMean<T, TResult>(ReadOnlySpan<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, ILogarithmicFunctions<TResult>, IExponentialFunctions<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(sequence);

        // https://en.wikipedia.org/wiki/Geometric_mean
        // Accumulate in log-space to avoid overflow for long sequences or large values.
        var sumLogs = TResult.AdditiveIdentity;
        for (var i = 0; i < sequence.Length; i++)
        {
            sumLogs += TResult.Log(TResult.CreateChecked(sequence[i]));
        }

        return TResult.Exp(sumLogs / TResult.CreateChecked(sequence.Length));
    }
}
