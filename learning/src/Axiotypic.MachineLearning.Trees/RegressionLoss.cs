// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>What boosting makes small: how the cost of a prediction grows with its error.</summary>
/// <remarks>With r for a target minus its prediction, each tree learns the slope of the loss, which says how far and in which
/// direction to move the predictions. The largest errors pull hardest on the squared loss.</remarks>
public sealed class RegressionLoss : IBoostingLoss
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

    bool IBoostingLoss.UsesMedian => UsesMedian;

    bool IBoostingLoss.HasCurvature => false;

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
        var center = Stats.Median(targets);
        PinnedPrimitives.Subtract(targets, center, distances);
        PinnedPrimitives.Abs(distances, distances);
        var median = Stats.Median<double>(distances);
        var usesMean = median == 0;
        var threshold = usesMean
            ? MeanThreshold(targets, center, distances)
            : TuningConstant * DeviationToSigma * median;
        if (threshold == 0 && !targets.ContainsAnyExcept(center))
        {
            throw new ArgumentException("The targets do not vary, so they give no threshold.", nameof(targets));
        }

        return threshold > 0 && double.IsFinite(threshold)
            ? new HuberThreshold(threshold, usesMean)
            : throw new OverflowException("The threshold is outside the finite double range.");
    }

    private static double MeanThreshold(ReadOnlySpan<double> targets, double center, double[] distances)
    {
        if (TensorPrimitives.IsFiniteAll<double>(distances))
        {
            var mean = TrainingMean.Compute(distances).Mean;
            if (double.IsNormal(mean))
            {
                return TuningConstant * mean;
            }
        }

        // A distance can overflow, or the mean can round to zero before multiplying by the tuning constant.
        var sum = new ExactProductSum();
        foreach (var target in targets)
        {
            if (target != center)
            {
                sum.AddMagnitude(ExactProductSum.Difference(target, center));
            }
        }

        sum.Multiply(TuningConstant);
        return sum.GetSum(targets.Length);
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
            return CheckScore(Metrics.MeanAbsoluteError(targets, predictions, weights));
        }

        if (Threshold is not { } threshold)
        {
            return CheckScore(Metrics.RootMeanSquaredError(targets, predictions, weights));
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
        var (sum, total) = (0.0, 0.0);
        for (var i = 0; i < targets.Length; i++)
        {
            var weight = weights[i];
            total += weight;
            if (weight == 0 || targets[i] == predictions[i])
            {
                continue;
            }

            var error = Math.Abs(targets[i] - predictions[i]);
            var loss = error <= threshold ? 0.5 * error * error : threshold * (error - (0.5 * threshold));
            var term = weight * loss;
            if (!double.IsNormal(loss) || !double.IsNormal(term))
            {
                return ExactHuberScore(targets, predictions, weights, threshold);
            }

            sum += term;
        }

        var score = sum / total;
        return double.IsFinite(total) && score < double.MaxValue / 2
            ? score : ExactHuberScore(targets, predictions, weights, threshold);
    }

    // A single loss can overflow, or its share of the weight can round to zero. In either case, round only
    // after dividing the weighted sum by the total weight.
    private static double ExactHuberScore(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights, double threshold)
    {
        var sum = new ExactProductSum();
        for (var i = 0; i < targets.Length; i++)
        {
            if (weights[i] == 0 || targets[i] == predictions[i])
            {
                continue;
            }

            var loss = ExactProductSum.Difference(targets[i], predictions[i]);
            if (Math.Abs(targets[i] - predictions[i]) <= threshold)
            {
                loss.Multiply(loss);
                loss.Multiply(weights[i], -1);
            }
            else
            {
                loss.Multiply(loss.Sign);
                loss.AddProduct(-threshold, 1, -1);
                loss.Multiply(threshold);
                loss.Multiply(weights[i]);
            }

            sum.Add(loss);
        }

        return CheckScore(sum.GetSum(ExactDotProduct.Sum(weights, CancellationToken.None)));
    }

    private static double CheckScore(double score) => double.IsFinite(score)
        ? score : throw new OverflowException("The score is outside the finite double range.");

    // The mean or median of values with positive weights, or of values that all count once.
    internal double GetCenter(ReadOnlySpan<double> values, ReadOnlySpan<double> weights) => (UsesMedian, weights.IsEmpty) switch
    {
        (true, true) => Stats.Median(values),
        (true, false) => WeightedMoments.Median(values, weights),
        (false, true) => TrainingMean.Compute(values).Mean,
        (false, false) => WeightedMoments.Mean(values, weights).Mean,
    };

    double IBoostingLoss.GetCenter(ReadOnlySpan<double> targets, ReadOnlySpan<double> weights) => GetCenter(targets, weights);

    // Turns each error into the value that the next tree learns, which is minus the slope of the loss.
    void IBoostingLoss.GetSteps(double[] targets, double[] predictions, double[] steps, double[] curvatures)
    {
        PinnedPrimitives.Subtract(targets, predictions, steps);
        if (!TensorPrimitives.IsFiniteAll<double>(steps))
        {
            throw new OverflowException("The targets are so far apart that an error is outside the finite double range.");
        }

        for (var i = 0; i < steps.Length; i++)
        {
            steps[i] = UsesMedian ? Math.Sign(steps[i]) : Math.Clamp(steps[i], -_threshold, _threshold);
        }
    }
}
