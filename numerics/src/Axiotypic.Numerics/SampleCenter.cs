// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Measures how far each value of a sample lies from the mean, divided by a power of two that brings the largest
/// values near one. Skewness, kurtosis and correlation do not depend on the scale, and their powers stay in range.
/// </summary>
/// <remarks>
/// Doubles take faster steps that give the same bits as the general ones. Each test for them spells out the types,
/// because the JIT then removes the steps that do not apply before it decides what to inline.
/// </remarks>
internal readonly struct SampleCenter<T, TResult>
    where T : struct, INumberBase<T>
    where TResult : struct, IFloatingPointIeee754<TResult>
{
    private readonly T _origin;
    private readonly TResult _mean;

    // Two to the power of -Exponent for a sample of doubles, or zero if GetValue has to call ScaleB.
    private readonly TResult _scale;

    public SampleCenter(ReadOnlySpan<T> span, bool aboutZero = false)
    {
        _origin = T.Zero;
        Exponent = 0;
        var (smallest, largest) = GetRange(span);
        var magnitude = TResult.Max(TResult.Abs(smallest), TResult.Abs(largest));

        // Converting large integers to the result type can merge values that differ. When the values are close
        // together for their size, measure them from the one nearest zero. They have the same sign and lie within a
        // factor of two, so the subtraction is exact and cannot overflow, even for an unsigned type.
        //
        // A finite value can also be too large for the result type and convert to infinity. The distance to the one
        // nearest zero can still fit. Subtract only if all have the same sign, because a fixed-size integer can wrap
        // otherwise. The range of values on both sides of zero is too large for the result type anyway.
        if (!aboutZero && (TResult.IsFinite(magnitude)
            ? largest - smallest <= magnitude / TResult.CreateChecked(2)
            : (smallest > TResult.Zero || largest < TResult.Zero) && IsFinite(span)))
        {
            if (typeof(T) == typeof(double) && typeof(TResult) == typeof(double))
            {
                // The value nearest zero is one of the ends, and they stay the ends after the subtraction.
                var nearest = largest < TResult.Zero ? largest : smallest;
                _origin = T.CreateChecked(nearest);
                (smallest, largest) = (smallest - nearest, largest - nearest);
            }
            else
            {
                _origin = span[0];
                foreach (var item in span)
                {
                    _origin = T.MinMagnitude(_origin, item);
                }

                ExceedsResult = !TResult.IsFinite(magnitude);
                (smallest, largest) = GetRange(span);
            }

            magnitude = TResult.Max(TResult.Abs(smallest), TResult.Abs(largest));
        }

        // Min and Max keep NaN, which equals nothing.
        IsConstant = smallest == largest;

        // A power of two does not round. Without it the sum of large values can overflow, and so can the distance
        // between two of opposite sign, while the mean of the smallest values loses its digits.
        if (TResult.IsFinite(magnitude) && !TResult.IsZero(magnitude))
        {
            Exponent = TResult.ILogB(magnitude);

            // Multiplying by a power of two rounds as ScaleB does and takes less time. A double cannot hold 2^1024.
            if (typeof(T) == typeof(double) && typeof(TResult) == typeof(double) && Exponent >= -1023)
            {
                _scale = TResult.ScaleB(TResult.One, -Exponent);
            }
        }

        // A line constrained to pass through zero uses the same scaling without subtracting a mean.
        if (aboutZero)
        {
            _mean = TResult.Zero;
            return;
        }

        if (typeof(T) == typeof(double) && typeof(TResult) == typeof(double)
            && _scale != TResult.Zero)
        {
            var total = SumScaled(
                SpanViews.As<T, double>(span), double.CreateChecked(_origin), double.CreateChecked(_scale));
            _mean = TResult.CreateChecked(total / span.Length);
            return;
        }

        var sum = new FloatingPointSummation<TResult>(SummationCompensation.KahanBabushkaNeumaier);

        foreach (var item in span)
        {
            sum.Add(GetValue(item));
        }

        _mean = sum.GetSum() / TResult.CreateChecked(span.Length);
    }

    /// <summary>Gets whether every value is the same, so that the sample has no spread to divide by.</summary>
    public bool IsConstant { get; }

    /// <summary>Gets the power of two that the distances are divided by.</summary>
    public int Exponent { get; }

    /// <summary>
    /// Gets whether an origin was subtracted because a finite value is too large for the result type. The origin itself
    /// can still fit.
    /// </summary>
    public bool ExceedsResult { get; }

    /// <summary>Gets the origin subtracted in the input type, before scaling.</summary>
    public T Origin => _origin;

    /// <summary>Gets the mean of the scaled offsets from the origin.</summary>
    public TResult MeanOffset => _mean;

    /// <summary>Gets whether scaling a nonzero offset down may have lost digits.</summary>
    public bool Underflows(T item, TResult scaled)
    {
        return Exponent > 0 && (TResult.IsSubnormal(scaled) || (scaled == TResult.Zero && item != _origin));
    }

    /// <summary>Gets the scaled distance of a value from the mean.</summary>
    public TResult GetDeviation(T item)
    {
        return GetValue(item) - _mean;
    }

    /// <summary>Gets the scaled offset from the origin.</summary>
    public TResult GetValue(T item)
    {
        var offset = NumericsNumberHelper.ConvertInputChecked<T, TResult>(item - _origin);
        return typeof(T) == typeof(double) && typeof(TResult) == typeof(double) && _scale != TResult.Zero
            ? offset * _scale
            : TResult.ScaleB(offset, -Exponent);
    }

    // Adds as FloatingPointSummation does, but without its branches. The scaled values are at most two in size, so
    // nothing overflows, and this form of the rounding error is exact too.
    private static double SumScaled(ReadOnlySpan<double> values, double origin, double scale)
    {
        var sum = 0.0;
        var correction = 0.0;

        foreach (var item in values)
        {
            var value = (item - origin) * scale;
            var next = sum + value;
            var addend = next - sum;
            correction += (sum - (next - addend)) + (value - addend);
            sum = next;
        }

        return sum + correction;
    }

    private static bool IsFinite(ReadOnlySpan<T> span)
    {
        foreach (var item in span)
        {
            if (!T.IsFinite(item))
            {
                return false;
            }
        }

        return true;
    }

    private (TResult Smallest, TResult Largest) GetRange(ReadOnlySpan<T> span)
    {
        if (typeof(T) == typeof(double) && typeof(TResult) == typeof(double))
        {
            var (low, high) = VectorKernels.GetRange(SpanViews.As<T, double>(span));
            return (TResult.CreateChecked(low), TResult.CreateChecked(high));
        }

        var smallest = GetValue(span[0]);
        var largest = smallest;

        foreach (var item in span)
        {
            var value = GetValue(item);
            smallest = TResult.Min(smallest, value);
            largest = TResult.Max(largest, value);
        }

        return (smallest, largest);
    }
}
