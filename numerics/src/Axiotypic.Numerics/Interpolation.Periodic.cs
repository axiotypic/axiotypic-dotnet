// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using static Axiotypic.Numerics.ExactDouble;

namespace Axiotypic.Numerics;

public sealed partial class Interpolation
{
    // The point within the samples that a point outside them repeats, how many periods lie between the two, and what
    // rounding took from the result.
    private double Wrap(double point, out BigInteger periods, out double remainder)
    {
        periods = 0;
        remainder = 0;
        if (point >= _start && point <= _end)
        {
            return point;
        }

        var period = _end - _start;
        var count = Math.Floor((point - _start) / period);
        // Small integers also keep BigInteger from allocating.
        if (Math.Abs(count) < int.MaxValue)
        {
            // Carry the rounding error of each step, so that only the result is rounded.
            var shift = count * period;
            var offset = point - shift;
            var error = FloatingPointSummation<double>.RoundingError(point, -shift, offset)
                - Math.FusedMultiplyAdd(count, period, -shift)
                - count * FloatingPointSummation<double>.RoundingError(_end, -_start, period);
            var wrapped = offset + error;
            var margin = 1e-15 * Math.Max(Math.Abs(_start), Math.Abs(_end));
            if (wrapped - _start > margin && _end - wrapped > margin)
            {
                periods = (int)count;
                remainder = FloatingPointSummation<double>.RoundingError(offset, error, wrapped);
                return wrapped;
            }

            // Whole periods, such as midnight on an axis of hours, are common and usually exact.
            if (error == 0 && offset == _start)
            {
                periods = (int)count;
                return _start;
            }
        }

        // Close to an end, rounding decides which side of the join the point is on.
        var start = InSubnormalUnits(_start);
        var length = InSubnormalUnits(_end) - start;
        periods = BigInteger.DivRem(InSubnormalUnits(point) - start, length, out var distance);
        if (distance.Sign < 0)
        {
            distance += length;
            periods -= 1;
        }

        // A curve can jump at the join. Stay on the left of it, even if the last knot is the nearest double.
        var result = Math.Min(DivideInSubnormalUnits(start + distance, 1), Math.BitDecrement(_end));
        remainder = DivideInSubnormalUnits(start + distance - InSubnormalUnits(result), 1);
        return result;
    }

    // The area of a curve that repeats, times 2^exponent. At least one limit is outside the samples.
    private double PeriodicArea(double from, double to, int exponent)
    {
        from = Wrap(from, out var first, out var fromRemainder);
        to = Wrap(to, out var last, out var toRemainder);
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        // Limits far closer together than the samples would lose digits without what rounding took from them.
        AddStrip(to, toRemainder);
        AddStrip(from, -fromRemainder);
        var periods = last - first;
        if (periods.IsZero)
        {
            sum.Add(Area(from, to, Extrapolation.None, exponent));
            return sum.GetSum();
        }

        sum.Add(Area(from, _end, Extrapolation.None, exponent));
        sum.Add(Area(_start, to, Extrapolation.None, exponent));
        var whole = periods - 1;
        if (!whole.IsZero)
        {
            // Move the size of the count into the area. Either can be out of range although their product fits.
            var bits = (int)whole.GetBitLength();
            var excess = Math.Max(0, bits - 64);
            var fraction = Math.ScaleB((double)(whole >> excess), excess - bits);
            sum.Add(fraction * Area(_start, _end, Extrapolation.None, exponent + bits));
        }

        return sum.GetSum();

        void AddStrip(double point, double width)
        {
            if (width != 0)
            {
                var interval = 0;
                sum.Add(Math.ScaleB(width, exponent) * EvaluateCore(point, Extrapolation.None, ref interval));
            }
        }
    }
}
