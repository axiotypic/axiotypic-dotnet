// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.Intrinsics;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.GaussianProcesses;

// variance × exp(−t) for rows a Euclidean distance d apart, where t is ½(d/ℓ)² if squared and d/ℓ otherwise.
// Measure distance in units of lengthScale. SquaredDistance returns the sum of the squared differences in those units.
internal sealed class DistanceKernel(double variance, double lengthScale, bool squared) : Kernel
{
    // Bits for the smallest covariance that a double can hold, with guard bits.
    internal const int BasePrecision = 1074 + 64;

    // Treat a covariance as zero only when nothing can lift it into the range of a double.
    // A joint prediction scales it by a norm below 2^512 and an inverse pivot below 2^535
    // for each of two queries, and allows for neither in the weight power. The bound on the
    // pivot holds because the fit rejects a covariance that is close to singular.
    internal const int LiftPower = 2100;

    // The relative precision of an exact derivative, in bits. Its use in a fit multiplies an error by at most
    // about n² × 2^48, because the fit rejects a covariance that is close to singular.
    private const int DerivativePrecision = 200;

    // The number of squares that SquaredDistance adds without compensation.
    private const int BlockSize = 8;

    internal override double Maximum => variance;

    internal double LengthScale => lengthScale;

    // The same family and variance at another length scale.
    internal DistanceKernel WithLengthScale(double value) => new(variance, value, squared);

    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        Covariance(SquaredDistance(x, y));

    // No covariance exceeds the variance, so each one is finite.
    internal override bool TryFill(ReadOnlySpan<double> x, in MatrixLanes<double> y, Span<double> row)
    {
        SquaredDistances(x, y, row);
        for (var j = 0; j < row.Length; j++)
        {
            row[j] = Covariance(row[j]);
        }

        return true;
    }

    // Writes the derivative of each covariance with respect to log(lengthScale) below the diagonal of an n × n matrix
    // in row-major order. The derivatives on the diagonal are zero, and the rest of the matrix is left as it was. The
    // caller has checked the features.
    internal void LogLengthScaleDerivatives(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        using var x = new MatrixLanes<double>(features, reread: false);
        using var y = new MatrixLanes<double>(features, reread: true);
        for (var i = 1; i < x.Count; i++)
        {
            var row = destination.Slice(i * x.Count, i);
            SquaredDistances(x.Get(i), y, row);
            for (var j = 0; j < i; j++)
            {
                row[j] = LogLengthScaleDerivative(row[j]);
            }
        }
    }

    // For s = (d/ℓ)², ds/d(log ℓ) = −2s. Then exp(−½s) has the derivative s exp(−½s), and exp(−√s) has √s exp(−√s).
    // The first is at most 2/e and the second 1/e, times the variance. An infinite distance has the covariance zero, so
    // leave it out of the product.
    private double LogLengthScaleDerivative(double squaredDistance)
    {
        var covariance = Covariance(squaredDistance);
        return covariance == 0 ? 0 : (squared ? squaredDistance : Math.Sqrt(squaredDistance)) * covariance;
    }

    // The same derivative for one pair of rows, for a fit that needs more precision than a double has. It is 2t or t
    // times the covariance. Zero stands for a derivative below 2^-DerivativePrecision times the variance.
    internal ExactProductSum ExactLogLengthScaleDerivative(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var argument = ExactArgument(x, y);
        if (argument.Numerator.Sign == 0 || argument.IsNegligible(DerivativePrecision + 10))
        {
            return default;
        }

        var bits = DerivativePrecision + Math.Max(0, 1 - argument.Power);
        var sum = argument.ExpNegative(DerivativePrecision);
        sum.Multiply(ExactProductSum.FromFixedPoint(argument.ToFixedPoint(bits), bits));
        sum.Multiply(variance, squared ? 1 : 0);
        return sum;
    }

    // Writes the squared distances from x to the leading rows of y, with the bits of SquaredDistance.
    private void SquaredDistances(ReadOnlySpan<double> x, in MatrixLanes<double> y, Span<double> distances)
    {
        var measured = 0;
        if (CompensatedLanes.IsHardwareAccelerated && !y.Rows.IsEmpty)
        {
            // A 512-bit division usually takes as long as two of 256 bits.
            measured = Vector256.IsHardwareAccelerated
                ? SquaredDistances<Vector256<double>, Lanes256>(x, y.Rows, distances)
                : SquaredDistances<Vector128<double>, Lanes128>(x, y.Rows, distances);
        }

        for (var j = 0; j < distances.Length; j++)
        {
            // The difference of opposite extremes can overflow in a lane. SquaredDistance allows for that.
            if (j >= measured || !double.IsFinite(distances[j]))
            {
                distances[j] = SquaredDistance(x, y.Get(j));
            }
        }
    }

