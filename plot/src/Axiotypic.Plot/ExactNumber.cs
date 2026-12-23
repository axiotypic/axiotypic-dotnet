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

    private readonly BigInteger _numerator;
    private readonly BigInteger _denominator;

    private ExactNumber(BigInteger numerator, BigInteger denominator)
    {
        var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        _numerator = numerator / divisor;
        _denominator = denominator / divisor;
    }

    public bool IsZero => _numerator.IsZero;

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
        BigInteger significand = bits & ((1L << (SignificandBits - 1)) - 1);
        if (exponent > 0)
        {
            // A normal number has a leading one that is not stored.
            significand += 1L << (SignificandBits - 1);
            exponent--;
        }

        exponent += MinExponent;
        significand = bits < 0 ? -significand : significand;
        return exponent >= 0
            ? new(significand << exponent, BigInteger.One)
            : new(significand, BigInteger.One << -exponent);
    }

    /// <summary>Rounds once to the nearest double, with ties to even. A number that is too large gives infinity.</summary>
    public double ToDouble()
    {
        if (IsZero)
        {
            return 0;
        }

        // Keep at most 53 bits, and fewer for a result too small to have them all. The estimate of the exponent can be one
        // too small, and the quotient then has a bit too many.
        var magnitude = BigInteger.Abs(_numerator);
        var exponent = (int)(magnitude.GetBitLength() - _denominator.GetBitLength()) - SignificandBits;
        var (quotient, remainder, divisor) = Divide(magnitude, _denominator, Math.Max(exponent, MinExponent));
        if (quotient.GetBitLength() > SignificandBits)
        {
            (quotient, remainder, divisor) = Divide(magnitude, _denominator, ++exponent);
        }

        var half = (remainder << 1).CompareTo(divisor);
        if (half > 0 || (half == 0 && !quotient.IsEven))
        {
            quotient++;
        }

        var result = Math.ScaleB((double)(long)quotient, Math.Max(exponent, MinExponent));
        return _numerator.Sign < 0 ? -result : result;

        // Divides by a power of two as well.
        static (BigInteger Quotient, BigInteger Remainder, BigInteger Divisor) Divide(
            BigInteger numerator, BigInteger denominator, int exponent)
        {
            var divisor = exponent > 0 ? denominator << exponent : denominator;
            var quotient = BigInteger.DivRem(exponent < 0 ? numerator << -exponent : numerator, divisor, out var remainder);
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

    /// <summary>Returns a tenth of the distance from zero.</summary>
    public ExactNumber TenthOfMagnitude()
    {
        return new(BigInteger.Abs(_numerator), _denominator * 10);
    }

    public int CompareTo(ExactNumber other)
    {
        return (_numerator * other._denominator).CompareTo(other._numerator * _denominator);
    }

    /// <summary>Writes every digit. The number always has a last digit, because no operation here divides by a third.</summary>
    public override string ToString()
    {
        // The denominator is a product of twos and fives. It has fewer of each than it has bits.
        var places = (int)_denominator.GetBitLength() - 1;
        var digits = (BigInteger.Abs(_numerator) * BigInteger.Pow(10, places) / _denominator)
            .ToString(CultureInfo.InvariantCulture)
            .PadLeft(places + 1, '0');
        var fraction = digits[^places..].TrimEnd('0');
        var whole = digits[..^places];
        return $"{(_numerator.Sign < 0 ? "-" : "")}{whole}{(fraction.Length == 0 ? "" : $".{fraction}")}";
    }
}
