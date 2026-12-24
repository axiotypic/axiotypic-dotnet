// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// A fraction of two whole numbers of any size. Every finite number converts to one without rounding.
/// </summary>
internal readonly struct ExactFraction : IComparable<ExactFraction>
{
    public ExactFraction(BigInteger numerator, BigInteger denominator)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);
        Numerator = numerator;
        Denominator = denominator;
    }

    public static ExactFraction Zero { get; } = new(0, 1);

    public BigInteger Numerator { get; }

    public BigInteger Denominator { get; }

    public static implicit operator ExactFraction(double value)
    {
        Assert.True(double.IsFinite(value), $"{value} is not a finite number.");

        var bits = BitConverter.DoubleToInt64Bits(value);
        var exponent = (int)((bits >> 52) & 0x7FF);
        var digits = bits & ((1L << 52) - 1);

        if (exponent == 0)
        {
            exponent = 1;
        }
        else
        {
            digits |= 1L << 52;
        }

        BigInteger numerator = value < 0 ? -digits : digits;
        exponent -= 1075;

        return exponent >= 0 ? new(numerator << exponent, 1) : new(numerator, BigInteger.One << -exponent);
    }

    public static implicit operator ExactFraction(long value)
    {
        return new(value, 1);
    }

    public static implicit operator ExactFraction(decimal value)
    {
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(value, bits);

        var digits = ((BigInteger)(uint)bits[2] << 64) | ((BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        return new(value < 0 ? -digits : digits, BigInteger.Pow(10, (bits[3] >> 16) & 0xFF));
    }

    public static ExactFraction operator +(ExactFraction left, ExactFraction right)
    {
        return new(
            (left.Numerator * right.Denominator) + (right.Numerator * left.Denominator),
            left.Denominator * right.Denominator);
    }

    public static ExactFraction operator -(ExactFraction left, ExactFraction right)
    {
        return left + new ExactFraction(-right.Numerator, right.Denominator);
    }

    public static ExactFraction operator *(ExactFraction left, ExactFraction right)
    {
        return new(left.Numerator * right.Numerator, left.Denominator * right.Denominator);
    }

    public static ExactFraction operator /(ExactFraction left, ExactFraction right)
    {
        return right.Numerator.Sign < 0
            ? new(-left.Numerator * right.Denominator, left.Denominator * -right.Numerator)
            : new(left.Numerator * right.Denominator, left.Denominator * right.Numerator);
    }

    public static bool operator <(ExactFraction left, ExactFraction right)
    {
        return left.CompareTo(right) < 0;
    }

    public static bool operator >(ExactFraction left, ExactFraction right)
    {
        return left.CompareTo(right) > 0;
    }

    public static ExactFraction Abs(ExactFraction value)
    {
        return new(BigInteger.Abs(value.Numerator), value.Denominator);
    }

    public static ExactFraction Max(ExactFraction left, ExactFraction right)
    {
        return left > right ? left : right;
    }

    /// <summary>Gets the square root, rounded down at more than 128 significant bits.</summary>
    public static ExactFraction Sqrt(ExactFraction value)
    {
        // The root of a/b is the root of ab, over b. The shift gives the whole-number root enough digits.
        var product = value.Numerator * value.Denominator;
        var shift = (int)Math.Max(0, 128 - (product.GetBitLength() / 2));
        return new(WholeRoot(product << (2 * shift)), value.Denominator << shift);
    }

    public int CompareTo(ExactFraction other)
    {
        return (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);
    }

    /// <summary>Gets the nearest <see cref="double"/>. A subnormal one can be off by its last digit.</summary>
    public double ToDouble()
    {
        if (Numerator.IsZero)
        {
            return 0.0;
        }

        // This leaves 62 or 63 bits. If there is a remainder, setting the last of them puts the quotient on the right side
        // of the middle of two doubles.
        var shift = (int)(Denominator.GetBitLength() - BigInteger.Abs(Numerator).GetBitLength()) + 62;
        var (quotient, remainder) = shift >= 0
            ? BigInteger.DivRem(BigInteger.Abs(Numerator) << shift, Denominator)
            : BigInteger.DivRem(BigInteger.Abs(Numerator), Denominator << -shift);
        var digits = (long)quotient | (remainder.IsZero ? 0L : 1L);
        return double.ScaleB(Numerator.Sign * (double)digits, -shift);
    }

    public override string ToString()
    {
        return ToDouble().ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static BigInteger WholeRoot(BigInteger value)
    {
        if (value.IsZero)
        {
            return value;
        }

        // Newton's method falls to the root from any start above it.
        var root = BigInteger.One << (int)((value.GetBitLength() + 1) / 2);

        while (true)
        {
            var next = (root + (value / root)) >> 1;

            if (next >= root)
            {
                return root;
            }

            root = next;
        }
    }
}
