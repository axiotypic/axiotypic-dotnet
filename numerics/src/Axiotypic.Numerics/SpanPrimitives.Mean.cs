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
    /// <remarks>
    /// A <see cref="double"/>, <see cref="float"/> or <see cref="Half"/> result, with or without NA, is computed in
    /// <see cref="double"/>. The mean of finite values is finite, even when their sum is not.
    /// </remarks>
    /// <exception cref="OverflowException">An input or intermediate result overflows <typeparamref name="TResult"/>,
    /// or the result type cannot represent a missing input.</exception>
    public static TResult Mean<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        if (NumericsNumberHelper.IsComputedInDouble<TResult>())
        {
            var mean = new MeanAccumulator();

            foreach (var item in span)
            {
                mean.Add(NumericsNumberHelper.ConvertInputChecked<T, double>(item));
            }

            return TResult.CreateChecked(mean.GetMean());
        }

        var sum = SumChecked<T, TResult>(span);
        return sum / TResult.CreateChecked(span.Length);
    }
}
