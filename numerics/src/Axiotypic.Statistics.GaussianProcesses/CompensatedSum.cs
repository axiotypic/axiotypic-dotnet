// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// Neumaier's compensated sum keeps a running correction for digits lost when adding
// terms of different sizes. Compare the result with the sum of absolute values to detect
// cancellation, where a small rounding error can dominate the remaining difference.
// The caller holds what falls below the normal range in a separate local. With a fourth field,
// copies use 256-bit registers. The calls to Math.Exp that follow then made sums of kernels
// 4 to 10 times slower on an Intel Xeon.
internal struct CompensatedSum
{
    // A value below the normal range has few bits. Supply it in units of 2^-512 instead.
    internal const int ScaledPower = 512;

    private double _sum;
    private double _correction;
    private double _magnitude;

    // Adds a value, and the error already made in rounding that value.
    internal void Add(double value, double error = 0)
    {
        var next = _sum + value;
        _correction += error + (Math.Abs(_sum) >= Math.Abs(value) ? (_sum - next) + value : (value - next) + _sum);
        _sum = next;
        _magnitude += Math.Abs(value);
    }

    // Adds a value in units of 2^-512. Returns the part that rounding loses, in the same units.
    // Many contributions that are each too small for a double can then survive together.
    internal double AddScaled(double value)
    {
        var rounded = Math.ScaleB(value, -ScaledPower);
        Add(rounded);
        return value - Math.ScaleB(rounded, ScaledPower);
    }

    // Rounding a term or the correction can hide an overflow, and cancellation exposes their errors.
    // Returns false in the top exponent range and when cancellation costs half the significand.
    internal readonly bool TryGetSum(double lost, out double result)
    {
        var correction = lost == 0 ? _correction : _correction + Math.ScaleB(lost, -ScaledPower);
        result = _sum + correction;
        // Spacing is still double.Epsilon throughout the first normal exponent.
        // The sum and correction are whole units of that spacing. Test the lost
        // fraction alone so adding it to a full significand cannot hide a tie.
        if (lost != 0 && Math.Abs(result) <= 2 * DoubleConstants.SmallestNormal &&
            IsSubnormalMidpoint(lost, -ScaledPower))
        {
            return false;
        }

        return Math.Abs(result) < double.MaxValue / 2 &&
            (_magnitude == 0 || Math.Abs(result) > Math.ScaleB(_magnitude, -26));
    }

    // Express the value in units of 2^-1074. Half of a unit is a tie between two adjacent doubles.
    internal static bool IsSubnormalMidpoint(double significand, int exponent)
    {
        var units = Math.ScaleB(significand, exponent + 1074);
        return Math.Abs(units - Math.Round(units)) == 0.5;
    }
}
