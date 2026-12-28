// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning.Trees;

/// <summary>What boosting makes small: how the cost of a prediction grows with its error.</summary>
/// <remarks>With r for a target minus its prediction, each tree learns the slope of the loss, which says how far and in which
/// direction to move the predictions. The largest errors pull hardest on the squared loss.</remarks>
public sealed class RegressionLoss
{
    private const double TuningConstant = 1.345;
    private const double DeviationToSigma = 1.4826;

    private readonly double _threshold;

    // The threshold is infinite for the squared loss and 0 for the absolute loss, the two limits of the Huber loss.
    private RegressionLoss(double threshold) => _threshold = threshold;

    /// <summary>Half the squared error, r²/2. Boosting starts from the mean of the targets.</summary>
    public static RegressionLoss Squared { get; } = new(double.PositiveInfinity);

    /// <summary>The absolute error, |r|. Boosting starts from the median of the targets.</summary>
    /// <remarks>Each leaf moves its rows by the median of their errors. The penalties of a tree affect where it splits, but
    /// not that median.</remarks>
    public static RegressionLoss Absolute { get; } = new(0);

    /// <summary>Gets the error at which the Huber loss changes from squared to absolute, or null for the other losses.</summary>
    public double? Threshold => _threshold is > 0 and < double.PositiveInfinity ? _threshold : null;

    internal bool UsesMedian => _threshold == 0;

    /// <summary>
    /// The Huber loss, r²/2 for errors up to the threshold t and t(|r| − t/2) for larger ones. Boosting starts from the mean of
    /// the targets.
    /// </summary>
    /// <remarks>An error beyond the threshold pulls on a tree only as hard as one at the threshold.</remarks>
    /// <param name="threshold">The error at which the loss changes, in the units of the targets.
    /// <see cref="GetHuberThreshold"/> suggests one.</param>
    /// <exception cref="ArgumentOutOfRangeException">The threshold is not positive and finite.</exception>
    public static RegressionLoss Huber(double threshold)
    {
        // The comparison is false for NaN.
        if (!(threshold > 0 && double.IsFinite(threshold)))
        {
            throw new ArgumentOutOfRangeException(nameof(threshold), threshold, "The threshold must be positive and finite.");
        }

        return new RegressionLoss(threshold);
    }

    /// <summary>Works out a threshold for <see cref="Huber"/> from the spread of some targets.</summary>
    /// <remarks>
    /// <para>The usual rule is 1.345 × 1.4826 × the median distance of the targets from their median. With the first factor,
    /// the loss of <see href="https://doi.org/10.1214/aoms/1177703732">Huber (1964)</see> needs about 5% more rows than the
    /// squared loss to estimate the mean of normal values as accurately. The second factor makes the median distance estimate
    /// a standard deviation.</para>
    /// <para>The median distance is 0 if more than half of the targets are equal. The result is then 1.345 × the mean distance from
    /// the median, and <see cref="HuberThreshold.UsesMeanDeviation"/> is true.</para>
    /// <para>Use only training targets. In cross-validation, a threshold from every target lets the held-out rows affect
    /// the fits, if only through this one number.</para>
    /// </remarks>
    /// <param name="targets">The training targets.</param>
    /// <exception cref="ArgumentException">There are no targets, one is not finite, or all are equal.</exception>
    /// <exception cref="OverflowException">The threshold is outside the range of a double.</exception>
    public static HuberThreshold GetHuberThreshold(ReadOnlySpan<double> targets)
    {
        if (targets.IsEmpty)
        {
            throw new ArgumentException("Supply at least one target.", nameof(targets));
        }

        DenseData.CheckTargets(targets);
        var distances = new double[targets.Length];
        PinnedPrimitives.Subtract(targets, Stats.Median(targets), distances);
        PinnedPrimitives.Abs(distances, distances);
        var median = Stats.Median<double>(distances);
        var usesMean = median == 0;
        var threshold = usesMean
            ? TuningConstant * TrainingMean.Compute(distances).Mean
            : TuningConstant * DeviationToSigma * median;
        if (threshold == 0)
        {
            throw new ArgumentException("The targets do not vary, so they give no threshold.", nameof(targets));
        }

        return double.IsFinite(threshold)
            ? new HuberThreshold(threshold, usesMean)
            : throw new OverflowException("The threshold is outside the finite double range.");
    }

    /// <summary>
    /// Scores predictions as this loss does. Lower is better.
    /// </summary>
    /// <remarks>The squared loss gives the root mean squared error and the absolute loss the mean absolute error, both in the
    /// units of the targets. The Huber loss gives its weighted mean, in squared units.</remarks>
    /// <param name="targets">One finite target per row.</param>
    /// <param name="predictions">One finite prediction per row.</param>
    /// <param name="weights">One finite weight of 0 or more per row, with at least one above 0.</param>
    /// <exception cref="ArgumentException">The lengths differ or a value is not valid.</exception>
    /// <exception cref="OverflowException">The score is outside the range of a double.</exception>
    public double Score(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions, ReadOnlySpan<double> weights)
    {
        if (UsesMedian)
        {
            return Metrics.MeanAbsoluteError(targets, predictions, weights);
        }

        if (Threshold is not { } threshold)
        {
            return Metrics.RootMeanSquaredError(targets, predictions, weights);
        }

        if (predictions.Length != targets.Length)
        {
            throw new ArgumentException("Supply one prediction per target.", nameof(predictions));
        }

        DenseData.CheckTargets(targets);
        if (!TensorPrimitives.IsFiniteAll(predictions))
        {
            throw new ArgumentException("Every prediction must be finite.", nameof(predictions));
        }

        RowWeights.Check(weights, targets.Length);
        var scaled = RowWeights.Scale(weights);

        // The sum of the losses can overflow although their mean fits. Each scaled weight is below 1, so dividing it by a
        // power of two above the number of rows keeps the sum in range. Do that only for such a sum, because it can round
        // the smallest losses to zero.
        foreach (var share in (ReadOnlySpan<double>)[1, Math.ScaleB(1, -1 - Math.ILogB(targets.Length))])
        {
            var (sum, total) = (0.0, 0.0);
            for (var i = 0; i < targets.Length; i++)
            {
                if (scaled[i] == 0)
                {
                    // The loss can be infinite, and 0 times infinity is NaN.
                    continue;
                }

                var weight = scaled[i] * share;
                var error = Math.Abs(targets[i] - predictions[i]);
                sum += weight * (error <= threshold ? 0.5 * error * error : threshold * (error - (0.5 * threshold)));
                total += weight;
            }

            if (double.IsFinite(sum))
            {
                return sum / total;
            }
        }

        throw new OverflowException("The Huber loss is outside the finite double range.");
    }

    // The mean or median of values with positive weights, or of values that all count once.
    internal double GetCenter(ReadOnlySpan<double> values, ReadOnlySpan<double> weights) => (UsesMedian, weights.IsEmpty) switch
    {
        (true, true) => Stats.Median(values),
        (true, false) => WeightedMoments.Median(values, weights),
        (false, true) => TrainingMean.Compute(values).Mean,
        (false, false) => WeightedMoments.Mean(values, weights).Mean,
    };

    // Turns each error into the value that the next tree learns, which is minus the slope of the loss.
    internal void ClipErrors(double[] errors)
    {
        for (var i = 0; i < errors.Length; i++)
        {
            errors[i] = UsesMedian ? Math.Sign(errors[i]) : Math.Clamp(errors[i], -_threshold, _threshold);
        }
    }
}
