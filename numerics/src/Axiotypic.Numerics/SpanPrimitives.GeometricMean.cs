// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    /// Gets the geometric mean <c>exp(mean(log(x)))</c> of a non-empty sequence.
    /// </summary>
    /// <remarks>
    /// A <see cref="Half"/>, <see cref="BFloat16"/> or <see cref="float"/> result is computed in
    /// <see cref="double"/>.
    /// </remarks>
    public static TResult GeometricMean<T, TResult>(ReadOnlySpan<T> sequence)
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
}
