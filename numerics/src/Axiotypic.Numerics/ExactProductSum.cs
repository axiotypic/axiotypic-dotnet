// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

// For exceptional rows where scaling all terms together would discard small products.
// Inputs must be finite, and the optional divisor must be nonzero.
internal struct ExactProductSum
{
    private const int FractionBits = 52;
    private const int SubnormalExponent = ExactDouble.SubnormalExponent;

    private BigInteger _sum;
    private int _exponent;

    // Either difference can overflow even when the slope fits.
    internal static double Slope(double x0, double x1, double y0, double y1) =>
        Difference(y1, y0).GetSum(Difference(x1, x0));

    internal static ExactProductSum Difference(double left, double right)
    {
        var difference = new ExactProductSum();
        difference.AddProduct(left, 1);
        difference.AddProduct(right, -1);
        return difference;
    }

    // Accumulate x * y * 2^exponent exactly, using the finest spacing seen so far.
    internal void AddProduct(double x, double y, int exponent = 0)
    {
        if (x == 0 || y == 0)
        {
            return;
        }

        var left = Significand(x, out var xExponent);
        var right = Significand(y, out var yExponent);
        Add((BigInteger)left * right, exponent + xExponent + yExponent);
    }

    internal void Add(in ExactProductSum other) => Add(other._sum, other._exponent);

    // Add numerator / denominator to this / divisor, keeping the result in
    // this / divisor. Start with divisor = 1. Retain powers of two in the
    // binary exponent so the divisor only grows to the LCM of the odd parts.
    internal void AddQuotient(in ExactProductSum numerator, in ExactProductSum denominator, ref BigInteger divisor)
    {
        if (numerator._sum.IsZero)
        {
            return;
        }

        var shift = (int)BigInteger.TrailingZeroCount(denominator._sum);
        var odd = denominator._sum >> shift;
        var exponent = numerator._exponent - denominator._exponent - shift;
        if (odd == divisor)
        {
            Add(numerator._sum, exponent);
            return;
        }

        if (divisor.IsOne)
        {
            // Keep the digits of the denominator, which many sums can share, rather than a product with one.
            _sum *= odd;
            Add(numerator._sum, exponent);
            divisor = odd;
            return;
        }

        var gcd = BigInteger.GreatestCommonDivisor(divisor, odd);
        var term = numerator._sum * (divisor / gcd);
        var scale = odd / gcd;
        _sum *= scale;
        Add(term, exponent);
        divisor *= scale;
    }

    internal void AddMagnitude(in ExactProductSum other) => Add(BigInteger.Abs(other._sum), other._exponent);

    internal readonly int Sign => _sum.Sign;

    // Like Math.ILogB, including its sentinel for zero, without narrowing the exponent.
    internal readonly int MagnitudeExponent => _sum.IsZero
        ? int.MinValue : _exponent + (int)BigInteger.Abs(_sum).GetBitLength() - 1;

    // The storage that the digits need, for bounding a cache of sums.
    internal readonly int ByteCount => _sum.GetByteCount();

    private void Add(BigInteger value, int exponent)
    {
        if (value.IsZero)
        {
            return;
        }

        if (_sum.IsZero)
        {
            _sum = value;
            _exponent = exponent;
            return;
        }

        if (exponent < _exponent)
        {
            _sum <<= _exponent - exponent;
            _exponent = exponent;
        }

        _sum += value << (exponent - _exponent);
    }

    // Apply a common factor × 2^exponent before rounding or narrowing the exponent.
    internal void Multiply(double factor, int exponent = 0)
    {
        if (_sum.IsZero)
        {
            return;
        }

        if (factor == 0)
        {
            this = default;
            return;
        }

        if (factor != 1)
        {
            _sum *= Significand(factor, out var shift);
            _exponent += shift;
        }

        _exponent += exponent;
    }

    internal void Multiply(in ExactProductSum other)
    {
        _sum *= other._sum;
        _exponent += other._exponent;
    }

