// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

public static partial class SpanPrimitives
{
    /// <summary>
    /// Computes the sum of the elements in the span of numbers, accumulating the sum
    /// in a value of type <typeparamref name="TResult"/> using the <c>+=</c> operator
    /// provided by the type <typeparamref name="TResult"/> and checking for overflow.
    /// </summary>
    /// <remarks>
    /// ⚠️ If <typeparamref name="TResult"/> is a floating-point type and any element equals
    /// <see cref="IFloatingPointIeee754{TSelf}.NaN"/>, the result propagates as NaN.
    /// If <typeparamref name="TResult"/> has no NaN or NA, as with an integer type, a missing input throws
    /// <see cref="OverflowException"/> with a message that says a value was missing.
    /// </remarks>
    public static TResult SumChecked<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        var result = TResult.AdditiveIdentity;

        checked
        {
            foreach (var value in span)
            {
                result += NumericsNumberHelper.ConvertInputChecked<T, TResult>(value);
            }
        }

        return result;
    }

    /// <summary>Returns the overflow-checked sum of all elements.</summary>
    public static T SumChecked<T>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
    {
        return SumChecked<T, T>(span);
    }

    /// <summary>Sums floating-point elements using the selected compensation method.</summary>
    public static T SumChecked<T>(
        ReadOnlySpan<T> span,
        SummationCompensation summation = SummationCompensation.None)
        where T : struct, IFloatingPointIeee754<T>
    {
        return SumChecked<T, T>(span, summation);
    }

    /// <summary>Sums floating-point elements using the selected accumulator type and compensation method.</summary>
    public static TResult SumChecked<T, TResult>(
        ReadOnlySpan<T> span,
        SummationCompensation summation = SummationCompensation.None)
        where T : struct, IFloatingPointIeee754<T>
        where TResult : struct, IFloatingPointIeee754<TResult>
    {
        if (summation == SummationCompensation.None && typeof(T) == typeof(TResult))
        {
            return TResult.CreateChecked(TensorPrimitives.Sum(span));
        }
        var accumulator = new FloatingPointSummation<TResult>(summation);
        foreach (var value in span)
        {
            accumulator.Add(TResult.CreateChecked(value));
        }
        return accumulator.GetSum();
    }
}