    // The t in exp(−t). The square of a small distance can round to zero, but the correlation is then 1 to more digits
    // than a double has.
    private double Decay(double squaredDistance) => squared ? 0.5 * squaredDistance : Math.Sqrt(squaredDistance);

    private double Covariance(double squaredDistance)
    {
        var decay = Decay(squaredDistance);
        // Scale before the exponential loses precision. Even a variance below one can
        // change which way a subnormal result rounds.
        if (decay > 700)
        {
            var half = Math.Exp(-0.5 * decay);
            return variance * half * half;
        }

        return variance * Math.Exp(-decay);
    }

    internal override double EvaluateScaled(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        // The square root of the correlation is still normal wherever the covariance matters. Range is
        // lost only when the result is subnormal, or below 2^(512 - 2044) × variance.
        var half = Math.Exp(-0.5 * Decay(SquaredDistance(x, y)));
        return Math.ScaleB(half, CompensatedSum.ScaledPower) * variance * half;
    }

    // An eighth of the decay is small enough for every covariance that is not zero.
    internal override (double Significand, int Exponent) EvaluateWide(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        var squaredDistance = SquaredDistance(x, y);
        var decay = Decay(squaredDistance);
        var covariance = Covariance(squaredDistance);
        if (double.IsNormal(covariance))
        {
            return Normalize(covariance);
        }

        if (IsNegligible(decay))
        {
            return default;
        }

        var (significand, exponent) = Normalize(Math.Exp(-0.125 * decay));
        for (var k = 0; k < 3; k++)
        {
            (significand, var carry) = Normalize(significand * significand);
            exponent = 2 * exponent + carry;
        }

        // Normalize accepts a variance below the normal range too.
        var (factor, power) = Normalize(variance);
        (significand, var last) = Normalize(significand * factor);
        return (significand, exponent + power + last);
    }

    internal override bool TryGetVariance(out ExactProductSum exact)
    {
        exact = default;
        exact.AddProduct(variance, 1);
        return true;
    }

