// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>Returns the population standard deviation of a non-empty sequence.</summary>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static T PopulationStandardDeviation<T>(IEnumerable<T> sequence)
        where T : struct, IRootFunctions<T>
    {
        return PopulationStandardDeviation<T, T>(sequence);
    }

    /// <summary>Returns the square root of population variance, using <typeparamref name="TResult"/>.</summary>
    /// <exception cref="EmptySequenceException">The sequence is empty.</exception>
    public static TResult PopulationStandardDeviation<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        return Stats.PopulationStandardDeviation<T, TResult>(AsSpanOrCopy(sequence));
    }
}
