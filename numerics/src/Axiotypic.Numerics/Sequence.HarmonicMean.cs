// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult HarmonicMean<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, IFloatingPoint<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        var reciprocals = TResult.Zero;
        var count = 0L;
        foreach (var value in sequence)
        {
            reciprocals += TResult.One / NumericsNumberHelper.ConvertInputChecked<T, TResult>(value);
            count = checked(count + 1);
        }

        if (count == 0)
        {
            EmptySequenceException.Throw();
        }

        return TResult.CreateChecked(count) / reciprocals;
    }
}
