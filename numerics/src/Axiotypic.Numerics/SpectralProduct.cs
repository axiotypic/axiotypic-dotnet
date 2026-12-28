// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

/// <summary>Compensated projections with a wider exponent range for exceptional rows.</summary>
internal static class SpectralProduct
{
    public static Scaled Dot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var dot = -LeastSquares.Difference(0, x, y);
        if (Math.Abs(dot) > DenseMatrix.SmallProductSum && double.IsFinite(dot))
        {
            return new(dot, 0);
        }

        return ExactDot(x, y);
    }

    public static Scaled ExactDot(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        // Keep all 53 bits for a projection that will be divided by σ.
        var (difference, exponent) = Subtract(0, x, y).GetNormalizedSum();
        return new(-difference, exponent);
    }

    public static double Difference(double value, ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var result = LeastSquares.Difference(value, x, y);
        return Math.Abs(result) > DenseMatrix.SmallProductSum && double.IsFinite(result)
            ? result : DenseMatrix.CheckResult(Subtract(value, x, y).GetSum());
    }

    private static ExactProductSum Subtract(double value, ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var sum = new ExactProductSum();
        sum.AddProduct(value, 1);
        for (var i = 0; i < x.Length; i++)
        {
            sum.AddProduct(-x[i], y[i]);
        }

        return sum;
    }

    public static double Combine(ReadOnlySpan<double> vectors, int row, int rows, ReadOnlySpan<Scaled> weights)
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

    private static double CombineExact(ReadOnlySpan<double> vectors, int row, int rows, ReadOnlySpan<Scaled> weights)
    {
        var sum = new ExactProductSum();
        for (var j = 0; j < weights.Length; j++)
        {
            sum.AddProduct(vectors[j * rows + row], weights[j].Value, weights[j].Exponent);
        }

        return DenseMatrix.CheckResult(sum.GetSum());
    }
}
