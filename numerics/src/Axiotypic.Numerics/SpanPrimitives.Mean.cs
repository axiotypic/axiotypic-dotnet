// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Calculates the sample arithmetic mean of a sequence. If the sequence is empty,
    /// an <see cref="EmptySequenceException"/> is thrown.
    /// </summary>
    /// <param name="span">The values to calculate the mean of.</param>
    /// <typeparam name="T">The type of the elements.</typeparam>
    public static T Mean<T>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        return Mean<T, T>(span);
    }

    /// <summary>
    /// Calculates the sample arithmetic mean of a sequence. If the sequence is empty,
    /// an <see cref="EmptySequenceException"/> is thrown.
    /// </summary>
    /// <param name="span">The values to calculate the mean of.</param>
    /// <typeparam name="T">The type of the elements.</typeparam>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult Mean<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);
        var sum = SumChecked<T, TResult>(span);
        return sum / TResult.CreateChecked(span.Length);
    }
}
