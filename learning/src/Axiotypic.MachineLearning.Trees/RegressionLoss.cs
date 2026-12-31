// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Defines how the cost of an error grows and which corrections a boosted regression tree learns.</summary>
/// <remarks>Write the residual as <c>r = target − prediction</c>. A positive residual calls for a higher
/// prediction. The different losses control how strongly a large residual influences the next tree.
/// <see cref="Score"/> reports an error measure for comparing predictions on held-out rows.</remarks>
public sealed class RegressionLoss : IBoostingLoss
{
    private const double TuningConstant = 1.345;
    private const double DeviationToSigma = 1.4826;

    private readonly double _threshold;

    // The threshold is infinite for the squared loss and 0 for the absolute loss, the two limits of the Huber loss.
    private RegressionLoss(double threshold) => _threshold = threshold;

    /// <summary>Gets the loss <c>r² / 2</c>. Boosting starts at the mean target and fits each tree to the residuals.</summary>
    /// <remarks>Doubling an error quadruples its loss. <see cref="Score"/> reports root mean squared error.</remarks>
    public static RegressionLoss Squared { get; } = new(double.PositiveInfinity);

    /// <summary>Gets the loss <c>|r|</c>. Boosting starts at the median target.</summary>
    /// <remarks>The tree chooses splits using the signs of the residuals. Each leaf then uses the median
    /// residual of its sampled rows as its correction before applying the learning rate. Penalties can
    /// change the splits. The median itself uses only the residuals and any row weights.</remarks>
    public static RegressionLoss Absolute { get; } = new(0);

    /// <summary>Gets the absolute residual where Huber loss changes from quadratic to linear growth,
    /// or null for squared or absolute loss.</summary>
    public double? Threshold => _threshold is > 0 and < double.PositiveInfinity ? _threshold : null;

    internal bool UsesMedian => _threshold == 0;

    // Keep the loss's overflow checks, including when every row counts once.
    internal ValidationScore DefaultScore
    {
        get
        {
            var name = Threshold is not null ? nameof(Huber)
                : UsesMedian ? nameof(Metrics.MeanAbsoluteError) : nameof(Metrics.RootMeanSquaredError);
            return ValidationScore.FromMetrics(name, UnweightedScore, Score, BestScore.Smallest);
        }
    }

    private double UnweightedScore(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions) =>
        Threshold is { } threshold ? HuberScore(targets, predictions, [], threshold)
        : CheckScore(UsesMedian ? Metrics.MeanAbsoluteError(targets, predictions)
            : Metrics.RootMeanSquaredError(targets, predictions));

    bool IBoostingLoss.UsesMedian => UsesMedian;

    bool IBoostingLoss.HasCurvature => false;

    /// <summary>Creates a loss that limits how strongly large errors influence the next tree.</summary>
    /// <param name="threshold">Positive finite cutoff in target units. <see cref="GetHuberThreshold"/> suggests one.</param>
    /// <returns>A Huber loss with the specified cutoff.</returns>
    /// <remarks>
    /// For a residual <c>r</c> and cutoff <c>t</c>, the loss is <c>r² / 2</c> when <c>|r| ≤ t</c>
    /// and <c>t × (|r| − t / 2)</c> otherwise. Boosting starts at the mean target. The tree learns
    /// residuals clipped to the interval from <c>−t</c> to <c>t</c>. For example, with a cutoff of 2,
    /// a residual of 5 contributes 2 to the tree's training targets but incurs a loss of 8.
    /// </remarks>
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

    /// <summary>Suggests a cutoff for <see cref="Huber"/> from the spread of the training targets.</summary>
    /// <param name="targets">Finite training targets with at least two distinct values.</param>
    /// <returns>The cutoff in target units and a flag indicating whether the mean distance was used.</returns>
    /// <remarks>
    /// Find the median target, then the absolute distance of each target from it. The usual cutoff is
    /// <c>1.345 × 1.4826 × median distance</c>. For normally distributed data, the factor 1.4826 puts
    /// the median distance on the scale of a standard deviation. The 1.345 factor is a conventional choice
    /// for <see href="https://doi.org/10.1214/aoms/1177703732">Huber loss</see>.
    /// <para>If the median distance is zero, the cutoff is <c>1.345 × mean distance</c>. For targets
    /// 2, 2 and 5 the distances are 0, 0 and 3, so this fallback gives 1.345. In cross-validation
    /// compute the cutoff separately on each training set to keep test targets out of the fit.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// using Axiotypic.MachineLearning.Trees;
    ///
    /// var cutoff = RegressionLoss.GetHuberThreshold([2, 2, 5]);
    /// var loss = RegressionLoss.Huber(cutoff.Value);
    /// var plan = TreeRegressors.BoostedTrees(loss: loss);
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">There are no targets, one is nonfinite or all are equal.</exception>
    /// <exception cref="OverflowException">The cutoff cannot be represented as a positive finite double.</exception>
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

    /// <summary>Scores predictions using the error measure associated with this loss. Lower is better.</summary>
    /// <param name="targets">One finite observed value per row.</param>
    /// <param name="predictions">One finite prediction per row, in the same order.</param>
    /// <param name="weights">One finite nonnegative weight per row, with at least one positive weight.
    /// Use all ones to count each row equally.</param>
    /// <returns>Weighted root mean squared error for <see cref="Squared"/>, weighted mean absolute error
    /// for <see cref="Absolute"/> or the weighted mean Huber loss for <see cref="Huber"/>.</returns>
    /// <remarks>Each weighted mean divides by the sum of the weights. The first two scores are in target
    /// units and the Huber score is in squared target units. For residuals 0 and 4 with equal weights,
    /// the squared option gives <c>sqrt((0² + 4²) / 2)</c>, about 2.83, and the absolute option gives 2.</remarks>
    /// <exception cref="ArgumentException">The lengths differ or a value is invalid.</exception>
    /// <exception cref="OverflowException">The score is outside the finite double range.</exception>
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
        return HuberScore(targets, predictions, weights, threshold);
    }

    private static double HuberScore(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions,
        ReadOnlySpan<double> weights, double threshold)
    {
        var (sum, total) = (0.0, 0.0);
        for (var i = 0; i < targets.Length; i++)
        {
            var weight = weights.IsEmpty ? 1 : weights[i];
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
            var weight = weights.IsEmpty ? 1 : weights[i];
            if (weight == 0 || targets[i] == predictions[i])
            {
                continue;
            }

            var loss = ExactProductSum.Difference(targets[i], predictions[i]);
            if (Math.Abs(targets[i] - predictions[i]) <= threshold)
            {
                loss.Multiply(loss);
                loss.Multiply(weight, -1);
            }
            else
            {
                loss.Multiply(loss.Sign);
                loss.AddProduct(-threshold, 1, -1);
                loss.Multiply(threshold);
                loss.Multiply(weight);
            }

            sum.Add(loss);
        }

        return CheckScore(weights.IsEmpty ? sum.GetSum(targets.Length)
            : sum.GetSum(ExactDotProduct.Sum(weights, CancellationToken.None)));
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
