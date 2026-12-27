// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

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
        if (NumericsNumberHelper.IsComputedInDouble<TResult>())
        {
            return FloatingReduction.Apply<T, TResult, FloatingSum<TResult>>(span, default);
        }

        return SumCheckedCore<T, TResult>(span);
    }

    private readonly struct FloatingSum<TResult> : FloatingReduction.IOperation<TResult>
        where TResult : struct, INumberBase<TResult>
    {
        public TResult Missing => TResult.CreateChecked(double.NaN);

        public TResult Invoke<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T>
        {
            if ((typeof(TResult) == typeof(double) || typeof(TResult) == typeof(NaFloat<double>))
                && TrySumInt32Exactly(values, out var sum))
            {
                return TResult.CreateChecked(sum);
            }

            return SumCheckedCore<T, TResult>(values);
        }
    }

    private static TResult SumCheckedCore<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        var result = TResult.AdditiveIdentity;

        // Stop only when no later conversion can fail. In a same-type NA sum this still
        // checks every earlier addition, including collisions with the integer sentinel.
        var stopOnMissing = (typeof(T) == typeof(TResult) && default(T) is INaValue)
            || (NumericsNumberHelper.IsKnownFloatingPointIeee754Type<T>()
                && NumericsNumberHelper.IsComputedInDouble<TResult>());

        checked
        {
            foreach (var value in span)
            {
                if (stopOnMissing && T.IsNaN(value))
                {
                    return TResult.CreateChecked(value);
                }

                result += NumericsNumberHelper.ConvertInputChecked<T, TResult>(value);
            }
        }

        return result;
    }

    private static bool TrySumInt32Exactly<T>(ReadOnlySpan<T> span, out double sum) where T : struct
    {
        // Every partial sum is at most 2^22 * 2^31 in magnitude, so widening and regrouping
        // give exactly the same result as left-to-right double addition. Keep that order above it.
        if (typeof(T) != typeof(int) || span.Length > 1 << 22)
        {
            sum = default;
            return false;
        }

        var values = SpanViews.As<T, int>(span);
        long total = 0;
        if (Vector.IsHardwareAccelerated && values.Length >= Vector<int>.Count)
        {
            var low = Vector<long>.Zero;
            var high = Vector<long>.Zero;
            do
            {
                Vector.Widen(new Vector<int>(values), out var lower, out var upper);
                low += lower;
                high += upper;
                values = values[Vector<int>.Count..];
            }
            while (values.Length >= Vector<int>.Count);

            total = Vector.Sum(low + high);
        }

        foreach (var value in values)
        {
            total += value;
        }

        sum = total;
        return true;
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
        if (summation == SummationCompensation.None && typeof(T) == typeof(TResult))
        {
            return TResult.CreateChecked(ElementwiseKernels.SumValues(span));
        }
        var accumulator = new FloatingPointSummation<TResult>(summation);
        foreach (var value in span)
        {
            accumulator.Add(TResult.CreateChecked(value));
        }
        return accumulator.GetSum();
    }
}
