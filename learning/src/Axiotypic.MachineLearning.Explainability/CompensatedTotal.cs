// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Explainability;

// Neumaier summation, https://doi.org/10.1002/zamm.19740540106. Keep one running sum across batch boundaries.
internal struct CompensatedTotal
{
    private double _sum;
    private double _correction;
    private bool _scaled;

    internal void Add(double value)
    {
        if (_scaled)
        {
            value = Math.ScaleB(value, -32);
        }

        var next = _sum + value;
        if (!double.IsFinite(next))
        {
            // There are at most int.MaxValue finite terms. Scaling once leaves room for all of them.
            _scaled = true;
            _sum = Math.ScaleB(_sum, -32);
            _correction = Math.ScaleB(_correction, -32);
            value = Math.ScaleB(value, -32);
            next = _sum + value;
        }

        _correction += Math.Abs(_sum) >= Math.Abs(value) ? (_sum - next) + value : (value - next) + _sum;
        _sum = next;
    }

    internal readonly double DivideBy(int count) => Mean(count).Center;

    // Retain the rounding error for callers that subtract a nearby query from the mean.
    internal readonly (double Center, double Remainder) Mean(int count)
    {
        // Divide before adding the correction so a finite mean can survive overflow of the corrected sum.
        var quotient = _sum / count;
        var remainder = Math.FusedMultiplyAdd(-quotient, count, _sum);
        var offset = (remainder + _correction) / count;
        var center = quotient + offset;
        var tail = Math.Abs(quotient) >= Math.Abs(offset)
            ? (quotient - center) + offset
            : (offset - center) + quotient;
        return _scaled ? (Math.ScaleB(center, 32), Math.ScaleB(tail, 32)) : (center, tail);
    }
}
