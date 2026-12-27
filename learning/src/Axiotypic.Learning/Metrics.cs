// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>Scores predictions against their corresponding targets.</summary>
public delegate double RegressionMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions);

/// <summary>Scores predictions against their targets, with rows that count for more or less than others.</summary>
/// <remarks>The weights are finite and not negative, and at least one is above 0.</remarks>
public delegate double WeightedRegressionMetric(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
    ReadOnlySpan<double> weights);

/// <summary>Scores for predictions of a number, and for predictions of a yes-or-no outcome.</summary>
/// <remarks>
/// <para>Every sample needs at least one row, one prediction for each row, and finite values.</para>
/// <para>For a classifier, call <see cref="LabelRule.EncodeTargets(ReadOnlySpan{double})"/> on its label rule to
/// give the positive label the value 1, as the classification metrics expect.</para>
/// <para>Each score has a second form that also takes one weight for each row. A row with weight 2 has the same effect
/// as two copies of that row, and a row with weight 0 has none. The weights must be finite and not negative, with at least
/// one above 0. Multiplying every weight by the same number does not change a score.</para>
/// </remarks>
public static partial class Metrics
{
    /// <summary>Returns the mean absolute prediction error.</summary>
    public static double MeanAbsoluteError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        => Error(targets, predictions, squared: false);

