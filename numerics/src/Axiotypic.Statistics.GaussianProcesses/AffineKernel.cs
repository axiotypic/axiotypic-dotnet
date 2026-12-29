// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// For independent random slopes and an independent intercept, the covariance is
// linearVariance × dot(x, y) + constantVariance. Here linearVariance is the variance of each
// slope and constantVariance is the variance of the intercept.
internal sealed class AffineKernel : Kernel
{
    // The error of a rounded product is a double if the product is at least this large: 2^-969.
    private const double ExactErrorLimit = 2.0041683600089728E-292;

    // The sum of several variances can need more bits, or more range, than a double.
    private readonly ExactProductSum _exactLinear;
    private readonly ExactProductSum _exactConstant;
    private readonly double _linear;
    private readonly double _constant;
    // Exact minus rounded. Zero unless several variances were added.
    private readonly double _linearError;
    private readonly double _constantError;

    internal AffineKernel(double linearVariance, double constantVariance)
    {
        _exactLinear.AddProduct(linearVariance, 1);
        _exactConstant.AddProduct(constantVariance, 1);
        (_linear, _constant) = (linearVariance, constantVariance);
    }

    private AffineKernel(in ExactProductSum linear, in ExactProductSum constant)
    {
        (_exactLinear, _exactConstant) = (linear, constant);
        (_linear, _constant) = (linear.GetSum(), constant.GetSum());
        (_linearError, _constantError) = (RoundingError(linear, _linear), RoundingError(constant, _constant));
    }

    internal AffineKernel Combine(AffineKernel other)
    {
        var linear = _exactLinear;
        linear.Add(other._exactLinear);
        var constant = _exactConstant;
        constant.Add(other._exactConstant);
        return new AffineKernel(linear, constant);
    }

    internal override bool TryGetAffineParameters(out double linearVariance, out double constantVariance)
    {
        var representable = double.IsFinite(_linear) && double.IsFinite(_constant);
        (linearVariance, constantVariance) = representable ? (_linear, _constant) : default;
        return representable;
    }

    internal override bool TryGetExactAffineParameters(out ExactProductSum linearVariance,
        out ExactProductSum constantVariance)
    {
        (linearVariance, constantVariance) = (_exactLinear, _exactConstant);
        return true;
    }

    internal override bool TryGetVariance(out ExactProductSum variance)
    {
        variance = _exactConstant;
        return _exactLinear.Sign == 0;
    }

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0)
    {
        if (_linear == 0)
        {
            return _exactConstant;
        }

        var sum = ExactDotProduct.Compute(x, y);
        sum.Multiply(_exactLinear);
        sum.Add(_exactConstant);
        return sum;
    }

    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        TryAccumulate(x, y, out var sum, out var lost) && sum.TryGetSum(lost, out var result)
            ? result : RoundedCovariance(x, y);

    // Starts a sum with the covariance, after rounding its exact value once.
    internal CompensatedSum AccumulateExact(ReadOnlySpan<double> x, ReadOnlySpan<double> y, out double lost)
    {
        lost = 0;
        var sum = new CompensatedSum();
        var exact = ExactCovariance(x, y);
        var rounded = exact.GetSum();
        if (rounded == 0 || double.IsSubnormal(rounded))
        {
            exact.Multiply(1, CompensatedSum.ScaledPower);
            lost = sum.AddScaled(exact.GetSum());
        }
        else
        {
            sum.Add(rounded);
        }

        return sum;
    }

    // Starts a sum with the constant and one product per column. The caller must test the sum
    // for cancellation. Returns false if a coefficient or a product is not finite.
    internal bool TryAccumulate(ReadOnlySpan<double> x, ReadOnlySpan<double> y, out CompensatedSum sum,
        out double lost)
    {
        (sum, lost) = (default, 0);
        if (!TryGetAffineParameters(out var variance, out var constant))
        {
            return false;
        }

        // The loop is faster on locals than on the output parameters.
        var total = new CompensatedSum();
        double totalLost = 0;
        total.Add(constant, _constantError);
        if (variance == 0)
        {
            sum = total;
            return true;
        }

        const int shift = CompensatedSum.ScaledPower;
        for (var k = 0; k < x.Length; k++)
        {
            var a = x[k];
            var b = y[k];
            // Shrink the larger factor or enlarge the smaller one before multiplying.
            // The unscaled product can overflow or underflow even for a normal covariance.
            if (variance != 1 && (variance < 1) == (Math.Abs(a) < Math.Abs(b)))
            {
                (a, b) = (b, a);
            }

            var (scale, scaleError) = (variance, _linearError);
            var scaled = scale * a;
            if (scale != 1 && scaled != 0 && Math.Abs(scaled) < ExactErrorLimit && Math.Abs(b) > 1)
            {
                // A small intermediate, or its rounding error, can lose significant bits
                // before multiplication by a large b. Transfer an exact power of two
                // from b to the variance.
                (scale, scaleError) = (Math.ScaleB(scale, shift), Math.ScaleB(scaleError, shift));
                b = Math.ScaleB(b, -shift);
            }

            var (product, error) = Multiply(scale, scaleError, a, b);
            if (Math.Abs(product) >= ExactErrorLimit)
            {
                if (!double.IsFinite(product))
                {
                    // The canceling term may come later in the row.
                    return false;
                }

                total.Add(product, error);
            }
            else if (a != 0 && b != 0)
            {
                // The product or its error is below the normal range. Repeat in larger units.
                if (scale <= 1)
                {
                    (scale, scaleError) = (Math.ScaleB(scale, shift), Math.ScaleB(scaleError, shift));
                }
                else
                {
                    a = Math.ScaleB(a, shift);
                }

                (product, error) = Multiply(scale, scaleError, a, b);
                totalLost += total.AddScaled(product) + error;
            }
        }

        (sum, lost) = (total, totalLost);
        return true;
    }

    // Returns scale × a × b. A small systematic error across many columns can make proportional
    // rows appear independent, so also recover the error of the scale and of both products.
    private static (double Product, double Error) Multiply(double scale, double scaleError, double a, double b)
    {
        var scaled = scale * a;
        var product = scaled * b;
        var error = Math.FusedMultiplyAdd(scaled, b, -product);
        if (scale != 1 || scaleError != 0)
        {
            var scaledError = Math.FusedMultiplyAdd(scaleError, a, Math.FusedMultiplyAdd(scale, a, -scaled));
            error = Math.FusedMultiplyAdd(scaledError, b, error);
        }

        return (product, error);
    }

    private static double RoundingError(ExactProductSum exact, double rounded)
    {
        if (!double.IsFinite(rounded))
        {
            return 0;
        }

        exact.AddProduct(-rounded, 1);
        return exact.GetSum();
    }
}
