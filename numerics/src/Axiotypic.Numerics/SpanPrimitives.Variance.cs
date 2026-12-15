// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Gets the sample variance of a sequence of at least two numbers.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="span">The sequence of elements to use for the calculation.</param>
    /// <param name="mean">An optional precomputed arithmetic mean. When supplied, the
    /// first pass over <paramref name="span"/> is skipped and the supplied value is
    /// used as the centre of the squared deviations.</param>
    public static T Variance<T>(ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
    {
        return Variance<T, T>(span, mean);
    }

    /// <summary>
    /// Gets the sample variance of a sequence of at least two numbers, accumulating
    /// into <typeparamref name="TResult"/>.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <typeparam name="TResult">The type used for accumulation and the returned result.</typeparam>
    /// <param name="span">The sequence of elements to use for the calculation.</param>
    /// <param name="mean">An optional precomputed arithmetic mean. When supplied, the
    /// first pass over <paramref name="span"/> is skipped and the supplied value is
    /// used as the centre of the squared deviations.</param>
    /// <exception cref="OverflowException">A value is outside the range of <typeparamref name="TResult"/>, or is
    /// missing and <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult Variance<T, TResult>(ReadOnlySpan<T> span, T? mean = default)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        if (span.Length < 2)
        {
            NumericsArgumentException.Throw();
        }

        TResult meanResult;

        if (mean.HasValue)
        {
            meanResult = NumericsNumberHelper.ConvertInputChecked<T, TResult>(mean.Value);
        }
        else
        {
            var sum = TResult.AdditiveIdentity;
            for (var i = 0; i < span.Length; i++)
            {
                sum += NumericsNumberHelper.ConvertInputChecked<T, TResult>(span[i]);
            }
            meanResult = sum / TResult.CreateChecked(span.Length);
        }

        var sumSquaredDeviations = TResult.AdditiveIdentity;
        for (var i = 0; i < span.Length; i++)
        {
            var diff = NumericsNumberHelper.ConvertInputChecked<T, TResult>(span[i]) - meanResult;
            sumSquaredDeviations += diff * diff;
        }

        return sumSquaredDeviations / TResult.CreateChecked(span.Length - 1);
    }
}
