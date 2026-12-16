// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class Sequence
{
    /// <summary>
    /// Return the sample arithmetic mean of a sequence. If the sequence is empty, an
    /// <see cref="EmptySequenceException"/> is thrown.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="sequence">The sequence of elements to use for the calculation.</param>
    public static T Mean<T>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
    {
        return Mean<T, T>(sequence);
    }

    /// <summary>
    /// Returns the sample arithmetic mean of <paramref name="sequence"/>,
    /// accumulated in a <typeparamref name="TResult"/> value. Throws
    /// <see cref="EmptySequenceException"/> when the sequence is empty.
    /// </summary>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult Mean<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        // TODO: consider accumulating method to avoid TResult overflow
        var sum = SumChecked<T, TResult>(sequence, out var size);

        if (size == 0)
        {
            EmptySequenceException.Throw();
        }

        return sum / TResult.CreateChecked(size);
    }
}
