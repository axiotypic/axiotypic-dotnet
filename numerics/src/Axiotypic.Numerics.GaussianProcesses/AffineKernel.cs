// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.GaussianProcesses;

// linearVariance × dot(x, y) + constantVariance. A sum of constant and linear kernels is one
// of these, so it evaluates one compensated dot product however many terms it has.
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

    public override bool TryGetAffineParameters(out double linearVariance, out double constantVariance)
    {
        var representable = double.IsFinite(_linear) && double.IsFinite(_constant);
        (linearVariance, constantVariance) = representable ? (_linear, _constant) : default;
        return representable;
    }

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0)
    {
        if (_linear == 0)
        {
            return _exactConstant;
        }

        var sum = ExactDotProduct.Compute(x, y, CancellationToken.None);
        sum.Multiply(_exactLinear);
        sum.Add(_exactConstant);
        return sum;
    }

    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        if (!TryGetAffineParameters(out var variance, out var constant))
        {
            return RoundedCovariance(x, y);
        }

        if (variance == 0)
        {
            return constant;
        }

        const int shift = 512;
        var sum = new CompensatedSum(constant);
        double tinyErrors = 0;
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

            // A small systematic error across many columns can make proportional rows
            // appear independent. Recover both product errors and the sum error.
            var scale = variance;
            var scaled = scale * a;
            if (scale != 1 && scaled != 0 && Math.Abs(scaled) < ExactErrorLimit && Math.Abs(b) > 1)
            {
                // A small intermediate, or its rounding error, can lose significant bits
                // before multiplication by a large b. Transfer an exact power of two
                // from b to the variance.
                scale = Math.ScaleB(scale, shift);
                b = Math.ScaleB(b, -shift);
                scaled = scale * a;
            }

            var product = scaled * b;
            if (!double.IsNormal(product))
            {
                if (a == 0 || b == 0)
                {
                    continue;
                }

                if (!double.IsFinite(product))
                {
                    // The canceling term may come later in the row.
                    return RoundedCovariance(x, y);
                }

                // For subnormal products the error itself rounds to zero. Accumulate it
                // in larger units so many small contributions can survive together.
                var lifted = scale <= 1 ? Math.ScaleB(scale, shift) * a : scale * Math.ScaleB(a, shift);
                tinyErrors += Math.FusedMultiplyAdd(lifted, b, -Math.ScaleB(product, shift));
            }

            var productError = Math.FusedMultiplyAdd(scaled, b, -product);
            if (scale != 1)
            {
                var scaleError = Math.FusedMultiplyAdd(scale, a, -scaled);
                productError = Math.FusedMultiplyAdd(scaleError, b, productError);
            }

            sum.Add(product, productError);
        }

        var remainder = _constantError + (tinyErrors == 0 ? 0 : Math.ScaleB(tinyErrors, -shift));
        if (_linearError != 0)
        {
            remainder += _linearError * TensorPrimitives.Dot(x, y);
        }

        return sum.TryGetSum(out var result, remainder) ? result : RoundedCovariance(x, y);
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
