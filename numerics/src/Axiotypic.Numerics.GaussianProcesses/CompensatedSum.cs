// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.GaussianProcesses;

// Neumaier's compensated sum, with a test for the results that need exact arithmetic.
internal struct CompensatedSum(double value)
{
    private double _sum = value;
    private double _correction;
    private double _magnitude = Math.Abs(value);

    // Adds a value, and the error already made in rounding that value.
    internal void Add(double value, double error = 0)
    {
        var next = _sum + value;
        _correction += error + (Math.Abs(_sum) >= Math.Abs(value) ? (_sum - next) + value : (value - next) + _sum);
        _sum = next;
        _magnitude += Math.Abs(value);
    }

    // Rounding a term or the correction can hide an overflow, and cancellation exposes their errors.
    // Returns false in the top exponent range and when cancellation costs half the significand.
    internal readonly bool TryGetSum(out double result, double remainder = 0)
    {
        result = _sum + (_correction + remainder);
        return Math.Abs(result) < double.MaxValue / 2 &&
            (_magnitude == 0 || Math.Abs(result) > Math.ScaleB(_magnitude, -26));
    }
}
