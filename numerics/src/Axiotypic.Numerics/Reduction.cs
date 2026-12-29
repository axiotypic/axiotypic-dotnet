// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// The arithmetic mean and the checked sum of a span, and the mean of two values. <c>Stats</c> publishes the mean and the
/// sum, with their documentation. They are here because the kernels and the data frames need them too, and neither depends
/// on the statistics.
/// </summary>
internal static class Reduction
{
    public static TResult Mean<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        EmptySequenceException.ThrowIfEmpty(span);

        if (NumericsNumberHelper.IsMeanComputedInDecimal128<T, TResult>())
        {
            return TResult.CreateChecked(Mean<T, Decimal128>(span));
        }

        if (NumericsNumberHelper.IsStatisticComputedInDouble<TResult>())
        {
            return TResult.CreateChecked(FloatingReduction.Apply<T, double, FloatingMean>(span, default));
        }

        var sum = SumChecked<T, TResult>(span);
        return sum / TResult.CreateChecked(span.Length);
    }

    private readonly struct FloatingMean : FloatingReduction.IOperation<double>
    {
        public double Missing => double.NaN;

        public double Invoke<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T>
        {
            if (TrySumInt32Exactly(values, out var sum))
            {
                return sum / values.Length;
            }

            if (typeof(T) == typeof(double))
            {
                return MeanAccumulator.Mean(SpanViews.As<T, double>(values));
            }

            var mean = new MeanAccumulator();

            foreach (var item in values)
            {
                if (NumericsNumberHelper.IsKnownFloatingPointIeee754Type<T>() && T.IsNaN(item))
                {
                    return double.NaN;
                }

                mean.Add(NumericsNumberHelper.ConvertInputChecked<T, double>(item));
            }

            return mean.GetMean();
        }
    }

    public static TResult SumChecked<T, TResult>(ReadOnlySpan<T> span)
        where T : struct, INumberBase<T>
        where TResult : struct, INumberBase<TResult>
    {
        if (NumericsNumberHelper.IsComputedInDouble<TResult>())
        {
            return FloatingReduction.Apply<T, TResult, FloatingSum<TResult>>(span, default);
        }

        return SumCheckedCore<T, TResult>(span);
    }

    public static TResult SumChecked<T, TResult>(ReadOnlySpan<T> span, SummationCompensation summation)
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

    public static TResult MeanOfTwo<TResult>(TResult a, TResult b)
        where TResult : struct, INumberBase<TResult>
    {
        var two = TResult.One + TResult.One;

        if (TResult.IsNegative(a) != TResult.IsNegative(b))
        {
            return (a + b) / two;
        }

        if (TResult.One / two == TResult.Zero)
        {
            var qa = a / two;
            var qb = b / two;
            var ra = a - (qa * two);
            var rb = b - (qb * two);
            return qa + qb + ((ra + rb) / two);
        }

        // In base ten, a sum that gains a digit can round, and half of it can then lie outside the two values. A sum of
        // decimals can also throw. The difference between values of the same sign always fits, and adding half of it
        // stays between them.
        if ((typeof(TResult) == typeof(decimal) || NumericsNumberHelper.IsDecimalFloatingPoint<TResult>())
            && TResult.IsFinite(a)
            && TResult.IsFinite(b))
        {
            return a + ((b - a) / two);
        }

        var sum = a + b;
        return TResult.IsFinite(sum) ? sum / two : (a / two) + (b / two);
    }

    /// <summary>Weights the second value by <paramref name="fraction"/> in [0, 1) and the first by its complement.</summary>
    public static T WeightedMean<T>(T a, T b, double fraction)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (a == b || fraction == 0.0)
        {
            return a;
        }

        if (!T.IsFinite(a) || !T.IsFinite(b))
        {
            // A weight could round to zero, and zero times an infinity is NaN.
            return a + b;
        }

        if (fraction == 0.5)
        {
            // Rounds as Median does, so that the two agree.
            return MeanOfTwo(a, b);
        }

        // Work from the nearer end. Above a half the subtraction is exact.
        if (fraction > 0.5)
        {
            (a, b) = (b, a);
            fraction = 1.0 - fraction;
        }

        var w = T.CreateChecked(fraction);
        var diff = b - a;
        var halve = !T.IsFinite(diff);
        if (halve)
        {
            var two = T.One + T.One;
            a /= two;
            b /= two;
            diff = b - a;
        }

        // Near zero the rounding error in the difference can account for the entire result.
        var error = FloatingPointSummation<T>.RoundingError(b, -a, diff);
        var value = T.FusedMultiplyAdd(w, error, T.FusedMultiplyAdd(w, diff, a));
        return halve ? value + value : value;
    }
}
