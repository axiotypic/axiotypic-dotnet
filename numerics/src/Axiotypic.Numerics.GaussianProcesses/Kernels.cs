// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.GaussianProcesses;

/// <summary>Covariance functions with fixed, nonnegative variance parameters.</summary>
public static class Kernels
{
    /// <summary>Returns the same covariance <paramref name="variance"/> for every pair of rows.</summary>
    public static Kernel Constant(double variance)
    {
        ValidateVariance(variance);
        return new ConstantKernel(variance);
    }

    /// <summary>
    /// Returns the uncentered dot product of each pair of rows times <paramref name="variance"/>,
    /// compensating for rounding in products and sums.
    /// </summary>
    public static Kernel Linear(double variance)
    {
        ValidateVariance(variance);
        return new LinearKernel(variance);
    }

    /// <summary>
    /// Returns a squared exponential kernel with a positive length scale shared across columns.
    /// For distance d and length scale ℓ the covariance is variance × exp(−½(d/ℓ)²).
    /// </summary>
    public static Kernel SquaredExponential(double variance, double lengthScale)
    {
        ValidateVariance(variance);
        if (!double.IsFinite(lengthScale) || lengthScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthScale), "Length scale must be finite and positive.");
        }

        return variance == 0 ? new ConstantKernel(0) : new SquaredExponentialKernel(variance, lengthScale);
    }

    /// <summary>
    /// Adds covariance functions on the same features. Nested sums accumulate all terms in
    /// left-to-right order with compensation, independent of how the sum is grouped.
    /// </summary>
    public static Kernel Sum(Kernel left, Kernel right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        return new SumKernel(left, right);
    }

    private static void ValidateVariance(double variance)
    {
        if (!double.IsFinite(variance) || variance < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(variance), "Variance must be finite and nonnegative.");
        }
    }

    // Neumaier's correction for a rounded sum, including when the new term is larger.
    private static double AdditionError(double left, double right, double sum) =>
        Math.Abs(left) >= Math.Abs(right) ? (left - sum) + right : (right - sum) + left;

    // Rounding a kernel term or the compensation can hide an overflow.
    // Retry in the top exponent range and when cancellation costs half the significand.
    private static bool RequiresExactSum(double result, double magnitude) =>
        !double.IsFinite(result) || Math.Abs(result) >= double.MaxValue / 2 ||
        (magnitude != 0 && Math.Abs(result) <= Math.ScaleB(magnitude, -26));

    private sealed class ConstantKernel(double variance) : Kernel
    {
        public override bool TryGetAffineParameters(out double linearVariance, out double constantVariance)
        {
            linearVariance = 0;
            constantVariance = variance;
            return true;
        }

        internal override double Evaluate(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j) => variance;
    }

    private sealed class LinearKernel(double variance) : Kernel
    {
        public override bool TryGetAffineParameters(out double linearVariance, out double constantVariance)
        {
            linearVariance = variance;
            constantVariance = 0;
            return true;
        }

        internal override (double Value, int Exponent) EvaluateScaled(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j) => ExactCovariance(x, i, y, j).GetNormalizedSum();

        internal override ExactProductSum ExactCovariance(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j, int weightPower = 0, List<ExponentialTail>? omitted = null)
        {
            if (variance == 0)
            {
                return default;
            }

            var sum = new ExactProductSum();
            for (nint k = 0; k < x.Lengths[1]; k++)
            {
                sum.AddProduct(x[i, k], y[j, k]);
            }

            sum.Multiply(variance);
            return sum;
        }

        internal override double Evaluate(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j)
        {
            if (variance == 0)
            {
                return 0;
            }

            const int shift = 512;
            double dot = 0, correction = 0, tinyErrors = 0, magnitude = 0;
            for (nint k = 0; k < x.Lengths[1]; k++)
            {
                var a = x[i, k];
                var b = y[j, k];
                // Shrink the larger factor or enlarge the smaller one before multiplying.
                // The unscaled product can overflow or underflow even for a normal covariance.
                if (variance != 1 && (variance < 1) == (Math.Abs(a) < Math.Abs(b)))
                {
                    (a, b) = (b, a);
                }

                // A small systematic error across many columns can make proportional rows
                // appear independent. Recover both product errors and the Neumaier sum error.
                var scale = variance;
                var scaled = scale * a;
                if (scale != 1 && double.IsSubnormal(scaled) && Math.Abs(b) > 1)
                {
                    // A subnormal intermediate can lose significant bits before multiplication
                    // by a large b. Transfer an exact power of two from b to the variance.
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
                        return ExactCovariance(x, i, y, j).GetSum();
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

                var next = dot + product;
                correction += productError + AdditionError(dot, product, next);
                dot = next;
                magnitude += Math.Abs(product);
            }

            var result = dot + (tinyErrors == 0 ? correction : correction + Math.ScaleB(tinyErrors, -shift));
            return RequiresExactSum(result, magnitude) ? ExactCovariance(x, i, y, j).GetSum() : result;
        }
    }

    private sealed class SquaredExponentialKernel(double variance, double lengthScale) : Kernel
    {
        private double SquaredDistance(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j)
        {
            double squaredDistance = 0;
            for (nint k = 0; k < x.Lengths[1]; k++)
            {
                var a = x[i, k];
                var b = y[j, k];
                // A finite scaled distance is possible even when subtracting opposite extremes overflows.
                var difference = a - b;
                var scaled = double.IsFinite(difference) ? difference / lengthScale : a / lengthScale - b / lengthScale;
                squaredDistance = Math.FusedMultiplyAdd(scaled, scaled, squaredDistance);
            }

            return squaredDistance;
        }

        internal override (double Value, int Exponent) EvaluateScaled(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j) => ExactCovariance(x, i, y, j).GetNormalizedSum();

        private ExponentialArgument ExactArgument(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j)
        {
            // The leading terms of exp(-t) can cancel against other kernels or
            // projections. Even rounding t = ‖x-y‖²/(2ℓ²) can hide the next term.
            var distance = new ExactProductSum();
            for (nint k = 0; k < x.Lengths[1]; k++)
            {
                var a = x[i, k];
                var b = y[j, k];
                if (a != b)
                {
                    distance.AddProduct(a, a);
                    distance.AddProduct(-a, b, 1);
                    distance.AddProduct(b, b);
                }
            }

            if (distance.Sign == 0)
            {
                return new(default, ExactProductSum.FromFixedPoint(1, 0));
            }

            var denominator = new ExactProductSum();
            denominator.AddProduct(lengthScale, lengthScale, 1);
            return new(distance, denominator);
        }

        internal override void AddBoundaryTerms(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j, ExponentialSum comparison, double weight, int exponent)
        {
            var coefficient = new ExactProductSum();
            coefficient.AddProduct(variance, weight, exponent);
            comparison.Add(ExactArgument(x, i, y, j), coefficient);
        }

        internal override ExactProductSum ExactCovariance(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j, int weightPower = 0, List<ExponentialTail>? omitted = null)
        {
            var argument = ExactArgument(x, i, y, j);
            if (argument.Numerator.Sign == 0)
            {
                var diagonal = new ExactProductSum();
                diagonal.AddProduct(variance, 1);
                return diagonal;
            }

            // Two correlations can differ by a displacement far below the
            // spacing of the rounded distance. Keep that difference down to
            // the subnormal limit after variance and weight scaling, with guard bits.
            // For tiny t also preserve a surviving cubic correction t³/6.
            var precision = Math.Max(1074 + 64 + Math.Max(0, Math.ILogB(variance) + weightPower), 80 - 3 * argument.Power);
            if (argument.IsNegligible(precision))
            {
                omitted?.Add(new ExponentialTail(i, j, variance, argument));
                return default;
            }

            var sum = argument.ExpNegative(precision);
            sum.Multiply(variance);
            return sum;
        }

        internal override double Evaluate(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j)
        {
            var squaredDistance = SquaredDistance(x, i, y, j);
            // Split the exponential when it would lose precision or round to zero before
            // multiplication by a large variance.
            if (squaredDistance > 1400 && variance > 1)
            {
                var half = Math.Exp(-0.25 * squaredDistance);
                return variance * half * half;
            }

            return variance * Math.Exp(-0.5 * squaredDistance);
        }
    }

    private sealed class SumKernel : Kernel
    {
        private readonly Kernel _left;
        private readonly Kernel _right;
        private readonly Lazy<Kernel[]> _terms;

        internal SumKernel(Kernel left, Kernel right)
        {
            _left = left;
            _right = right;
            _terms = new Lazy<Kernel[]>(Flatten);
        }

        public override bool TryGetAffineParameters(out double linearVariance, out double constantVariance)
        {
            var slopes = new ExactProductSum();
            var intercept = new ExactProductSum();
            foreach (var term in _terms.Value)
            {
                if (!term.TryGetAffineParameters(out var linear, out var constant))
                {
                    linearVariance = constantVariance = 0;
                    return false;
                }

                slopes.AddProduct(linear, 1);
                intercept.AddProduct(constant, 1);
            }

            linearVariance = slopes.GetSum();
            constantVariance = intercept.GetSum();
            if (double.IsFinite(linearVariance) && double.IsFinite(constantVariance))
            {
                return true;
            }

            linearVariance = constantVariance = 0;
            return false;
        }

        internal override double Evaluate(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j)
        {
            double sum = 0, correction = 0, magnitude = 0;
            foreach (var term in _terms.Value)
            {
                var value = term.Evaluate(x, i, y, j);
                // Compensation cannot recover bits lost by rounding each covariance into
                // the subnormal range. A term that rounded to zero can contribute too.
                if (term is not ConstantKernel && (double.IsSubnormal(value) ||
                    (value == 0 && term.EvaluateScaled(x, i, y, j).Value != 0)))
                {
                    return RoundedCovariance(x, i, y, j);
                }

                var next = sum + value;
                correction += AdditionError(sum, value, next);
                sum = next;
                magnitude += Math.Abs(value);
            }

            var result = sum + correction;
            // A positive correlation rounded to zero can also break a
            // finite tie that the compensated sum would round downward.
            return RequiresExactSum(result, magnitude) || (correction != 0 &&
                2 * AdditionError(sum, correction, result) == Math.BitIncrement(result) - result)
                ? RoundedCovariance(x, i, y, j) : result;
        }

        internal override void AddBoundaryTerms(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j, ExponentialSum comparison, double weight, int exponent)
        {
            foreach (var term in _terms.Value)
            {
                term.AddBoundaryTerms(x, i, y, j, comparison, weight, exponent);
            }
        }

        internal override (double Value, int Exponent) EvaluateScaled(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j) => ExactCovariance(x, i, y, j).GetNormalizedSum();

        internal override ExactProductSum ExactCovariance(in ReadOnlyTensorSpan<double> x, int i,
            in ReadOnlyTensorSpan<double> y, int j, int weightPower = 0, List<ExponentialTail>? omitted = null)
        {
            var sum = new ExactProductSum();
            foreach (var term in _terms.Value)
            {
                sum.Add(term.ExactCovariance(x, i, y, j, weightPower, omitted));
            }

            return sum;
        }

        // Build the list once for the evaluated sum. Repeated appends need no array copies
        // and evaluating a deeply nested sum never recurses down the expression tree.
        private Kernel[] Flatten()
        {
            var terms = new List<Kernel>();
            var pending = new Stack<Kernel>();
            pending.Push(this);
            while (pending.TryPop(out var kernel))
            {
                if (kernel is SumKernel sum)
                {
                    pending.Push(sum._right);
                    pending.Push(sum._left);
                }
                else
                {
                    terms.Add(kernel);
                }
            }

            return terms.ToArray();
        }
    }
}