    /// <summary>Returns the weighted mean absolute prediction error, Σw|y − p| / Σw.</summary>
    public static double MeanAbsoluteError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights)
    {
        CheckFinite(targets, predictions);
        return UseWeights(ref targets, ref predictions, ref weights)
            ? WeightedError(targets, predictions, weights, squared: false) : MeanAbsoluteError(targets, predictions);
    }

    /// <summary>
    /// Returns the median absolute prediction error, or the mean of the middle two for an even number of rows.
    /// </summary>
    /// <remarks>A few very large errors do not change it, however large they are.</remarks>
    public static double MedianAbsoluteError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
    {
        CheckFinite(targets, predictions);
        var errors = new double[targets.Length];
        TensorPrimitives.Subtract(targets, predictions, errors);
        TensorPrimitives.Abs(errors, errors);
        var median = SpanPrimitives.Median<double>(errors);
        if (double.IsFinite(median))
        {
            return median;
        }

        // An error between opposite extremes can overflow although the mean of the middle two fits. Half an error
        // always fits.
        for (var i = 0; i < errors.Length; i++)
        {
            errors[i] = Math.Abs(targets[i] / 2 - predictions[i] / 2);
        }

        return 2 * SpanPrimitives.Median<double>(errors);
    }

    /// <summary>
    /// Returns the weighted median absolute prediction error: the smallest error for which the rows with an error at
    /// most that large have more than half of the total weight.
    /// </summary>
    /// <remarks>If some rows have exactly half of the weight, this is the mean of the largest error among them and the
    /// smallest error among the others.</remarks>
    public static double MedianAbsoluteError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights)
    {
        CheckFinite(targets, predictions);
        if (!UseWeights(ref targets, ref predictions, ref weights))
        {
            return MedianAbsoluteError(targets, predictions);
        }

        var errors = new double[targets.Length];
        TensorPrimitives.Subtract(targets, predictions, errors);
        TensorPrimitives.Abs(errors, errors);
        var median = WeightedMoments.Median(errors, weights);
        if (double.IsFinite(median))
        {
            return median;
        }

        // As above, half an error always fits.
        for (var i = 0; i < errors.Length; i++)
        {
            errors[i] = Math.Abs(targets[i] / 2 - predictions[i] / 2);
        }

        return 2 * WeightedMoments.Median(errors, weights);
    }

    /// <summary>Returns the square root of the mean squared prediction error.</summary>
    public static double RootMeanSquaredError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        => Error(targets, predictions, squared: true);

    /// <summary>Returns the square root of the weighted mean squared prediction error, Σw(y − p)² / Σw.</summary>
    public static double RootMeanSquaredError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights)
    {
        CheckFinite(targets, predictions);
        return UseWeights(ref targets, ref predictions, ref weights)
            ? WeightedError(targets, predictions, weights, squared: true) : RootMeanSquaredError(targets, predictions);
    }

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

    /// <summary>
    /// Returns one minus the ratio of the weighted sums Σw(y − p)² and Σw(y − m)², where m is the weighted mean of the
    /// targets. This can be negative. Constant targets give NaN even for perfect predictions.
    /// </summary>
    public static double RSquared(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights)
    {
        CheckFinite(targets, predictions);
        if (!UseWeights(ref targets, ref predictions, ref weights))
        {
            return RSquared(targets, predictions);
        }

        if (!targets.ContainsAnyExcept(targets[0]))
        {
            return double.NaN;
        }

        var (error, errorExponent) = ScaledWeightedError(targets, predictions, weights, squared: true);
        var (spread, spreadExponent) = WeightedMoments.StandardDeviation(targets, weights);
        var ratio = Math.ScaleB(error / spread, errorExponent - spreadExponent);
        return 1 - ratio * ratio;
    }

    // Checks the weights and leaves out the rows with weight 0. Returns false if the others all have the same weight,
    // because the score is then the one without weights.
    private static bool UseWeights(ref ReadOnlySpan<double> targets, ref ReadOnlySpan<double> predictions,
        ref ReadOnlySpan<double> weights)
    {
        RowWeights.Check(weights, targets.Length);
        if (RowWeights.FindPositive(weights) is { } rows)
        {
            targets = RowWeights.Select(targets, rows);
            predictions = RowWeights.Select(predictions, rows);
            weights = RowWeights.Select(weights, rows);
        }

        return weights.ContainsAnyExcept(weights[0]);
    }

    private static double WeightedError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights, bool squared)
    {
        var (value, exponent) = ScaledWeightedError(targets, predictions, weights, squared);
        return Math.ScaleB(value, exponent);
    }

    // Returns the mean absolute or root mean squared error as a value times a power of two.
    private static (double Value, int Exponent) ScaledWeightedError(ReadOnlySpan<double> targets,
        ReadOnlySpan<double> predictions, ReadOnlySpan<double> weights, bool squared)
    {
        var errors = new double[targets.Length];
        TensorPrimitives.Subtract(targets, predictions, errors);
        TensorPrimitives.Abs(errors, errors);
        var largest = TensorPrimitives.Max<double>(errors);
        if (largest == 0)
        {
            return default;
        }

        // Below this size no rounded error affects whether the score overflows.
        if (largest < double.MaxValue / 4)
        {
            var exponent = Math.ILogB(largest);
            RowWeights.ScaleB(errors, -exponent, errors);
            if (squared)
            {
                TensorPrimitives.Multiply(errors, errors, errors);
            }

            // A very small mean can lose the digits of squares that are smaller still.
            var (mean, _) = WeightedMoments.Mean(errors, weights);
            if (mean > Math.ScaleB(1, -900))
            {
                return (squared ? Math.Sqrt(mean) : mean, exponent);
            }
        }

        return ExactError(targets, predictions, weights, squared);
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
        var (score, exponent) = ExactError(targets, predictions, [], squared);
        return Math.ScaleB(score, exponent);
    }

    // Every row counts once if there are no weights. The errors must not all be 0.
    private static (double Value, int Exponent) ExactError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights, bool squared)
    {
        var sum = new ExactProductSum();
        for (var i = 0; i < targets.Length; i++)
        {
            var residual = new ExactProductSum();
            residual.AddProduct(targets[i], 1);
            residual.AddProduct(predictions[i], -1);
            if (squared)
            {
                residual.Multiply(residual);
            }

            if (!weights.IsEmpty)
            {
                residual.Multiply(weights[i]);
            }

            sum.AddMagnitude(residual);
        }

        // Bring the score near 1.
        var count = weights.IsEmpty
            ? ExactProductSum.FromFixedPoint(targets.Length, 0) : ExactDotProduct.Sum(weights, CancellationToken.None);
        var exponent = sum.MagnitudeExponent - count.MagnitudeExponent;
        exponent = squared ? exponent >> 1 : exponent;
        sum.Multiply(1, squared ? -2 * exponent : -exponent);
        return (squared ? RoundedRootMeanSquare(sum, count) : sum.GetSum(count), exponent);
    }

    private static double RoundedRootMeanSquare(ExactProductSum sum, ExactProductSum count)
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
            difference.Multiply(count);
            difference.Multiply(-1);
            difference.Add(sum);
            return difference.Sign;
        }
    }

    private static (double Mean, double Scale) ScaledError(ReadOnlySpan<double> targets,
        ReadOnlySpan<double> predictions, bool squared)
    {
        CheckFinite(targets, predictions);
        var largest = 0.0;
        for (var i = 0; i < targets.Length; i++)
        {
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
    private static void CheckFinite(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
    {
        if (targets.IsEmpty)
        {
            throw new ArgumentException("At least one observation is required.", nameof(targets));
        }

        if (predictions.Length != targets.Length)
        {
            throw new ArgumentException("Each target requires one prediction.", nameof(predictions));
        }

        if (TensorPrimitives.IsFiniteAll(targets) && TensorPrimitives.IsFiniteAll(predictions))
        {
            return;
        }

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
        }
    }
}
