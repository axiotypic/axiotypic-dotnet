// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// Computes statistics from an <see cref="IEnumerable{T}"/>, such as a list or the result of a LINQ query. Use
/// <see cref="Stats"/> for arrays and spans.
/// </summary>
/// <remarks>
/// Variance and standard deviation can require several passes over the values. If the source cannot supply a span,
/// these methods copy it into an array so they only enumerate the source once.
/// </remarks>
public static partial class Sequence
{
    /// <summary>Returns the geometric mean. For n positive values, this is the nth root of their product.</summary>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static T GeometricMean<T>(IEnumerable<T> sequence)
        where T : struct, ILogarithmicFunctions<T>, IExponentialFunctions<T>
    {
        return GeometricMean<T, T>(sequence);
    }

    /// <summary>Returns <c>exp(mean(log(x)))</c>, converted to <typeparamref name="TResult"/>.</summary>
    /// <remarks>
    /// A <see cref="Half"/>, <see cref="BFloat16"/>, <see cref="float"/> or <see cref="Decimal32"/> result is computed
    /// in <see cref="double"/>. For IEEE 754 types, finite nonnegative inputs that include zero produce zero. A
    /// negative input produces NaN, which propagates to the result.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult GeometricMean<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, ILogarithmicFunctions<TResult>, IExponentialFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (sequence.TryGetSpan(out var span))
        {
            return Stats.GeometricMean<T, TResult>(span);
        }

        if (NumericsNumberHelper.IsNarrowerThanDouble<TResult>())
        {
            return TResult.CreateChecked(GeometricMean<T, double>(sequence));
        }

        var accumulator = new GeometricMeanAccumulator<TResult>();
        var count = 0L;
        foreach (var value in sequence)
        {
            accumulator.Add(TResult.CreateChecked(value));
            count = checked(count + 1);
        }

        if (count == 0)
        {
            EmptySequenceException.Throw();
        }

        return accumulator.GetMean(count);
    }
}
