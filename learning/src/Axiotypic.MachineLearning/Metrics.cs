// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning;

/// <summary>Measures prediction errors, ranks binary outcomes and counts classification decisions.</summary>
/// <remarks>
/// <para>Supply at least one row. Match each prediction to the observed outcome at the same index. All inputs must be
/// finite.</para>
/// <para>For a binary outcome, decision tables take the original labels and a <see cref="LabelRule"/>. For losses and
/// rankings, use <see cref="LabelRule.EncodeTargets(ReadOnlySpan{double})"/> so that 1 always represents the event
/// whose probability or score you supply.</para>
/// <para>Weights must be finite and nonnegative, with at least one positive weight. A zero weight excludes a row from
/// weighted sums and rankings. Its inputs must still be valid, and decision tables still count it in their row
/// counts.</para>
/// </remarks>
/// <example>
/// Compare three errors in the units of the target. Squaring gives the error of 5 more influence on the root mean
/// squared error than on the mean absolute error.
/// <code>
/// using Axiotypic.MachineLearning;
///
/// double[] observed = [2, 4, 8];
/// double[] predicted = [2, 5, 3];
/// double mean = Metrics.MeanAbsoluteError(observed, predicted);         // (0 + 1 + 5) / 3 = 2
/// double median = Metrics.MedianAbsoluteError(observed, predicted);     // 1
/// double rms = Metrics.RootMeanSquaredError(observed, predicted);       // sqrt(26 / 3), about 2.94
/// </code>
/// </example>
public static partial class Metrics
{
    /// <summary>Returns the mean absolute error (MAE). Take the distance between the prediction and the observed value
    /// in each row, then average those distances.</summary>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="predictions">One finite prediction per target, in matching order.</param>
    /// <returns>The error in the units of the targets. Smaller is better.</returns>
    /// <exception cref="ArgumentException">The inputs are empty, differ in length or contain a nonfinite
    /// value.</exception>
    public static double MeanAbsoluteError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        => Error(targets, predictions, squared: false);

