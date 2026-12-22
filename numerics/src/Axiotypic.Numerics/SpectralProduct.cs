// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using static Axiotypic.Numerics.ExactDouble;
using static Axiotypic.Numerics.LeastSquares;

namespace Axiotypic.Numerics;

/// <summary>Compensated projections with a wider exponent range for exceptional rows.</summary>
internal static class SpectralProduct
{
    public static Scaled Dot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var dot = -LeastSquares.Difference(0, x, y);
        if (double.IsNormal(dot))
        {
            return new(dot, 0);
        }

        return ExactDot(x, y);
    }

    public static Scaled ExactDot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var difference = Exact(0, x, y, final: false);
        return new(-difference.Value, difference.Exponent);
    }

    public static double Difference(double value, ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var result = LeastSquares.Difference(value, x, y);
        return double.IsNormal(result) ? result : DenseMatrix.CheckResult(Exact(value, x, y, final: true).Restore());
    }

    private static Scaled Exact(double value, ReadOnlySpan<double> x, ReadOnlySpan<double> y, bool final)
    {
        var sum = InSubnormalUnits(value) << 1074;
        for (var i = 0; i < x.Length; i++)
        {
            if (x[i] != 0 && y[i] != 0)
            {
                sum -= InSubnormalUnits(x[i]) * InSubnormalUnits(y[i]);
            }
        }

        return FromProductUnits(sum, 0, final);
    }

    public static double Combine(double[] vectors, int row, int rows, ReadOnlySpan<Scaled> weights)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var j = 0; j < weights.Length; j++)
        {
            var v = vectors[j * rows + row];
            var w = weights[j];
            var product = v * w.Value;
            if (w.Exponent != 0 || (!double.IsNormal(product) && v != 0 && w.Value != 0))
            {
                return CombineExact(vectors, row, rows, weights);
            }

            sum.Add(product);
            sum.Add(Math.FusedMultiplyAdd(v, w.Value, -product));
        }

        var result = sum.GetSum();
        // Normal products can cancel to a subnormal sum whose rounding
        // depends on product errors smaller than double.Epsilon.
        return double.IsNormal(result) ? result : CombineExact(vectors, row, rows, weights);
    }

    private static double CombineExact(double[] vectors, int row, int rows, ReadOnlySpan<Scaled> weights)
    {
        var exponent = 0;
        foreach (var w in weights)
        {
            exponent = Math.Min(exponent, w.Exponent);
        }

        var sum = BigInteger.Zero;
        for (var j = 0; j < weights.Length; j++)
        {
            var v = vectors[j * rows + row];
            var w = weights[j];
            if (v != 0 && w.Value != 0)
            {
                sum += (InSubnormalUnits(v) * InSubnormalUnits(w.Value)) << (w.Exponent - exponent);
            }
        }

        return DenseMatrix.CheckResult(FromProductUnits(sum, exponent, final: true).Restore());
    }

    // Products are in units of double.Epsilon squared times 2^exponent. Keep
    // 53 bits for a projection that will be divided by σ. For a final result
    // round directly to at least double.Epsilon spacing to avoid double rounding.
    private static Scaled FromProductUnits(BigInteger sum, int exponent, bool final)
    {
        if (sum.IsZero)
        {
            return default;
        }

        var magnitude = BigInteger.Abs(sum);
        var shift = Math.Max(final ? 1074 - exponent : 0, (int)magnitude.GetBitLength() - 53);
        var significand = magnitude >> shift;
        if (shift > 0)
        {
            var tail = magnitude - (significand << shift);
            var half = BigInteger.One << (shift - 1);
            if (tail > half || (tail == half && !significand.IsEven))
            {
                significand++;
            }
        }

        return new(sum.Sign * (double)significand, exponent + shift - 2148);
    }
}
