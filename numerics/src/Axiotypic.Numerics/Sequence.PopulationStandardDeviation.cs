// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>Returns the population standard deviation of a non-empty sequence.</summary>
    public static T PopulationStandardDeviation<T>(IEnumerable<T> sequence)
        where T : struct, IRootFunctions<T>
    {
        return PopulationStandardDeviation<T, T>(sequence);
    }

    /// <summary>Returns the square root of population variance, using <typeparamref name="TResult"/>.</summary>
    public static TResult PopulationStandardDeviation<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IRootFunctions<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (sequence.TryGetSpan(out var span))
        {
            return SpanPrimitives.PopulationStandardDeviation<T, TResult>(span);
        }

        return SpanPrimitives.PopulationStandardDeviation<T, TResult>([.. sequence]);
    }
}