    /// <summary>Returns the weighted mean absolute error. Multiply each absolute error by its row weight and divide the
    /// sum of those products by the total weight.</summary>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="predictions">One finite prediction per target, in matching order.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <returns>The error in the units of the targets. Smaller is better.</returns>
    /// <exception cref="ArgumentException">The inputs are empty, differ in length or contain a nonfinite value, or the
    /// weights are negative or all zero.</exception>
    public static double MeanAbsoluteError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights)
    {
        CheckFinite(targets, predictions);
        return UseWeights(ref targets, ref predictions, ref weights)
            ? WeightedError(targets, predictions, weights, squared: false) : MeanAbsoluteError(targets, predictions);
    }

    /// <summary>Returns the middle absolute error after sorting, or the mean of the middle two for an even number of
    /// rows.</summary>
    /// <remarks>Increasing the largest of three distinct errors leaves the middle one unchanged.</remarks>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="predictions">One finite prediction per target, in matching order.</param>
    /// <returns>The error in the units of the targets. Smaller is better.</returns>
    /// <exception cref="ArgumentException">The inputs are empty, differ in length or contain a nonfinite
    /// value.</exception>
    public static double MedianAbsoluteError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
    {
        CheckFinite(targets, predictions);
        return MedianError(targets, predictions, []);
    }

    /// <summary>Returns the weighted median absolute error.</summary>
    /// <remarks>Ignore zero weights and sort the remaining rows by absolute error. Add their weights until the total
    /// reaches at least half the weight of all rows. If it reaches exactly half, average this error and the next.
    /// Otherwise use this error. For example, errors 1, 3 and 9 with weights 2, 1 and 1 give (1 + 3) / 2 = 2.</remarks>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="predictions">One finite prediction per target, in matching order.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <returns>The error in the units of the targets. Smaller is better.</returns>
    /// <exception cref="ArgumentException">The inputs are empty, differ in length or contain a nonfinite value, or the
    /// weights are negative or all zero.</exception>
    public static double MedianAbsoluteError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights)
    {
        CheckFinite(targets, predictions);
        if (!UseWeights(ref targets, ref predictions, ref weights))
        {
            return MedianAbsoluteError(targets, predictions);
        }

        return MedianError(targets, predictions, weights);
    }

    private static double MedianError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights)
    {
        var errors = new double[targets.Length];
        PinnedPrimitives.Subtract(targets, predictions, errors);
        PinnedPrimitives.Abs(errors, errors);
        var median = Median(errors, weights);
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

        return 2 * Median(errors, weights);

        static double Median(double[] errors, ReadOnlySpan<double> weights) =>
            weights.IsEmpty ? Stats.Median<double>(errors) : WeightedMoments.Median(errors, weights);
    }

    /// <summary>Returns the root mean squared error (RMSE). Square each prediction error, average the squares, then
    /// take the square root to get back to the units of the targets.</summary>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="predictions">One finite prediction per target, in matching order.</param>
    /// <returns>The error in the units of the targets. Smaller is better.</returns>
    /// <exception cref="ArgumentException">The inputs are empty, differ in length or contain a nonfinite
    /// value.</exception>
    public static double RootMeanSquaredError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
        => Error(targets, predictions, squared: true);

    /// <summary>Returns the weighted root mean squared error, √(Σw(y − p)² / Σw), where y is the target, p the
    /// prediction and w the row weight.</summary>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="predictions">One finite prediction per target, in matching order.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <returns>The error in the units of the targets. Smaller is better.</returns>
    /// <exception cref="ArgumentException">The inputs are empty, differ in length or contain a nonfinite value, or the
    /// weights are negative or all zero.</exception>
    public static double RootMeanSquaredError(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights)
    {
        CheckFinite(targets, predictions);
        return UseWeights(ref targets, ref predictions, ref weights)
            ? WeightedError(targets, predictions, weights, squared: true) : RootMeanSquaredError(targets, predictions);
    }

    /// <summary>Returns R², which compares the squared errors of the predictions with those of always predicting the
    /// mean of the supplied targets.</summary>
    /// <remarks>Divide the sum of squared prediction errors by the sum of squared distances from the mean, then
    /// subtract that ratio from 1. For varying targets, 1 means a perfect fit, 0 means the same total squared error as
    /// the mean, and a negative value means more error.</remarks>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="predictions">One finite prediction per target, in matching order.</param>
    /// <returns>R², or NaN if the targets are constant, even for perfect predictions.</returns>
    /// <exception cref="ArgumentException">The inputs are empty, differ in length or contain a nonfinite
    /// value.</exception>
    public static double RSquared(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions)
    {
        var (meanSquare, scale) = ScaledError(targets, predictions, squared: true);
        var rms = Math.Sqrt(meanSquare);
        var spread = Stats.PopulationStandardDeviation(targets);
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
            PinnedPrimitives.Multiply(targets, shift, shifted);
            spread = Stats.PopulationStandardDeviation<double>(shifted);
            rms *= shift;
        }

        var ratio = rms / (spread * scale);
        return 1 - ratio * ratio;
    }

    /// <summary>Returns weighted R², equal to 1 − Σw(y − p)² / Σw(y − m)², where y is the target, p the prediction, w
    /// the row weight and m the weighted mean of the targets.</summary>
    /// <remarks>A negative value means that predicting m for every row gives less weighted squared error.</remarks>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="predictions">One finite prediction per target, in matching order.</param>
    /// <param name="weights">One finite, nonnegative weight per row, with at least one positive weight.</param>
    /// <returns>R², or NaN if the targets with positive weight are constant, even for perfect predictions.</returns>
    /// <exception cref="ArgumentException">The inputs are empty, differ in length or contain a nonfinite value, or the
    /// weights are negative or all zero.</exception>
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
        PinnedPrimitives.Subtract(targets, predictions, errors);
        PinnedPrimitives.Abs(errors, errors);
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
                PinnedPrimitives.Multiply(errors, errors, errors);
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
