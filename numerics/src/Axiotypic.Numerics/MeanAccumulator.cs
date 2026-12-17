// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Finds the mean of values read once, even when their sum is too large for a <see cref="double"/>.</summary>
internal struct MeanAccumulator
{
    // Two to the power of 64 is more values than can be read, so the reduced sum cannot overflow.
    private const double Reduction = 1.0 / (1UL << 32) / (1UL << 32);

    private double _sum;
    private double _reducedSum;

    /// <summary>Gets the number of values added.</summary>
    public long Count { get; private set; }

    public void Add(double value)
    {
        Count++;
        _sum += value;
        _reducedSum += value * Reduction;
    }

    public readonly double GetMean()
    {
        // The reduced sum can lose the digits of tiny values, so it serves only where the plain sum overflowed.
        if (double.IsFinite(_sum))
        {
            return _sum / Count;
        }

        var mean = _reducedSum / Count;

        // The mean of finite values is within their range, but rounding can carry it just past the end.
        return double.IsFinite(mean) ? Math.Clamp(mean / Reduction, double.MinValue, double.MaxValue) : mean;
    }
}