    // Fraction-free elimination divides a difference of products by an earlier
    // pivot. The quotient is another minor, hence an exact binary fraction.
    // Keep powers of two in the exponent so successive pivots stay compact.
    internal void DivideExact(in ExactProductSum divisor)
    {
        ArgumentOutOfRangeException.ThrowIfZero(divisor._sum, nameof(divisor));
        if (_sum.IsZero)
        {
            return;
        }

        var left = (int)BigInteger.TrailingZeroCount(_sum);
        var right = (int)BigInteger.TrailingZeroCount(divisor._sum);
        var quotient = BigInteger.DivRem(_sum >> left, divisor._sum >> right, out var remainder);
        if (!remainder.IsZero)
        {
            throw new InvalidOperationException("The quotient cannot be represented as an exact binary fraction.");
        }

        _exponent += left - right - divisor._exponent;
        _sum = quotient;
    }

    // Truncate the scaled quotient toward zero, without rounding either
    // operand to double first. The divisor must be nonzero.
    internal readonly BigInteger DivideToFixedPoint(in ExactProductSum divisor, int fractionalBits)
    {
        var shift = _exponent - divisor._exponent + fractionalBits;
        return shift >= 0 ? (_sum << shift) / divisor._sum : _sum / (divisor._sum << -shift);
    }

    // The same value as an odd integer times a power of two, or two zeros. Equal
    // values give equal parts, whatever steps produced them.
    internal readonly (BigInteger Odd, int Exponent) GetOddPart()
    {
        if (_sum.IsZero)
        {
            return default;
        }

        var shift = (int)BigInteger.TrailingZeroCount(_sum);
        return (_sum >> shift, _exponent + shift);
    }

    internal static ExactProductSum FromFixedPoint(BigInteger value, int fractionalBits) =>
        new() { _sum = value, _exponent = -fractionalBits };

    internal readonly double GetSum(double divisor = 1)
    {
        var (value, exponent) = Round(divisor, allowSubnormals: true);
        return Math.ScaleB(value, exponent);
    }

    // Neither operand needs to fit in a double. Round only the final quotient.
    internal readonly double GetSum(in ExactProductSum divisor)
    {
        var (value, exponent) = Round(divisor._sum, divisor._exponent, allowSubnormals: true);
        return Math.ScaleB(value, exponent);
    }

    // Keep all 53 significant bits even outside the double exponent range.
    internal readonly (double Significand, int Exponent) GetNormalizedSum(double divisor = 1)
    {
        var (value, exponent) = Round(divisor, allowSubnormals: false);
        if (value == 0)
        {
            return default;
        }

        var shift = Math.ILogB(value);
        return (Math.ScaleB(value, -shift), exponent + shift);
    }

    private readonly (double Value, int Exponent) Round(double divisor, bool allowSubnormals)
        // Zero needs no divisor, and converting one to a BigInteger allocates.
        => _sum.IsZero ? default : Round(Significand(divisor, out var exponent), exponent, allowSubnormals);

    private readonly (double Value, int Exponent) Round(BigInteger divisor, int divisorExponent, bool allowSubnormals)
    {
        if (_sum.IsZero)
        {
            return default;
        }

        var negative = _sum.Sign != divisor.Sign;
        var numerator = BigInteger.Abs(_sum);
        var denominator = BigInteger.Abs(divisor);
        var exponent = _exponent - divisorExponent;

        // The bit lengths give the quotient's leading bit to within one position.
        var leading = (int)(numerator.GetBitLength() - denominator.GetBitLength());
        if (leading >= 0 ? numerator < (denominator << leading) : (numerator << -leading) < denominator)
        {
            leading--;
        }

        var spacing = exponent + leading - FractionBits;
        if (allowSubnormals)
        {
            spacing = Math.Max(SubnormalExponent, spacing);
        }

        // Round once to the nearest even multiple of 2^spacing.
        if (exponent > spacing)
        {
            numerator <<= exponent - spacing;
        }
        else
        {
            denominator <<= spacing - exponent;
        }

        var significand = BigInteger.DivRem(numerator, denominator, out var remainder);
        var comparison = (remainder << 1).CompareTo(denominator);
        if (comparison > 0 || (comparison == 0 && !significand.IsEven))
        {
            significand++;
        }

        var result = (double)significand;
        return (negative ? -result : result, spacing);
    }

    // The value is the result times 2^exponent. It must be finite and nonzero.
    internal static long Significand(double value, out int exponent)
    {
        exponent = Math.Max(SubnormalExponent, Math.ILogB(value) - FractionBits);
        return (long)Math.ScaleB(value, -exponent);
    }
}
