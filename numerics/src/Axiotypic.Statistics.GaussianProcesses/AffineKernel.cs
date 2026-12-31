// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// For independent random slopes and an independent intercept, the covariance is
// linearVariance × dot(x, y) + constantVariance. Here linearVariance is the variance of each
// slope and constantVariance is the variance of the intercept.
//
// A linear trend whose slopes have different variances or are correlated adds a list of further products. For the
// covariance matrix S of the coefficients, intercept first, the whole kernel is then (1, x)ᵀ S (1, y).
internal sealed class AffineKernel : Kernel
{
    // Column 0 is the intercept and column k + 1 is feature k. A pair of two columns stands for both orders.
    private readonly record struct CoefficientPair(int First, int Second, double Covariance);

    // The error of a rounded product is a double if the product is at least this large: 2^-969.
    internal const double ExactErrorLimit = 2.0041683600089728E-292;

    // The sum of several variances can need more bits, or more range, than a double.
    private readonly ExactProductSum _exactLinear;
    private readonly ExactProductSum _exactConstant;
    private readonly double _linear;
    private readonly double _constant;
    // Exact minus rounded. Zero unless several variances were added.
    private readonly double _linearError;
    private readonly double _constantError;
    private readonly CoefficientPair[] _pairs = [];

    internal AffineKernel(double linearVariance, double constantVariance)
    {
        _exactLinear.AddProduct(linearVariance, 1);
        _exactConstant.AddProduct(constantVariance, 1);
        (_linear, _constant) = (linearVariance, constantVariance);
        Growth = linearVariance == 0 ? BoundPower(constantVariance) : LinearGrowth;
    }

    private AffineKernel(in ExactProductSum linear, in ExactProductSum constant, CoefficientPair[] pairs,
        int work = 1, int growth = LinearGrowth)
        : base(work: work)
    {
        Growth = growth;
        _pairs = pairs;
        (_exactLinear, _exactConstant) = (linear, constant);
        (_linear, _constant) = (linear.GetSum(), constant.GetSum());
        (_linearError, _constantError) = (RoundingError(linear, _linear), RoundingError(constant, _constant));
    }

    // A trend adds at most 2^62 products of three doubles, each smaller than 2^3072.
    // Carry the original bound through folding so grouping cannot change the precision.
    private const int LinearGrowth = 3072 + 62;
    internal int Growth { get; }

    internal AffineKernel Combine(AffineKernel other)
    {
        var linear = _exactLinear;
        linear.Add(other._exactLinear);
        var constant = _exactConstant;
        constant.Add(other._exactConstant);
        return new AffineKernel(linear, constant, [.. _pairs, .. other._pairs],
            CompositeKernel.CombinedWork(this, other), KernelPlan.Growth(Growth, other.Growth, product: false));
    }

    // The covariance of a linear trend, from the symmetric covariance matrix of its coefficients. Equal and independent
    // slopes give the same kernel as a constant and a linear one. The caller must supply rows with order - 1 features.
    internal static AffineKernel OfCoefficients(ReadOnlySpan<double> covariance, int order)
    {
        var pairs = new List<CoefficientPair>();
        var slope = covariance[order + 1];
        var isotropic = true;
        for (var i = 0; i < order; i++)
        {
            for (var j = Math.Max(i, 1); j < order; j++)
            {
                var value = covariance[i * order + j];
                isotropic &= value == (i == j ? slope : 0);
                if (value != 0)
                {
                    pairs.Add(new CoefficientPair(i, j, value));
                }
            }
        }

        if (isotropic)
        {
            return new AffineKernel(slope, covariance[0]);
        }

        var constant = new ExactProductSum();
        constant.AddProduct(covariance[0], 1);
        return new AffineKernel(default, constant, [.. pairs]);
    }

    // Use the rounded constant in a plan only when it represents the entire covariance.
    internal double ExactConstant => !CanBeNegative && _constantError == 0 ? _constant : double.NaN;

    internal override bool CanTruncate => false;

    internal override double Maximum => CanBeNegative ? double.PositiveInfinity : _constant;

    internal override bool CanBeNegative => _exactLinear.Sign != 0 || _pairs.Length != 0;

    internal override bool TryGetAffineParameters(out double linearVariance, out double constantVariance)
    {
        var representable = _pairs.Length == 0 && double.IsFinite(_linear) && double.IsFinite(_constant);
        (linearVariance, constantVariance) = representable ? (_linear, _constant) : default;
        return representable;
    }

    internal override bool TryGetExactAffineParameters(out ExactProductSum linearVariance,
        out ExactProductSum constantVariance)
    {
        var described = _pairs.Length == 0;
        (linearVariance, constantVariance) = described ? (_exactLinear, _exactConstant) : default;
        return described;
    }

    internal override bool TryGetVariance(out ExactProductSum variance)
    {
        variance = _exactConstant;
        return !CanBeNegative;
    }

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0)
    {
        var sum = _exactConstant;
        if (_linear != 0)
        {
            sum = ExactDotProduct.Compute(x, y);
            sum.Multiply(_exactLinear);
            sum.Add(_exactConstant);
        }

        foreach (var (first, second, covariance) in _pairs)
        {
            var products = new ExactProductSum();
            products.AddProduct(Column(x, first), Column(y, second));
            if (first != second)
            {
                products.AddProduct(Column(x, second), Column(y, first));
            }

            products.Multiply(covariance);
            sum.Add(products);
        }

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
        var (variance, constant) = (_linear, _constant);
        if (!double.IsFinite(variance) || !double.IsFinite(constant))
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
            return TryAddPairs(x, y, ref sum);
        }

        const int shift = CompensatedSum.ScaledPower;
        // A sum of slope variances can round to 1 with a nonzero error. Its error still needs scaling.
        var unitSlope = variance == 1 && _linearError == 0;
        for (var k = 0; k < x.Length; k++)
        {
            var a = x[k];
            var b = y[k];
            // Shrink the larger factor or enlarge the smaller one before multiplying.
            // The unscaled product can overflow or underflow even for a normal covariance.
            if (!unitSlope && (variance < 1) == (Math.Abs(a) < Math.Abs(b)))
            {
                (a, b) = (b, a);
            }

            var (scale, scaleError) = (variance, _linearError);
            var scaled = scale * a;
            if (!unitSlope && scaled != 0 && Math.Abs(scaled) < ExactErrorLimit && Math.Abs(b) > 1)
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
        return TryAddPairs(x, y, ref sum);
    }

    // Adds the products of a general trend. Returns false if one of them, or its rounding error, can leave the normal
    // range. The caller then uses exact arithmetic.
    private bool TryAddPairs(ReadOnlySpan<double> x, ReadOnlySpan<double> y, ref CompensatedSum sum)
    {
        foreach (var (first, second, covariance) in _pairs)
        {
            if (!TryAdd(covariance, Column(x, first), Column(y, second), ref sum)
                || (first != second && !TryAdd(covariance, Column(x, second), Column(y, first), ref sum)))
            {
                return false;
            }
        }

        return true;

        static bool TryAdd(double covariance, double a, double b, ref CompensatedSum sum)
        {
            if (a == 0 || b == 0)
            {
                return true;
            }

            var (product, error) = Multiply(covariance, 0, a, b);
            if (!(Math.Abs(covariance * a) >= ExactErrorLimit && Math.Abs(product) >= ExactErrorLimit)
                || !double.IsFinite(product))
            {
                return false;
            }

            sum.Add(product, error);
            return true;
        }
    }

    private static double Column(ReadOnlySpan<double> row, int column) => column == 0 ? 1 : row[column - 1];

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
