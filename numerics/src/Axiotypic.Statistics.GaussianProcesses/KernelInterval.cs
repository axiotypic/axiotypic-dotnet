// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// Both endpoints are integers in units of 2^Exponent. Multiplying a shared expression by
// itself doubles its exponent. Keep the exponent separate even when it outgrows an int.
// Equal endpoints give an exact value. Otherwise both endpoints are excluded. Rounding
// outward gives strict bounds whenever it loses bits. Addition and multiplication preserve
// them, except for multiplication by an exact zero, which gives an exact zero.
internal readonly record struct KernelInterval(BigInteger Lower, BigInteger Upper, BigInteger Exponent)
{
    internal static KernelInterval From(in ExactProductSum value)
    {
        var (odd, exponent) = value.GetOddPart();
        return new(odd, odd, exponent);
    }

    internal bool IsZero => Lower.IsZero && Upper.IsZero;

    internal KernelInterval Add(in KernelInterval other, int bits)
    {
        if (IsZero)
        {
            return other;
        }

        if (other.IsZero)
        {
            return this;
        }

        if (Exponent == other.Exponent)
        {
            return new(Lower + other.Lower, Upper + other.Upper, Exponent);
        }

        // Leave room for cancellation without shifting by an arbitrarily large exponent gap.
        var power = BigInteger.Max(BigInteger.Min(Exponent, other.Exponent),
            BigInteger.Max(Exponent, other.Exponent) - bits);
        var a = Align(power);
        var b = other.Align(power);
        return new(a.Lower + b.Lower, a.Upper + b.Upper, power);
    }

    private KernelInterval Align(BigInteger power)
    {
        var shift = Exponent - power;
        if (shift.Sign >= 0)
        {
            return new(Lower << (int)shift, Upper << (int)shift, power);
        }

        // Right shift rounds toward minus infinity. Negating twice rounds toward plus infinity.
        var right = (int)BigInteger.Min(-shift, int.MaxValue);
        return new(Lower >> right, -(-Upper >> right), power);
    }

    internal KernelInterval Multiply(in KernelInterval other)
    {
        if (IsZero || other.IsZero)
        {
            return default;
        }

        var power = Exponent + other.Exponent;
        var first = Lower * other.Lower;
        if (Lower == Upper && other.Lower == other.Upper)
        {
            return new(first, first, power);
        }

        if (Lower.Sign >= 0 && other.Lower.Sign >= 0)
        {
            return new(first, Upper * other.Upper, power);
        }

        var second = Lower * other.Upper;
        var third = Upper * other.Lower;
        var last = Upper * other.Upper;
        return new(BigInteger.Min(BigInteger.Min(first, second), BigInteger.Min(third, last)),
            BigInteger.Max(BigInteger.Max(first, second), BigInteger.Max(third, last)), power);
    }

    internal KernelInterval Enclose(int bits)
    {
        var width = BigInteger.Max(BigInteger.Abs(Lower), BigInteger.Abs(Upper)).GetBitLength();
        return width <= bits ? this : Align(Exponent + (width - bits));
    }

    internal bool TryRound(int scale, out double value)
    {
        var exponent = Exponent + scale;
        value = Round(Lower, exponent);
        if (Lower == Upper || value == Round(Upper, exponent))
        {
            return true;
        }

        // One endpoint may be exactly halfway between doubles. Even a tiny omitted
        // term decides the tie. Asking for enough bits to store it could be impractical.
        value = RoundInside(Lower, exponent, 1);
        return value == RoundInside(Upper, exponent, -1);
    }

    // Move less than one integer unit and less than half the spacing of doubles.
    // This changes the rounded value only at a midpoint, including at underflow.
    private static double RoundInside(BigInteger value, BigInteger exponent, int direction)
    {
        if (value.IsZero)
        {
            return 0;
        }

        var extra = (int)Math.Max(1, 56 - BigInteger.Abs(value).GetBitLength());
        return Round((value << extra) + direction, exponent - extra);
    }

    private static double Round(BigInteger value, BigInteger exponent)
    {
        if (value.IsZero || exponent + BigInteger.Abs(value).GetBitLength() < -1074)
        {
            return 0;
        }

        if (exponent >= 1024)
        {
            return value.Sign * double.PositiveInfinity;
        }

        var rounded = ExactProductSum.FromFixedPoint(value, (int)-exponent).GetSum();
        return rounded == 0 ? 0 : rounded;
    }

    // Before projection, keep enough fractional bits for the largest weight and for
    // both inverse pivots. Round only at that fixed spacing, irrespective of grouping.
    internal bool TryExpand(int fractionalBits, out ExactProductSum value)
    {
        // Exact cancellation can leave zero with an exponent outside the range of an int.
        if (IsZero)
        {
            value = default;
            return true;
        }

        if (Exponent >= -fractionalBits)
        {
            if (Lower != Upper)
            {
                value = default;
                return false;
            }

            // Convert only the final exponent, after any opposing powers have canceled.
            value = ExactProductSum.FromFixedPoint(Lower, checked(-(int)Exponent));
            return true;
        }

        var shift = -Exponent - fractionalBits;
        var rounded = Nearest(Lower, shift, Lower == Upper ? 0 : 1);
        value = ExactProductSum.FromFixedPoint(rounded, fractionalBits);
        return Lower == Upper || rounded == Nearest(Upper, shift, -1);
    }

    private static BigInteger Nearest(BigInteger value, BigInteger shift, int direction)
    {
        if (shift > BigInteger.Abs(value).GetBitLength())
        {
            return BigInteger.Zero;
        }

        var bits = (int)shift;
        var floor = value >> bits;
        var remainder = value - (floor << bits);
        var half = BigInteger.One << (bits - 1);
        var roundUpAtTie = direction > 0 || (direction == 0 && !floor.IsEven);
        return remainder > half || (remainder == half && roundUpAtTie) ? floor + 1 : floor;
    }
}
