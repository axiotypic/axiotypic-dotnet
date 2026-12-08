// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>Returns the harmonic mean of a non-empty sequence.</summary>
    public static T HarmonicMean<T>(IEnumerable<T> sequence)
        where T : struct, IFloatingPoint<T>
    {
        return HarmonicMean<T, T>(sequence);
    }

    /// <summary>Returns <c>n / sum(1/x)</c>, accumulating into <typeparamref name="TResult"/>.</summary>
    /// <remarks>IEEE zero reciprocals produce infinity; decimal division by zero throws.</remarks>
    public static TResult HarmonicMean<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        var reciprocals = TResult.Zero;
        var count = 0L;
        foreach (var value in sequence)
        {
            reciprocals += TResult.One / TResult.CreateChecked(value);
            count = checked(count + 1);
        }

        if (count == 0)
        {
            EmptySequenceException.Throw();
        }

        return TResult.CreateChecked(count) / reciprocals;
    }
}
