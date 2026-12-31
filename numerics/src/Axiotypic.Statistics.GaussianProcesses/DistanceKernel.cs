// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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

    // The number of squares that SquaredDistance adds without compensation.
    private const int BlockSize = 8;

    internal override double Maximum => variance;

    internal override double Evaluate(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        Covariance(SquaredDistance(x, y));

    // No covariance exceeds the variance, so each one is finite.
    internal override bool TryFill(ReadOnlySpan<double> x, in MatrixLanes<double> y, Span<double> row)
    {
        var measured = 0;
        if (CompensatedLanes.IsHardwareAccelerated && !y.Rows.IsEmpty)
        {
            // A 512-bit division usually takes as long as two of 256 bits.
            measured = Vector256.IsHardwareAccelerated
                ? SquaredDistances<Vector256<double>, Lanes256>(x, y.Rows, row)
                : SquaredDistances<Vector128<double>, Lanes128>(x, y.Rows, row);
        }

        for (var j = 0; j < row.Length; j++)
        {
            // The difference of opposite extremes can overflow in a lane. SquaredDistance allows for that.
            var squaredDistance = j < measured && double.IsFinite(row[j]) ? row[j] : SquaredDistance(x, y.Get(j));
            row[j] = Covariance(squaredDistance);
        }

        return true;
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
