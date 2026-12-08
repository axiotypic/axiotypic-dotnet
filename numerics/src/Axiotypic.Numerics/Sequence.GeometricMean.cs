// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// LINQ-friendly numeric reductions over <see cref="IEnumerable{T}"/> sequences.
/// The corresponding span-based primitives live on <see cref="SpanPrimitives"/>.
/// </summary>
public static partial class Sequence
{
    /// <summary>Returns the geometric mean of a non-empty sequence using logarithmic accumulation.</summary>
    public static T GeometricMean<T>(IEnumerable<T> sequence)
        where T : struct, ILogarithmicFunctions<T>, IExponentialFunctions<T>
    {
        return GeometricMean<T, T>(sequence);
    }

    /// <summary>Returns <c>exp(mean(log(x)))</c>, accumulating into <typeparamref name="TResult"/>.</summary>
    /// <remarks>
    /// For IEEE 754 types, finite nonnegative inputs that include zero produce zero.
    /// A negative input produces NaN, which propagates to the result.
    /// </remarks>
    public static TResult GeometricMean<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, ILogarithmicFunctions<TResult>, IExponentialFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        var sumLogs = TResult.Zero;
        var count = 0L;
        foreach (var value in sequence)
        {
            sumLogs += TResult.Log(TResult.CreateChecked(value));
            count = checked(count + 1);
        }

        if (count == 0)
        {
            EmptySequenceException.Throw();
        }

        return TResult.Exp(sumLogs / TResult.CreateChecked(count));
    }
}
