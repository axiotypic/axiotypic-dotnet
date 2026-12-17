// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Measures how far each value of a sample lies from the mean, divided by a power of two that brings the largest
/// values near one. Skewness, kurtosis and correlation do not depend on the scale, and their powers stay in range.
/// </summary>
internal readonly struct SampleCentre<T, TResult>
    where T : struct, INumberBase<T>
    where TResult : struct, IFloatingPointIeee754<TResult>
{
    private readonly T _origin;
    private readonly int _exponent;
    private readonly TResult _mean;

    public SampleCentre(ReadOnlySpan<T> span)
    {
        var nearest = span[0];

        foreach (var item in span)
        {
            nearest = T.MinMagnitude(nearest, item);
        }

        _origin = T.Zero;
        _exponent = 0;
        var (smallest, largest) = GetRange(span);
        var magnitude = TResult.Max(TResult.Abs(smallest), TResult.Abs(largest));

        // Converting large integers to the result type can merge values that differ. When the values are close
        // together for their size, measure them from the one nearest zero. They have the same sign and lie within a
        // factor of two, so the subtraction is exact and cannot overflow, even for an unsigned type.
        if (TResult.IsFinite(magnitude) && largest - smallest <= magnitude / TResult.CreateChecked(2))
        {
            _origin = nearest;
            (smallest, largest) = GetRange(span);
            magnitude = TResult.Max(TResult.Abs(smallest), TResult.Abs(largest));
        }

        // Min and Max keep NaN, which equals nothing.
        IsConstant = smallest == largest;

        // A power of two does not round. Without it the sum of large values can overflow, and so can the distance
        // between two of opposite sign, while the mean of the smallest values loses its digits.
        if (TResult.IsFinite(magnitude) && !TResult.IsZero(magnitude))
        {
            _exponent = TResult.ILogB(magnitude);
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

    /// <summary>Gets the mean at the sample's own scale.</summary>
    public TResult GetMean()
    {
        return NumericsNumberHelper.ConvertInputChecked<T, TResult>(_origin) + Unscale(_mean);
    }

    /// <summary>Gets the scaled distance of a value from the mean.</summary>
    public TResult GetDeviation(T item)
    {
        return GetValue(item) - _mean;
    }

    /// <summary>Returns a scaled distance to the sample's own scale.</summary>
    public TResult Unscale(TResult distance)
    {
        return TResult.ScaleB(distance, _exponent);
    }

    private TResult GetValue(T item)
    {
        return TResult.ScaleB(NumericsNumberHelper.ConvertInputChecked<T, TResult>(item - _origin), -_exponent);
    }

    private (TResult Smallest, TResult Largest) GetRange(ReadOnlySpan<T> span)
    {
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
