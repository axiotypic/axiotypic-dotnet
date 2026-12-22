// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Learning.GaussianProcesses;

// Only for an ambiguous overflow midpoint after the fraction-free solve.
// The quadratic is rational. The logarithms need enough precision to decide
// which side of the midpoint the complete log density lies on.
internal static class LikelihoodBoundary
{
    internal static double Round(int count, ExactProductSum negativeHalfQuadratic, in ExactProductSum determinant)
    {
        // The numerator and the midpoint share the solve's denominator det A.
        // Form their small difference exactly before converting to fixed point.
        var midpoint = new ExactProductSum();
        midpoint.AddProduct(1, 1, 1024);
        midpoint.AddProduct(-1, 1, 970);
        midpoint.Multiply(determinant);
        midpoint.Add(negativeHalfQuadratic);

        var exponent = determinant.MagnitudeExponent;
        var scale = ExactProductSum.FromFixedPoint(1, -exponent);
        for (var bits = 128; bits <= 4096; bits *= 2)
        {
            // Compare twice the remaining margin with log(det A) + n log(2π).
            // Reduce both logs to [1, 2] and combine the powers of two.
            var one = BigInteger.One << bits;
            var mantissa = determinant.DivideToFixedPoint(scale, bits);
            var halfPi = 8 * ArcTanReciprocal(5, one) - 2 * ArcTanReciprocal(239, one);
            var logs = Log(mantissa, one, bits) + count * Log(halfPi, one, bits)
                + (exponent + 2 * count) * Log(2 * one, one, bits);
            var difference = midpoint.DivideToFixedPoint(determinant, bits + 1) - logs;

            // In units of 2^-bits, allow 10 × bits for Machin's formula,
            // 8 × bits per log series and one per division. Each series has
            // fewer than 'bits' terms and log has derivative ≤ 1 on [1, 2].
            var error = 64L * bits * (Math.Abs(exponent) + count + 1);
            if (BigInteger.Abs(difference) > error)
            {
                return difference.Sign > 0 ? -double.MaxValue : double.NegativeInfinity;
            }
        }

        throw new InvalidOperationException("Cannot resolve the log marginal likelihood at the overflow midpoint.");
    }

    // log x = 2 atanh(z) with z = (x − 1)/(x + 1) ≤ 1/3. Each multiplication
    // by z² contracts any accumulated truncation error by at least a factor of nine.
    private static BigInteger Log(BigInteger x, BigInteger one, int bits)
    {
        var term = ((x - one) << bits) / (x + one);
        var square = (term * term) >> bits;
        var sum = BigInteger.Zero;
        for (var k = 1; !term.IsZero; k += 2)
        {
            sum += term / k;
            term = (term * square) >> bits;
        }

        return 2 * sum;
    }

    // atan(1/d) = 1/d − 1/(3d³) + 1/(5d⁵) − … . Integer division truncates
    // toward zero, so each signed term loses less than one fixed-point unit.
    private static BigInteger ArcTanReciprocal(int d, BigInteger one)
    {
        var term = one / d;
        var sum = BigInteger.Zero;
        for (var k = 1; !term.IsZero; k += 2)
        {
            sum += term / k;
            term /= -(d * d);
        }

        return sum;
    }
}
