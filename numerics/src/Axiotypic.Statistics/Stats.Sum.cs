// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public static partial class Stats
{
    /// <summary>
    /// Gets the sum of a span of numbers in <typeparamref name="TResult"/>, added from left to right, checking each
    /// conversion and addition for overflow. The sum of an empty span is zero.
    /// </summary>
    /// <remarks>
    /// If an element is NaN or NA, so is the sum. After a floating-point overflow, adding finite values leaves the sum infinite.
    /// <see cref="SumChecked{T, TResult}(ReadOnlySpan{T}, SummationCompensation)"/> has other ways to add such numbers.
    /// </remarks>
    /// <exception cref="OverflowException">A conversion or addition overflows, or an element is missing and
    /// <typeparamref name="TResult"/> has no NaN or NA to return.</exception>
    public static TResult SumChecked<T, TResult>(this ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        return Reduction.SumChecked<T, TResult>(span);
    }

    /// <summary>
    /// Gets the sum of a span of numbers, added from left to right, checking each addition for overflow.
    /// </summary>
    /// <remarks>
    /// After a floating-point overflow, adding finite values leaves the sum infinite.
    /// <see cref="SumChecked{T}(ReadOnlySpan{T}, SummationCompensation)"/> has other ways to add such numbers.
    /// </remarks>
    /// <exception cref="OverflowException">An addition overflows.</exception>
    public static T SumChecked<T>(this ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        return SumChecked<T, T>(span);
    }

    /// <summary>Sums floating-point elements using the selected compensation method.</summary>
    /// <param name="span">The elements to add.</param>
    /// <param name="summation">The method used to control accumulated rounding error.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="summation"/> is unknown.</exception>
    public static T SumChecked<T>(
        this ReadOnlySpan<T> span,
        SummationCompensation summation = SummationCompensation.None)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SumChecked<T, T>(span, summation);
    }

    /// <summary>Sums floating-point elements using the selected accumulator type and compensation method.</summary>
    /// <param name="span">The elements to add.</param>
    /// <param name="summation">The method used to control accumulated rounding error.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="summation"/> is unknown.</exception>
    public static TResult SumChecked<T, TResult>(
        this ReadOnlySpan<T> span,
        SummationCompensation summation = SummationCompensation.None)
        where T : struct, IFloatingPointIeee754<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        return Reduction.SumChecked<T, TResult>(span, summation);
    }
}
