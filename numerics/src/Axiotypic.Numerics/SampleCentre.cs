// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Measures how far each value of a sample lies from the mean, divided by the largest such distance. Skewness,
/// kurtosis and correlation do not depend on the scale, and distances of at most one keep their powers in range.
/// </summary>
internal readonly struct SampleCentre<T, TResult>
    where T : struct, INumberBase<T>
    where TResult : struct, IFloatingPointIeee754<TResult>
{
    private readonly TResult _unit;
    private readonly TResult _mean;
    private readonly TResult _correction;
    private readonly TResult _scale;

    public SampleCentre(ReadOnlySpan<T> span)
    {
        var count = TResult.CreateChecked(span.Length);
        var smallest = NumericsNumberHelper.ConvertInputChecked<T, TResult>(span[0]);
        var largest = smallest;

        foreach (var item in span)
        {
            var value = NumericsNumberHelper.ConvertInputChecked<T, TResult>(item);
            smallest = TResult.Min(smallest, value);
            largest = TResult.Max(largest, value);
        }

        // Min and Max keep NaN, which equals nothing.
        IsConstant = smallest == largest;
        _unit = TResult.One;

        // A power of two brings the values near one without rounding them. Otherwise the sum of large values, or the
        // distance between two of opposite sign, can overflow, and the mean of the smallest values loses its digits.
        var magnitude = TResult.Max(TResult.Abs(smallest), TResult.Abs(largest));

        if (TResult.IsFinite(magnitude) && !TResult.IsZero(magnitude))
        {
            var exponent = -TResult.ILogB(magnitude);
            _unit = TResult.ScaleB(TResult.One, exponent);

            if (!TResult.IsFinite(_unit))
            {
                // The smallest values need a larger power than the type holds. Half of it is enough to give the
                // mean its digits.
                _unit = TResult.ScaleB(TResult.One, exponent / 2);
            }
        }

        var sum = new FloatingPointSummation<TResult>(SummationCompensation.KahanBabushkaNeumaier);

        foreach (var item in span)
        {
            sum.Add(GetValue(item));
        }

        _mean = sum.GetSum() / count;

        // The mean is rounded, which matters when the values are large and close together. The mean of the
        // differences from it is what the rounding lost.
        var differences = new FloatingPointSummation<TResult>(SummationCompensation.KahanBabushkaNeumaier);

        foreach (var item in span)
        {
            differences.Add(GetValue(item) - _mean);
        }

        _correction = differences.GetSum() / count;
        _scale = TResult.One;

        var furthest = TResult.Zero;

        foreach (var item in span)
        {
            furthest = TResult.Max(furthest, TResult.Abs(GetDeviation(item)));
        }

        _scale = furthest;
    }

    /// <summary>Gets whether every value is the same, so that the sample has no spread to divide by.</summary>
    public bool IsConstant { get; }

    public TResult GetDeviation(T item)
    {
        return (GetValue(item) - _mean - _correction) / _scale;
    }

    private TResult GetValue(T item)
    {
        return NumericsNumberHelper.ConvertInputChecked<T, TResult>(item) * _unit;
    }
}
