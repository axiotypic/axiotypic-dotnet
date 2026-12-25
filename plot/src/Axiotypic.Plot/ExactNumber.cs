// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;

namespace Axiotypic.Plot;

/// <summary>A finite number held as a fraction in lowest terms, so nothing is rounded.</summary>
/// <remarks>
/// It compares limits that come from different number types, and does arithmetic on them that cannot overflow. An integer, a
/// decimal and a finite floating-point number each have an exact fraction.
/// </remarks>
internal readonly record struct ExactNumber : IComparable<ExactNumber>
{
    private const int SignificandBits = 53;
    private const int MinExponent = -1074;

    // The digits of decimal.MaxValue, which fill 96 bits.
    private static readonly BigInteger _largestDigits = (BigInteger.One << 96) - 1;

    private readonly BigInteger _numerator;
    private readonly BigInteger _denominator;

    /// <summary>Takes a positive denominator.</summary>
    private ExactNumber(BigInteger numerator, BigInteger denominator)
    {
        // Most fractions are integers or already in lowest terms, and dividing by one is slow.
        var divisor = denominator.IsOne ? BigInteger.One : BigInteger.GreatestCommonDivisor(numerator, denominator);
        (_numerator, _denominator) = divisor.IsOne ? (numerator, denominator) : (numerator / divisor, denominator / divisor);
    }

    public bool IsZero => _numerator.IsZero;

    /// <summary>Gets -1, 0 or 1.</summary>
    public int Sign => _numerator.Sign;

    public static ExactNumber FromInteger(BigInteger value)
    {
        return new(value, BigInteger.One);
    }

    public static ExactNumber FromDecimal(decimal value)
    {
        Span<int> parts = stackalloc int[4];
        decimal.GetBits(value, parts);
        var digits = ((BigInteger)(uint)parts[2] << 64) | ((BigInteger)(uint)parts[1] << 32) | (uint)parts[0];
        var scale = (parts[3] >> 16) & 0xFF;
        return new(decimal.IsNegative(value) ? -digits : digits, BigInteger.Pow(10, scale));
    }

    /// <summary>Keeps every bit of a finite value. The smaller binary types all fit in a double.</summary>
    public static ExactNumber FromDouble(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Only a finite number has an exact value.");
        }

        var bits = BitConverter.DoubleToInt64Bits(value);
        var exponent = (int)((bits >> (SignificandBits - 1)) & 0x7FF);
        var significand = bits & ((1L << (SignificandBits - 1)) - 1);
        if (exponent > 0)
        {
            // A normal number has a leading one that is not stored.
            significand += 1L << (SignificandBits - 1);
            exponent--;
        }

        if (significand == 0)
        {
            return FromInteger(0);
        }

        // Only a two can divide both parts of the fraction, so taking out the twos here leaves nothing to reduce.
        var twos = BitOperations.TrailingZeroCount(significand);
        exponent += MinExponent + twos;
        BigInteger digits = bits < 0 ? -(significand >> twos) : significand >> twos;
        return exponent >= 0
            ? new(digits << exponent, BigInteger.One)
            : new(digits, BigInteger.One << -exponent);
    }

    /// <summary>Returns ten to a power, which can be negative.</summary>
    public static ExactNumber PowerOfTen(int exponent)
    {
        var power = BigInteger.Pow(10, Math.Abs(exponent));
        return exponent < 0 ? new(BigInteger.One, power) : new(power, BigInteger.One);
    }

    /// <summary>Finds the power of ten where 10ⁿ ≤ this &lt; 10ⁿ⁺¹. The number must be positive.</summary>
    /// <remarks>
    /// A logarithm can differ in its last digit between platforms, which moves a number beside a power of ten to the wrong
    /// side. This compares with exact powers instead.
    /// </remarks>
    public int FloorLog10()
    {
        // One bit is about 0.30103 digits. This only chooses where to start looking.
        var bits = _numerator.GetBitLength() - _denominator.GetBitLength();
        var exponent = checked((int)(bits * 30103 / 100000));
        while (CompareTo(PowerOfTen(exponent)) < 0)
        {
            exponent--;
        }

        while (CompareTo(PowerOfTen(exponent + 1)) >= 0)
        {
            exponent++;
        }

        return exponent;
    }

    /// <summary>Returns the largest integer that is not above this number.</summary>
    public BigInteger Floor()
    {
        var quotient = BigInteger.DivRem(_numerator, _denominator, out var remainder);
        return remainder.Sign < 0 ? quotient - 1 : quotient;
    }

    /// <summary>Returns the smallest integer that is not below this number.</summary>
    public BigInteger Ceiling()
    {
        var quotient = BigInteger.DivRem(_numerator, _denominator, out var remainder);
        return remainder.Sign > 0 ? quotient + 1 : quotient;
    }

    /// <summary>Rounds once to the nearest double, with ties to even. A number that is too large gives infinity.</summary>
    public double ToDouble()
    {
        return ToFloat(SignificandBits, MinExponent);
    }

    /// <summary>
    /// Rounds once to the nearest number of a binary format, with ties to even. Every format here fits in a double. A number that
    /// is too large gives infinity, or a number past the largest of a smaller format.
    /// </summary>
    /// <param name="significandBits">The bits of a number, with the leading one.</param>
    /// <param name="minExponent">The power of two of the smallest number.</param>
    public double ToFloat(int significandBits, int minExponent)
    {
        return Round(_numerator, _denominator, significandBits, minExponent);
    }

    /// <summary>Rounds once to the nearest integer, with ties to even.</summary>
    public BigInteger ToInteger()
    {
        return Divide(_numerator, _denominator);
    }

    /// <summary>Rounds once to the nearest decimal, with ties to even. It has no zeros at the end.</summary>
    /// <exception cref="OverflowException">The number is too large for a decimal.</exception>
    public decimal ToDecimal()
    {
        // A decimal is a whole number of 96 bits that stands for that many tenths, hundredths and so on. Use the smallest unit that
        // the bits allow.
        for (var scale = 28; ; scale--)
        {
            var scaled = BigInteger.Abs(_numerator) * BigInteger.Pow(10, scale);
            var digits = Divide(scaled, _denominator);
            if (digits > _largestDigits)
            {
                if (scale == 0)
                {
                    throw new OverflowException("The number is too large for a Decimal.");
                }

                // The largest digits end in a 5, so the next number that a larger unit can write is 5 further on. A number less than
                // halfway there is still nearest to the largest digits. A tie goes to the other one, which is even.
                if (scaled << 1 >= ((_largestDigits << 1) + 5) * _denominator)
                {
                    continue;
                }

                digits = _largestDigits;
            }

            while (scale > 0 && (digits % 10).IsZero)
            {
                digits /= 10;
                scale--;
            }

            var bits = (UInt128)digits;
            return new((int)(uint)bits, (int)(uint)(bits >> 32), (int)(uint)(bits >> 64), _numerator.Sign < 0, (byte)scale);
        }
    }

    /// <summary>Finds the short forms of this number.</summary>
    public ShortNumber ToShort()
    {
        var rounded = ToDouble();
        var isDouble = double.IsFinite(rounded) && FromDouble(rounded) == this;
        var count = BigInteger.DivRem(_numerator * ShortNumber.One, _denominator, out var remainder);
        return new(
            isDouble ? rounded : null,
            remainder.IsZero && count.GetBitLength() <= ShortNumber.MaxBits ? (Int128)count : null);
    }

    /// <summary>
    /// Returns how far this number is from the start of a range, as a share of its width. It rounds once, to the nearest double.
    /// </summary>
    /// <remarks>It gives the same bits as the operators and <see cref="ToDouble"/>, and is faster for one number of many.</remarks>
    /// <param name="start">The start of the range.</param>
    /// <param name="width">The width of the range, which is positive.</param>
    public double ToShare(ExactNumber start, ExactNumber width)
    {
        // Leave the fraction as it is. Reducing it takes most of the time and does not change the result.
        var distance = (_numerator * start._denominator) - (start._numerator * _denominator);
        return Round(distance * width._denominator, _denominator * start._denominator * width._numerator, SignificandBits, MinExponent);
    }

    private static BigInteger Divide(BigInteger dividend, BigInteger divisor)
    {
        var quotient = BigInteger.DivRem(BigInteger.Abs(dividend), divisor, out var remainder);
        var half = (remainder << 1).CompareTo(divisor);
        quotient += half > 0 || (half == 0 && !quotient.IsEven) ? 1 : 0;
        return dividend.Sign < 0 ? -quotient : quotient;
    }

    private static double Round(BigInteger numerator, BigInteger denominator, int significandBits, int minExponent)
    {
        if (numerator.IsZero)
        {
            return 0;
        }

        // Keep at most the bits of the format, and fewer for a result too small to have them all. The estimate of the exponent can be one
        // too small, and the quotient then has a bit too many.
        var magnitude = BigInteger.Abs(numerator);
        var exponent = (int)(magnitude.GetBitLength() - denominator.GetBitLength()) - significandBits;
        var (quotient, remainder, divisor) = DivideScaled(magnitude, denominator, Math.Max(exponent, minExponent));
        if (quotient.GetBitLength() > significandBits)
        {
            (quotient, remainder, divisor) = DivideScaled(magnitude, denominator, ++exponent);
        }

        var half = (remainder << 1).CompareTo(divisor);
        if (half > 0 || (half == 0 && !quotient.IsEven))
        {
            quotient++;
        }

        var result = Math.ScaleB((double)(long)quotient, Math.Max(exponent, minExponent));
        return numerator.Sign < 0 ? -result : result;

        // Divides by a power of two as well.
        static (BigInteger Quotient, BigInteger Remainder, BigInteger Divisor) DivideScaled(
            BigInteger dividend, BigInteger divisor, int exponent)
        {
            divisor = exponent > 0 ? divisor << exponent : divisor;
            var quotient = BigInteger.DivRem(exponent < 0 ? dividend << -exponent : dividend, divisor, out var remainder);
            return (quotient, remainder, divisor);
        }
    }

    public static ExactNumber operator +(ExactNumber left, ExactNumber right)
    {
        return new(
            (left._numerator * right._denominator) + (right._numerator * left._denominator),
            left._denominator * right._denominator);
    }

    public static ExactNumber operator -(ExactNumber left, ExactNumber right)
    {
        return new(
            (left._numerator * right._denominator) - (right._numerator * left._denominator),
            left._denominator * right._denominator);
    }

    public static ExactNumber operator *(ExactNumber left, ExactNumber right)
    {
        return new(left._numerator * right._numerator, left._denominator * right._denominator);
    }

    /// <summary>Divides without rounding. The result can be a number that decimal digits cannot write, such as a third.</summary>
    /// <exception cref="DivideByZeroException"><paramref name="right"/> is zero.</exception>
    public static ExactNumber operator /(ExactNumber left, ExactNumber right)
    {
        if (right.IsZero)
        {
            throw new DivideByZeroException();
        }

        var (numerator, denominator) = (left._numerator * right._denominator, left._denominator * right._numerator);
        return denominator.Sign < 0 ? new(-numerator, -denominator) : new(numerator, denominator);
    }

    /// <summary>Returns a tenth of the distance from zero.</summary>
    public ExactNumber TenthOfMagnitude()
    {
        return new(BigInteger.Abs(_numerator), _denominator * 10);
    }

    public int CompareTo(ExactNumber other)
    {
        return (_numerator * other._denominator).CompareTo(other._numerator * _denominator);
    }

    /// <summary>Writes every digit. A number from a division that has no last digit, such as a third, is written as a fraction.</summary>
    public override string ToString()
    {
        // A denominator with a last digit is a product of twos and fives. It has fewer of each than it has bits.
        var places = (int)_denominator.GetBitLength() - 1;
        var scaled = BigInteger.DivRem(BigInteger.Abs(_numerator) * BigInteger.Pow(10, places), _denominator, out var remainder);
        if (!remainder.IsZero)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{_numerator}/{_denominator}");
        }

        var digits = scaled
            .ToString(CultureInfo.InvariantCulture)
            .PadLeft(places + 1, '0');
        var fraction = digits[^places..].TrimEnd('0');
        var whole = digits[..^places];
        return $"{(_numerator.Sign < 0 ? "-" : "")}{whole}{(fraction.Length == 0 ? "" : $".{fraction}")}";
    }
}
