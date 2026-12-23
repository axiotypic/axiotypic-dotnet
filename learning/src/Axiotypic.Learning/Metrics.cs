// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Scores predictions against their corresponding targets.</summary>
public delegate double RegressionMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions);

/// <summary>Regression scores for two nonempty, equally sized samples of finite values.</summary>
public static class Metrics
{
    /// <summary>Returns the mean absolute prediction error.</summary>
    public static double MeanAbsoluteError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        => Error(targets, predictions, squared: false);

    /// <summary>Returns the square root of the mean squared prediction error.</summary>
    public static double RootMeanSquaredError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        => Error(targets, predictions, squared: true);

    /// <summary>
    /// Returns one minus the ratio of residual to total sums of squares. This can be negative.
    /// Constant targets, including a single observation, give NaN even for perfect predictions.
    /// </summary>
    public static double RSquared(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
    {
        var (meanSquare, scale) = ScaledError(targets, predictions, squared: true);
        var rms = Math.Sqrt(meanSquare);
        var spread = SpanPrimitives.PopulationStandardDeviation(targets);
        if (spread == 0 || double.IsSubnormal(spread))
        {
            if (!targets.ContainsAnyExcept(targets[0]))
            {
                return double.NaN;
            }

            // The standard deviation of distinct subnormal targets can round to zero.
            // Shift both sides of the ratio into the normal range before division.
            var shift = Math.ScaleB(1, 80);
            var shifted = new double[targets.Length];
            TensorPrimitives.Multiply(targets, shift, shifted);
            spread = SpanPrimitives.PopulationStandardDeviation<double>(shifted);
            rms *= shift;
        }

        var ratio = rms / (spread * scale);
        return 1 - ratio * ratio;
    }

    private static double Error(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions, bool squared)
    {
        var (mean, scale) = ScaledError(targets, predictions, squared);
        var result = (squared ? Math.Sqrt(mean) : mean) / scale;
        if (result < double.MaxValue / 2)
        {
            return result;
        }

        // In the top exponent range, rounding individual residuals can change whether
        // the score overflows. Keep their low bits and restore the exponent only at the end.
        const int shift = 1023;
        var sum = new ExactProductSum();
        for (var i = 0; i < targets.Length; i++)
        {
            var residual = new ExactProductSum();
            residual.AddProduct(targets[i], 1, -shift);
            residual.AddProduct(predictions[i], -1, -shift);
            if (squared)
            {
                residual.Multiply(residual);
            }

            sum.AddMagnitude(residual);
        }

        var score = squared ? RoundedRootMeanSquare(sum, targets.Length) : sum.GetSum(targets.Length);
        return Math.ScaleB(score, shift);
    }

    private static double RoundedRootMeanSquare(ExactProductSum sum, int count)
    {
        // Rounding the mean square before taking its root can move the answer by one
        // ulp. Compare the exact sum with the squared midpoints on either side instead.
        var root = Math.Sqrt(sum.GetSum(count));
        var odd = (BitConverter.DoubleToInt64Bits(root) & 1) != 0;
        var lower = Math.BitDecrement(root);
        var comparison = CompareMidpoint(lower);
        if (comparison < 0 || (comparison == 0 && odd))
        {
            return lower;
        }

        var upper = Math.BitIncrement(root);
        comparison = CompareMidpoint(upper);
        return comparison > 0 || (comparison == 0 && odd) ? upper : root;

        int CompareMidpoint(double neighbor)
        {
            var difference = new ExactProductSum();
            difference.AddProduct(root, 0.5);
            difference.AddProduct(neighbor, 0.5);
            difference.Multiply(difference);
            difference.Multiply(-count);
            difference.Add(sum);
            return difference.Sign;
        }
    }

    private static (double Mean, double Scale) ScaledError(ReadOnlySpan<double> targets,
        ReadOnlySpan<double> predictions, bool squared)
    {
        if (targets.IsEmpty)
        {
            throw new ArgumentException("At least one observation is required.", nameof(targets));
        }

        if (predictions.Length != targets.Length)
        {
            throw new ArgumentException("Each target requires one prediction.", nameof(predictions));
        }

        var largest = 0.0;
        for (var i = 0; i < targets.Length; i++)
        {
            if (!double.IsFinite(targets[i]))
            {
                throw new ArgumentException($"The target at row {i} must be finite.", nameof(targets));
            }

            if (!double.IsFinite(predictions[i]))
            {
                throw new ArgumentException($"The prediction at row {i} must be finite.", nameof(predictions));
            }

            largest = Math.Max(largest, Math.Abs(targets[i] - predictions[i]));
        }

        if (largest == 0)
        {
            return (0, 1);
        }

        // Scale by a power of two before summing or squaring. Opposite extremes can
        // overflow even the subtraction, so scale those operands individually.
        var scale = Math.ScaleB(1, -Math.Clamp(Math.ILogB(largest), -1023, 1023));
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < targets.Length; i++)
        {
            var error = targets[i] - predictions[i];
            var scaled = double.IsFinite(error) ? error * scale : targets[i] * scale - predictions[i] * scale;
            sum.Add(squared ? scaled * scaled : Math.Abs(scaled));
        }

        return (sum.GetSum() / targets.Length, scale);
    }
}
