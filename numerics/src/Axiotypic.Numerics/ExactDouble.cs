// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>Exact products and differences of finite doubles in units of double.Epsilon.</summary>
internal static class ExactDouble
{
    private const int FractionBits = 52;
    internal const int SubnormalExponent = -1074;

    // Preserve the exact running sum of finite terms before applying a ratio.
    // Two doubles normally suffice. A third scale can matter if the larger
    // terms cancel, for example when a sample leaves a rolling window.
    internal struct FiniteSum
    {
        private double _sum;
        private double _correction;
        private BigInteger? _units;

        public void Add(double value)
        {
            if (!_units.HasValue)
            {
                var sum = _sum + value;
                var error = Roundoff(_sum, value, sum);
                var correction = _correction + error;
                if (double.IsFinite(sum) && Roundoff(_correction, error, correction) == 0)
                {
                    _sum = sum;
                    _correction = correction;
                    return;
                }

                _units = InSubnormalUnits(_sum) + InSubnormalUnits(_correction);
            }

            _units += InSubnormalUnits(value);

            static double Roundoff(double a, double b, double sum) =>
                Math.Abs(a) >= Math.Abs(b) ? (a - sum) + b : (b - sum) + a;
        }

        public readonly double Scale(int numerator, int denominator)
        {
            if (_units is { } units)
            {
                return DivideInSubnormalUnits(units * numerator, denominator);
            }

            var total = _sum + _correction;
            // At subnormal spacing, rounding the factor first can turn
            // a halfway result into a value just above or below the tie.
            if (!double.IsFinite(total) || (numerator != 1 && double.IsSubnormal(total)))
            {
                var exact = InSubnormalUnits(_sum) + InSubnormalUnits(_correction);
                return DivideInSubnormalUnits(exact * numerator, denominator);
            }

            return numerator == 1 ? total / denominator : total * ((double)numerator / denominator);
        }
    }

    // The ratio of the two integers gives the result in units of double.Epsilon.
    internal static double DivideInSubnormalUnits(BigInteger numerator, BigInteger divisor)
    {
        if (numerator.IsZero)
        {
            return 0;
        }

        // The quotient is in units of double.Epsilon. Choose the spacing of its
        // binade, clamping to one unit for subnormal results, then round once to even.
        var negative = numerator.Sign != divisor.Sign;
        numerator = BigInteger.Abs(numerator);
        divisor = BigInteger.Abs(divisor);
        var shift = Math.Max(0, (int)(numerator.GetBitLength() - divisor.GetBitLength()) - FractionBits);
        if (shift > 0 && numerator < (divisor << (shift + FractionBits)))
        {
            shift--;
        }

        divisor <<= shift;
        var significand = BigInteger.DivRem(numerator, divisor, out var remainder);
        var comparison = (remainder << 1).CompareTo(divisor);
        if (comparison > 0 || (comparison == 0 && !significand.IsEven))
        {
            significand++;
        }

        var result = Math.ScaleB((double)significand, shift + SubnormalExponent);
        return negative ? -result : result;
    }

    // Every finite double is an integer multiple of double.Epsilon. Extract the
    // significand before shifting so the intermediate stays in the double range.
    internal static BigInteger InSubnormalUnits(double value)
    {
        if (value == 0)
        {
            return BigInteger.Zero;
        }

        var exponent = Math.Max(SubnormalExponent, Math.ILogB(value) - FractionBits);
        var significand = (long)Math.ScaleB(value, -exponent);
        return (BigInteger)significand << (exponent - SubnormalExponent);
    }
}
