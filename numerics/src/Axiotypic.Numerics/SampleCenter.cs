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
/// because the JIT then removes the steps that do not apply before it decides what to inline. Decimals whose distances
/// are too small for a <see cref="double"/> are scaled before they are converted, which is slower.
/// </remarks>
internal readonly struct SampleCenter<T, TResult>
    where T : struct, INumberBase<T>
    where TResult : struct, IFloatingPointIeee754<TResult>
{
    private readonly T _origin;
    private readonly TResult _mean;

    // Two to the power of -Exponent for a sample of doubles, or zero if GetValue has to call ScaleB. If _decimalExponent
    // is not zero, 10 to the power of it times this is two to the power of -Exponent.
    private readonly TResult _scale;

    // The power of ten that brings the largest distance between one and ten, if the distances are too small to convert.
    private readonly int _decimalExponent;

    public SampleCenter(ReadOnlySpan<T> span, bool aboutZero = false)
    {
        _origin = T.Zero;
        Exponent = 0;
        var (smallest, largest) = GetRange(span);
        var magnitude = TResult.Max(TResult.Abs(smallest), TResult.Abs(largest));

        // A double this small has too few digits to show how close together the values are. Two neighbors can even
        // become zero and the smallest double.
        if (typeof(TResult) == typeof(double)
            && NumericsNumberHelper.HasValuesBelowDouble<T>()
            && magnitude < TResult.CreateChecked(DoubleConstants.SmallestNormal)
            && TryGetSmallScale(span, _origin, out var scaleFromZero, out _decimalExponent, out var exponentFromZero))
        {
            _scale = TResult.CreateChecked(scaleFromZero);
            Exponent = exponentFromZero;
            (smallest, largest) = GetRange(span);
            magnitude = TResult.Max(TResult.Abs(smallest), TResult.Abs(largest));
        }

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

                // The distances from this origin need a scale of their own.
                _decimalExponent = 0;
                Exponent = 0;
                (smallest, largest) = GetRange(span);
            }

            magnitude = TResult.Max(TResult.Abs(smallest), TResult.Abs(largest));
        }

        // Converting first would round such small distances, or make them zero.
        if (typeof(TResult) == typeof(double)
            && NumericsNumberHelper.HasValuesBelowDouble<T>()
            && !IsBelowResult
            && magnitude < TResult.CreateChecked(DoubleConstants.SmallestPreciseScale)
            && TryGetSmallScale(span, _origin, out var scale, out _decimalExponent, out var exponent))
        {
            _scale = TResult.CreateChecked(scale);
            Exponent = exponent;
            (smallest, largest) = GetRange(span);
        }

        // Min and Max keep NaN, which equals nothing.
        IsConstant = smallest == largest;

        // A power of two does not round. Without it the sum of large values can overflow, and so can the distance
        // between two of opposite sign, while the mean of the smallest values loses its digits.
        if (!IsBelowResult && TResult.IsFinite(magnitude) && !TResult.IsZero(magnitude))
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

    /// <summary>
    /// Gets whether the distances are so small that they are scaled before they are converted to the result type. The
    /// origin can then lose digits, or become zero, if it is converted without scaling.
    /// </summary>
    public bool IsBelowResult => _decimalExponent != 0;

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
        if (NumericsNumberHelper.HasValuesBelowDouble<T>() && IsBelowResult)
        {
            return GetSmallDistance(item, _origin);
        }

        var offset = NumericsNumberHelper.ConvertInputChecked<T, TResult>(item - _origin);
        return typeof(T) == typeof(double) && typeof(TResult) == typeof(double) && _scale != TResult.Zero
            ? offset * _scale
            : TResult.ScaleB(offset, -Exponent);
    }

    /// <summary>
    /// Gets the scaled distance between two values of the sample, or of one from zero. Use it only if
    /// <see cref="IsBelowResult"/> is true.
    /// </summary>
    public TResult GetSmallDistance(T item, T origin)
    {
        // Scaling up by a power of ten does not round.
        var distance = NumericsNumberHelper.ConvertToDecimal128(item) - NumericsNumberHelper.ConvertToDecimal128(origin);
        return TResult.CreateChecked(Decimal128.ScaleB(distance, _decimalExponent)) * _scale;
    }

    /// <summary>
    /// Gets how to scale distances from an origin that are too small to convert to <see cref="double"/>. Scale them by a
    /// power of ten first. Then multiply by a number that leaves them divided by two to the power of
    /// <paramref name="exponent"/>.
    /// </summary>
    /// <returns><see langword="false"/> if every distance is zero.</returns>
    private static bool TryGetSmallScale(
        ReadOnlySpan<T> span, T origin, out double scale, out int decimalExponent, out int exponent)
    {
        var start = NumericsNumberHelper.ConvertToDecimal128(origin);
        var largest = Decimal128.Zero;

        foreach (var item in span)
        {
            largest = Decimal128.MaxMagnitude(largest, NumericsNumberHelper.ConvertToDecimal128(item) - start);
        }

        (scale, decimalExponent, exponent) = (0.0, 0, 0);

        if (largest == Decimal128.Zero)
        {
            return false;
        }

        // The scale rounds, but every distance is multiplied by the same one. That changes them all by the same share.
        var (value, power) = ExactUnits.GetDistance(Decimal128.Abs(largest), Decimal128.Zero, 0.0);
        decimalExponent = -Decimal128.ILogB(largest);
        exponent = Math.ILogB(value) + power;
        scale = Math.ScaleB(value, power - exponent) / (double)Decimal128.ScaleB(Decimal128.Abs(largest), decimalExponent);
        return true;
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
