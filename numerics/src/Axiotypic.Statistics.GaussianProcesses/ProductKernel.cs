// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// The product of several covariances. Nested products share one list, so their grouping does not affect the result.
internal sealed class ProductKernel : Kernel
{
    private readonly Kernel[] _factors;

    internal ProductKernel(Kernel left, Kernel right)
    {
        _factors = [.. Factors(left), .. Factors(right)];
        LeastColumns = Math.Max(left.LeastColumns, right.LeastColumns);
        FeatureNames = CombineNames(left, right);

        static Kernel[] Factors(Kernel kernel) => kernel is ProductKernel product ? product._factors : [kernel];
    }

    public override IReadOnlyList<string> FeatureNames { get; }

    internal override int LeastColumns { get; }

    internal override bool CanBeNegative => Array.Exists(_factors, factor => factor.CanBeNegative);

    internal override double Maximum
    {
        get
        {
            var product = 1.0;
            foreach (var factor in _factors)
            {
                product *= factor.Maximum;
            }

            return Math.Max(product, double.Epsilon);
        }
    }

    // Multiplication keeps the relative error of each factor. So digits are at risk only where a factor has lost some.
    internal override double MaximumCancelable =>
        Array.Exists(_factors, factor => factor.MaximumCancelable != 0) ? double.PositiveInfinity : 0;

    internal override double Cancelable(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var product = 1.0;
        var found = false;
        foreach (var factor in _factors)
        {
            var cancelable = factor.Cancelable(x, y);
            found |= cancelable != 0;
            product *= Math.Abs(factor.Evaluate(x, y)) + cancelable;
        }

        return found ? product : 0;
    }

    internal override bool Cancels(ReadOnlySpan<double> x, ReadOnlySpan<double> y, double scaledCovariance)
    {
        foreach (var factor in _factors)
        {
            var scaled = Scale(factor.EvaluateWide(x, y), CompensatedSum.ScaledPower);
            // A factor too large for this test can still have lost digits.
            if (!double.IsFinite(scaled) || factor.Cancels(x, y, scaled))
            {
                return true;
            }
        }

        return false;
    }

    internal override bool TryGetVariance(out ExactProductSum variance)
    {
        variance = ExactProductSum.FromFixedPoint(1, 0);
        foreach (var factor in _factors)
        {
            if (!factor.TryGetVariance(out var value))
            {
                variance = default;
                return false;
            }

            variance.Multiply(value);
        }

        return true;
    }

    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var product = 1.0;
        foreach (var factor in _factors)
        {
            var value = factor.Evaluate(x, y);
            product *= value;
            if (!double.IsNormal(value) || !double.IsNormal(product))
            {
                // A small factor can lose digits, or round to zero, before a large one lifts it.
                return Scale(EvaluateWide(x, y), 0);
            }
        }

        return product;
    }

    internal override double EvaluateScaled(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        Scale(EvaluateWide(x, y), CompensatedSum.ScaledPower);

    // The significands round as the values in Evaluate do, so a normal result has the same bits.
    internal override (double Significand, int Exponent) EvaluateWide(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var product = (Significand: 1.0, Exponent: 0);
        foreach (var factor in _factors)
        {
            var (significand, exponent) = factor.EvaluateWide(x, y);
            if (significand == 0)
            {
                return default;
            }

            var (next, carry) = Normalize(product.Significand * significand);
            product = (next, product.Exponent + exponent + carry);
        }

        return product;
    }

    // Multiplies whole rows, which lets each factor use vectors.
    internal override bool TryFill(ReadOnlySpan<double> x, in MatrixLanes<double> y, Span<double> row)
    {
        var rented = ArrayPool<double>.Shared.Rent(row.Length);
        try
        {
            var values = rented.AsSpan(0, row.Length);
            if (!_factors[0].TryFill(x, y, row))
            {
                return base.TryFill(x, y, row);
            }

            for (var k = 1; k < _factors.Length; k++)
            {
                if (!_factors[k].TryFill(x, y, values))
                {
                    return base.TryFill(x, y, row);
                }

                for (var j = 0; j < row.Length; j++)
                {
                    // Mark a product that needs more range. A later factor cannot remove the mark.
                    var product = row[j] * values[j];
                    row[j] = double.IsNormal(row[j]) && double.IsNormal(values[j]) && double.IsNormal(product)
                        ? product : double.NaN;
                }
            }

            for (var j = 0; j < row.Length; j++)
            {
                if (double.IsNaN(row[j]))
                {
                    row[j] = Evaluate(x, y.Get(j));
                    if (!double.IsFinite(row[j]))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        finally
        {
            ArrayPool<double>.Shared.Return(rented);
        }
    }

    // One factor below its own limit makes the product negligible too, relative to the other factors.
    internal override bool IsZero(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        foreach (var factor in _factors)
        {
            if (factor.IsZero(x, y))
            {
                return true;
            }
        }

        return false;
    }

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0)
    {
        // A factor is exact to an absolute error, which the other factors multiply. Give it as many more bits as they
        // can add. A bound for all rows keeps equal correlations equal in every column of a row.
        Span<int> powers = _factors.Length <= 16 ? stackalloc int[_factors.Length] : new int[_factors.Length];
        var total = 0;
        for (var k = 0; k < powers.Length; k++)
        {
            var maximum = _factors[k].Maximum;
            var power = double.IsFinite(maximum) ? Math.ILogB(maximum) : _factors[k].EvaluateWide(x, y).Exponent;
            powers[k] = Math.Max(0, power + 1);
            total += powers[k];
        }

        var product = ExactProductSum.FromFixedPoint(1, 0);
        for (var k = 0; k < powers.Length; k++)
        {
            var factor = _factors[k].ExactCovariance(x, y, weightPower + total - powers[k]);
            if (factor.Sign == 0)
            {
                return default;
            }

            product.Multiply(factor);
        }

        return product;
    }
}
