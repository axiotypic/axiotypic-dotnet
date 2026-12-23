// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>
/// Exact sums of finite doubles, and conversion to and from whole multiples of <see cref="double.Epsilon"/>.
/// </summary>
internal static class ExactDouble
{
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
                var error = FloatingPointSummation<double>.RoundingError(_sum, value, sum);
                var correction = _correction + error;
                if (double.IsFinite(sum)
                    && FloatingPointSummation<double>.RoundingError(_correction, error, correction) == 0)
                {
                    _sum = sum;
                    _correction = correction;
                    return;
                }

                _units = InSubnormalUnits(_sum) + InSubnormalUnits(_correction);
            }

            _units += InSubnormalUnits(value);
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

    // The ratio of the two integers gives the result in units of double.Epsilon. Round it once.
    internal static double DivideInSubnormalUnits(BigInteger numerator, BigInteger divisor) =>
        ExactProductSum.FromFixedPoint(numerator, -SubnormalExponent)
            .GetSum(ExactProductSum.FromFixedPoint(divisor, 0));

    // Every finite double is an integer multiple of double.Epsilon.
    internal static BigInteger InSubnormalUnits(double value)
    {
        if (value == 0)
        {
            return BigInteger.Zero;
        }

        var significand = ExactProductSum.Significand(value, out var exponent);
        return (BigInteger)significand << (exponent - SubnormalExponent);
    }
}
