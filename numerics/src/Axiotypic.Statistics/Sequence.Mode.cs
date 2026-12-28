// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Sequence
{
    /// <summary>Returns the most frequent value; ties use the first value to reach the peak frequency.</summary>
    /// <remarks>
    /// If any value is missing, the mode is missing too, and the result is that NaN or NA value.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static T Mode<T>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
    {
        return Mode<T, T>(sequence);
    }

    /// <summary>Returns the mode, converted to <typeparamref name="TResult"/> with overflow checking.</summary>
    /// <remarks>
    /// If any value is missing, the mode is missing too, and the result is NaN or NA in
    /// <typeparamref name="TResult"/>. Otherwise the mode is chosen before it is converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">The mode is outside the range of <typeparamref name="TResult"/>, or a
    /// value is missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult Mode<T, TResult>(IEnumerable<T> sequence)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (sequence.TryGetSpan(out var span))
        {
            return Stats.Mode<T, TResult>(span);
        }

        var counter = new ModeCounter<T>(0);
        foreach (var value in sequence)
        {
            if (T.IsNaN(value))
            {
                return NumericsNumberHelper.ConvertInputChecked<T, TResult>(value);
            }

            counter.Add(value);
        }

        if (counter.IsEmpty)
        {
            EmptySequenceException.Throw();
        }

        return TResult.CreateChecked(counter.Mode);
    }
}
