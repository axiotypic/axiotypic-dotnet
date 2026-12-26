// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using static Axiotypic.Numerics.ExactDouble;

namespace Axiotypic.Numerics;

public sealed partial class Interpolation
{
    // The point within the samples that a point outside them repeats, how many periods lie between the two, and what
    // rounding took from the result. The result can round to a knot, and then the sign of the remainder tells on which
    // side of the knot the point lies.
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
            var offsetError = FloatingPointSummation<double>.RoundingError(point, -shift, offset);
            var shiftError = Math.FusedMultiplyAdd(count, period, -shift);
            var periodRounding = FloatingPointSummation<double>.RoundingError(_end, -_start, period);
            var periodError = count * periodRounding;
            var difference = offsetError - shiftError;
            var error = difference - periodError;
            var wrapped = offset + error;
            // At an end the count can be one too high or too low.
            if (wrapped > _start && wrapped < _end)
            {
                remainder = FloatingPointSummation<double>.RoundingError(offset, error, wrapped);
                // The sum of the errors can round too. Then a remainder close to zero can have the wrong sign.
                if (Math.Abs(remainder)
                    > 1e-15 * (Math.Abs(offsetError) + Math.Abs(shiftError) + Math.Abs(periodError))
                    || (FloatingPointSummation<double>.RoundingError(offsetError, -shiftError, difference) == 0
                        && FloatingPointSummation<double>.RoundingError(difference, -periodError, error) == 0
                        && Math.FusedMultiplyAdd(count, periodRounding, -periodError) == 0))
                {
                    periods = (int)count;
                    return wrapped;
                }
            }

            // Whole periods, such as midnight on an axis of hours, are common and usually exact.
            if (error == 0 && offset == _start)
            {
                periods = (int)count;
                remainder = 0;
                return _start;
            }
        }

        // Only the exact point tells on which side of the join or of a knot it is.
        var start = InSubnormalUnits(_start);
        var length = InSubnormalUnits(_end) - start;
        periods = BigInteger.DivRem(InSubnormalUnits(point) - start, length, out var distance);
        if (distance.Sign < 0)
        {
            distance += length;
            periods -= 1;
        }

        var result = DivideInSubnormalUnits(start + distance, 1);
        remainder = DivideInSubnormalUnits(start + distance - InSubnormalUnits(result), 1);
        return result;
    }

    // The area of a curve that repeats, times 2^exponent. At least one limit is outside the samples.
    private double PeriodicArea(double from, double to, int exponent)
    {
        from = Wrap(from, out var first, out var fromRemainder);
        to = Wrap(to, out var last, out var toRemainder);
        var periods = last - first;
        if (periods.IsZero)
        {
            return RepeatedArea(from, to, fromRemainder, toRemainder, exponent);
        }

        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        sum.Add(RepeatedArea(from, _end, fromRemainder, 0, exponent));
        sum.Add(RepeatedArea(_start, to, 0, toRemainder, exponent));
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
    }
}
