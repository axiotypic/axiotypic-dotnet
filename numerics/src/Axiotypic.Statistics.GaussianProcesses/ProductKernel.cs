// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// The product of several covariances. Nested products share one list, so their grouping does not affect the result.
internal sealed class ProductKernel : CompositeKernel
{
    private Kernel[]? _factors;

    internal ProductKernel(Kernel left, Kernel right) : base(left, right, product: true)
    {
        // Two factors already form a flat product. Longer chains need a traversal only when used.
        if (left is not ProductKernel && right is not ProductKernel)
        {
            _factors = [left, right];
        }
    }

    private Kernel[] Factors =>
        Volatile.Read(ref _factors) ?? LazyInitializer.EnsureInitialized(ref _factors, Flatten);

    private Kernel[] Flatten() => [.. Terms()];

    internal override bool CanBeNegative => Array.Exists(Factors, factor => factor.CanBeNegative);

    internal override double Maximum
    {
        get
        {
            var product = 1.0;
            foreach (var factor in Factors)
            {
                var maximum = factor.Maximum;
                if (maximum == 0)
                {
                    return 0;
                }

                product = MultiplyBound(product, maximum);
            }

            return product;
        }
    }

    // A later factor can amplify a rounded-down bound. An unknown bound requests the more precise check.
    internal static double MultiplyBound(double product, double factor)
    {
        var next = product * factor;
        return double.IsNormal(next) ? next : double.PositiveInfinity;
    }

    // Combine bounds without evaluating inner products again. Evaluating them here would
    // repeat the exact calculation at every enclosing sum or product.
    private protected override int RowPower(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var total = 0;
        foreach (var factor in Factors)
        {
            total += factor.AmplificationPower(x, y);
        }

        return total;
    }

    // Multiplication keeps the relative error of each factor. So digits are at risk only where a factor has lost some.
    internal override double MaximumCancelable =>
        Array.Exists(Factors, factor => factor.MaximumCancelable != 0) ? double.PositiveInfinity : 0;

    internal override double Cancelable(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var product = 1.0;
        var found = false;
        foreach (var factor in Factors)
        {
            var cancelable = factor.Cancelable(x, y);
            found |= cancelable != 0;
            product = MultiplyBound(product, Math.Abs(factor.Evaluate(x, y)) + cancelable);
        }

        return found ? product : 0;
    }

    internal override bool Cancels(ReadOnlySpan<double> x, ReadOnlySpan<double> y, double scaledCovariance)
    {
        foreach (var factor in Factors)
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
        foreach (var factor in Factors)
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
        if (!TryMultiply(Factors, x, y, out var product))
        {
            // A small factor can lose digits, or round to zero, before a large one lifts it.
            var wide = EvaluateWide(x, y);
            if (wide.Exponent is >= -1075 and < -1022 &&
                CompensatedSum.IsSubnormalMidpoint(wide.Significand, wide.Exponent))
            {
                return RoundedCovariance(x, y);
            }

            if (wide.Exponent > 1024)
            {
                // Far above the overflow midpoint, no rounding of the factors can bring the result back.
                return Math.CopySign(double.PositiveInfinity, wide.Significand);
            }

            product = Scale(wide, 0);
        }

        // A factor rounded to one can hide an overflow, or make a finite result overflow.
        return Math.Abs(product) >= double.MaxValue / 2 ? RoundedCovariance(x, y) : product;
    }

    internal static bool TryMultiply(Kernel[] factors, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        out double product)
    {
        product = 1;
        foreach (var factor in factors)
        {
            var value = factor.Evaluate(x, y);
            product *= value;
            if (!double.IsNormal(value) || !double.IsNormal(product))
            {
                return false;
            }
        }

        return true;
    }

    internal override double EvaluateScaled(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        Scale(EvaluateWide(x, y), CompensatedSum.ScaledPower);

    // Round each multiplication as in Evaluate, deferring only the power of two.
    internal override (double Significand, int Exponent) EvaluateWide(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        // A sum can retry a product at several scales. Beyond three levels, use one exact
        // expansion so that nested retries cannot multiply the work at each level.
        if (Depth > 3)
        {
            return ExactCovariance(x, y).GetNormalizedSum();
        }

        var product = (Significand: 1.0, Exponent: 0);
        foreach (var factor in Factors)
        {
            var (significand, exponent) = factor.EvaluateWide(x, y);
            if (significand == 0)
            {
                return MayAmplify(factor) ? ExactCovariance(x, y).GetNormalizedSum() : default;
            }

            var (next, carry) = Normalize(product.Significand * significand);
            product = (next, product.Exponent + exponent + carry);
        }

        return product;
    }

    // Multiplies whole rows, which lets each factor use vectors.
    internal override bool TryFill(ReadOnlySpan<double> x, in MatrixLanes<double> y, Span<double> row)
    {
        var factors = Factors;
        using var buffer = new PooledBuffer<double>(row.Length);
        var values = buffer.Values;
        if (!factors[0].TryFill(x, y, row))
        {
            return base.TryFill(x, y, row);
        }

        for (var k = 1; k < factors.Length; k++)
        {
            if (!factors[k].TryFill(x, y, values))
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
            if (double.IsNaN(row[j]) || Math.Abs(row[j]) >= double.MaxValue / 2)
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

    // A distance kernel can discard a covariance too small to matter on its own. Only another
    // factor larger than one can lift it. ExactCovariance allows for the size of every other factor.
    private bool MayAmplify(Kernel zero)
    {
        if (!zero.CanTruncate)
        {
            return false;
        }

        foreach (var factor in Factors)
        {
            if (factor != zero && factor.Maximum > 1)
            {
                return true;
            }
        }

        return false;
    }

    internal override bool IsZero(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        foreach (var factor in Factors)
        {
            if (factor.IsZero(x, y))
            {
                return !MayAmplify(factor) || ExactCovariance(x, y).Sign == 0;
            }
        }

        return false;
    }

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0)
    {
        var factors = Factors;
        // A factor is exact to an absolute error, which the other factors multiply. Give it as many more bits as they
        // can add. A bound for all rows keeps equal correlations equal in every column of a row.
        Span<int> powers = factors.Length <= 16 ? stackalloc int[factors.Length] : new int[factors.Length];
        var total = 0;
        for (var k = 0; k < powers.Length; k++)
        {
            powers[k] = factors[k].AmplificationPower(x, y);
            total += powers[k];
        }

        var product = ExactProductSum.FromFixedPoint(1, 0);
        for (var k = 0; k < powers.Length; k++)
        {
            var factor = factors[k].ExactCovariance(x, y, weightPower + total - powers[k]);
            if (factor.Sign == 0)
            {
                return default;
            }

            product.Multiply(factor);
        }

        return product;
    }
}
