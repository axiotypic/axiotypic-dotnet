// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the most frequent value (the mode) of a non-empty sequence. Ties are broken
    /// by returning the first value to reach the peak frequency as the input is scanned
    /// left to right.
    /// </summary>
    /// <remarks>
    /// If any value is missing, the mode is missing too, and the result is that NaN or NA value.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    public static T Mode<T>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        return Mode<T, T>(span);
    }

    /// <summary>
    /// Gets the most frequent value (the mode) of a non-empty sequence, projected to
    /// <typeparamref name="TResult"/>.
    /// </summary>
    /// <remarks>
    /// If any value is missing, the mode is missing too, and the result is NaN or NA in
    /// <typeparamref name="TResult"/>. Otherwise the mode is chosen before it is converted.
    /// </remarks>
    /// <exception cref="EmptySequenceException">The input is empty.</exception>
    /// <exception cref="OverflowException">The mode is outside the range of <typeparamref name="TResult"/>, or a
    /// value is missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult Mode<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        var counts = new Dictionary<T, int>(Math.Min(span.Length, 1024));
        var mode = span[0];
        var modeCount = 0;

        for (var i = 0; i < span.Length; i++)
        {
            var value = span[i];

            if (T.IsNaN(value))
            {
                return NumericsNumberHelper.ConvertInputChecked<T, TResult>(value);
            }

            var count = ++CollectionsMarshal.GetValueRefOrAddDefault(counts, value, out _);

            if (count > modeCount)
            {
                modeCount = count;
                mode = value;
            }
        }

        return TResult.CreateChecked(mode);
    }
}
