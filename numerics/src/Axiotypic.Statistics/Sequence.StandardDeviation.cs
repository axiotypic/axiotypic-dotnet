// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>Returns the sample standard deviation of a sequence of at least two values.</summary>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    public static T StandardDeviation<T>(IEnumerable<T> sequence)
        where T : struct, IRootFunctions<T>
    {
        return StandardDeviation<T, T>(sequence);
    }

    /// <summary>Returns the square root of sample variance, using <typeparamref name="TResult"/>.</summary>
    /// <exception cref="NumericsArgumentException">There are fewer than two values.</exception>
    public static TResult StandardDeviation<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        return Stats.StandardDeviation<T, TResult>(AsSpanOrCopy(sequence));
    }
}