    // The test in ExactCovariance with a rounded distance. LiftPower leaves far more room than the rounding needs.
    internal override bool IsZero(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        IsNegligible(Decay(SquaredDistance(x, y)));

    private bool IsNegligible(double decay) => decay > 0.7 * (Precision(0) + LiftPower);

    internal override ExactProductSum ExactCovariance(ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        int weightPower = 0)
    {
        var argument = ExactArgument(x, y);
        if (argument.Numerator.Sign == 0)
        {
            TryGetVariance(out var diagonal);
            return diagonal;
        }

        // Two correlations can differ by a displacement far below the
        // spacing of the rounded distance. Keep that difference down to
        // the subnormal limit after variance and weight scaling, with guard bits.
        // For tiny t also preserve a surviving cubic correction t³/6.
        var precision = Math.Max(Precision(weightPower), 80 - 3 * argument.Power);
        if (argument.IsNegligible(precision + LiftPower))
        {
            return default;
        }

        var sum = argument.ExpNegative(precision);
        sum.Multiply(variance);
        return sum;
    }

    // For n copies of v exp(-t), a sum is (n v) exp(-t) and a product is v^n exp(-n t).
    // When n and v are powers of two, the only rounding needed is in the exponential.
    // Use the shortcut only if the distance in length-scale units is exact too.
    internal bool TryRepeated(double x, double y, int count, bool product, out double value)
    {
        value = 0;
        if (!double.IsPow2(variance))
        {
            return false;
        }

        var difference = x - y;
        var d = difference / lengthScale;
        if (FloatingPointSummation<double>.RoundingError(x, -y, difference) != 0 ||
            !IsExactProduct(d, lengthScale, difference))
        {
            return false;
        }

        var t = Math.Abs(d);
        if (squared)
        {
            var square = d * d;
            if (!IsExactProduct(d, d, square))
            {
                return false;
            }

            t = 0.5 * square;
        }

        var power = Math.ILogB(variance);
        var scale = product ? (long)power * count : power + int.Log2(count);
        return ExponentialArgument.TryExpNegative(product ? t * count : t, scale, out value);
    }

    internal override KernelInterval LeafValue(ReadOnlySpan<double> x, ReadOnlySpan<double> y, int bits, int precision)
    {
        TryGetVariance(out var diagonal);
        var factor = KernelInterval.From(diagonal);
        if (x.SequenceEqual(y))
        {
            return factor;
        }

        // The whole graph shares one expansion of this leaf. Unlike ExactCovariance there
        // is no cutoff based on the other factors, which could themselves have any exponent.
        var argument = ExactArgument(x, y);
        precision = Math.Max(precision, 80 - 3 * argument.Power);
        var working = Math.Min(precision, checked(bits + 64));
        var (value, exponent) = argument.ExpNegativeParts(working);

        // Include the error of the short expansion until reaching the common precision.
        // The series loses at most one unit per term before squaring. The 64 extra bits
        // cover the term count and rounding of the argument and the squarings.
        var error = working == precision ? 0 : (value >> bits) + 1;
        return factor.Multiply(new KernelInterval(value - error, value + error, exponent));
    }

    private int Precision(int weightPower) => checked(BasePrecision + Math.Max(0, Math.ILogB(variance) + weightPower));

    // Many squares can each be too small to change the sum so far, but matter together. Knuth's two-sum finds
    // what is lost each time a block is added. The relative error then depends on the size of a block, not on
    // the number of features.
    internal double SquaredDistance(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        if (x.Length == 1)
        {
            // A single square needs no summation or correction.
            var scaled = LengthScaling.Difference(x[0], y[0], lengthScale);
            return scaled * scaled;
        }

        double sum = 0;
        double lost = 0;
        for (var k = 0; k < x.Length;)
        {
            double block = 0;
            for (var end = k + Math.Min(BlockSize, x.Length - k); k < end; k++)
            {
                var scaled = LengthScaling.Difference(x[k], y[k], lengthScale);
                block = Math.FusedMultiplyAdd(scaled, scaled, block);
            }

            var next = sum + block;
            var added = next - sum;
            lost += sum - (next - added) + (block - added);
            sum = next;
        }

        // An infinite sum leaves no number in the correction.
        return double.IsFinite(sum) ? sum + lost : sum;
    }

    // Writes the squared distances from x to the leading rows that fill whole vectors, and returns their number. Each
    // lane takes one row through the steps of SquaredDistance, so the bits do not depend on the vector width. A
    // distance is not finite if a difference overflows.
    internal int SquaredDistances<TVector, TLanes>(ReadOnlySpan<double> x, ReadOnlySpan<double> rows,
        Span<double> distances)
        where TVector : struct where TLanes : IDoubleLanes<TVector>
    {
        var scale = TLanes.Create(lengthScale);
        var j = 0;
        for (; j <= distances.Length - TLanes.Count; j += TLanes.Count)
        {
            TVector sum = TLanes.Zero, lost = TLanes.Zero;
            for (var k = 0; k < x.Length;)
            {
                var block = TLanes.Zero;
                for (var end = k + Math.Min(BlockSize, x.Length - k); k < end; k++)
                {
                    var entries = TLanes.Gather(rows, j * x.Length + k, x.Length);
                    var scaled = TLanes.Divide(TLanes.Subtract(TLanes.Create(x[k]), entries), scale);
                    block = TLanes.FusedMultiplyAdd(scaled, scaled, block);
                }

                CompensatedLanes.Add<TVector, TLanes>(ref sum, ref lost, block);
            }

            TLanes.Store(TLanes.Add(sum, lost), distances.Slice(j, TLanes.Count));
        }

        return j;
    }

    private ExponentialArgument ExactArgument(ReadOnlySpan<double> x, ReadOnlySpan<double> y)
    {
        // The leading terms of exp(-t) can cancel against other kernels or
        // projections. Even rounding t can hide the next term.
        var distance = new ExactProductSum();
        for (var k = 0; k < x.Length; k++)
        {
            var a = x[k];
            var b = y[k];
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
        denominator.AddProduct(lengthScale, lengthScale, squared ? 1 : 0);
        return new(distance, denominator, Root: !squared);
    }
}
