// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Fits a sequence of trees that add corrections to the log odds of the positive label.</summary>
/// <remarks>Create a plan with <see cref="TreeClassifiers.BoostedTrees"/>. Each row needs a feature vector
/// and a label. Training and prediction allow NaN for missing features and reject infinity.
/// For a fixed seed, changing the number of workers leaves the fitted model unchanged.</remarks>
public sealed class BoostedTreesClassifier : BinaryClassifier<BoostedTreesClassificationModel>
{
    internal BoostedTreesClassifier(int trees, double learningRate, double positiveWeight, LabelRule? labelRule,
        RegressionTreeRegressor tree, double rowShare, double columnShare) : base(labelRule)
    {
        Trees = trees;
        LearningRate = learningRate;
        PositiveWeight = positiveWeight;
        Tree = tree;
        RowShare = rowShare;
        ColumnShare = columnShare;
    }

    /// <summary>Gets the requested tree count. With early stopping this is an upper limit.</summary>
    public int Trees { get; }

    /// <summary>Gets the fraction of each tree's log-odds correction added to the current prediction.</summary>
    public double LearningRate { get; }

    /// <summary>Gets the multiplier applied to the training weight of each positive row.</summary>
    /// <remarks>
    /// With a multiplier of 3, a positive example contributes three times its original weight, including
    /// toward the minimum leaf size. The starting odds triple. A multiplier above one can also raise
    /// predicted probabilities on new rows. The multiplier leaves held-out scoring weights unchanged.
    /// <para>Subtracting the natural logarithm of the multiplier from fitted log odds reverses a simple
    /// change in odds. Weighting can also change the splits and the effect of penalties. Check probabilities on
    /// representative data. A fit throws <see cref="OverflowException"/> if a positive training weight
    /// becomes zero or nonfinite after multiplication.</para>
    /// </remarks>
    public double PositiveWeight { get; }

    /// <summary>Gets the limits, penalties and categorical feature settings shared by all trees.</summary>
    public RegressionTreeRegressor Tree { get; }

    /// <summary>Gets the fraction of training rows sampled without replacement to fit each tree.</summary>
    public double RowShare { get; }

    /// <summary>Gets the fraction of feature columns sampled without replacement for each tree.</summary>
    public double ColumnShare { get; }

    /// <summary>Gets whether a feature may be missing. NaN follows the learned direction at each split.
    /// Infinity is invalid.</summary>
    public override bool AcceptsMissingFeatures => true;

    /// <summary>Gets whether this plan supports row weights. Boosted trees accept nonnegative weights.</summary>
    /// <remarks>
    /// For rows with the same label, a weight of 2 counts twice as much as a weight of 1 in the sums
    /// used for training. <see cref="RegressionTreeRegressor.MinRowsPerLeaf"/> uses total effective weight.
    /// If the total for a tree is less than twice that limit, the tree cannot split. Rescaling every
    /// weight can change the effects of penalties and size limits.
    /// <para>After zero-weight rows are removed, numeric binning and random row selection ignore the
    /// magnitudes of the weights. Weights can affect which category codes are pooled. Duplicating rows
    /// can therefore give a different model.</para>
    /// </remarks>
    public override bool AcceptsWeights => true;

    internal BoostingSettings Settings => new(BinaryLogLoss.Instance, Tree, LearningRate, RowShare, ColumnShare);

    // Only the private copy used by FitWithProgress carries a monitor. The caller's plan stays reusable.
    private BoostingProgress? Progress { get; init; }

    /// <summary>Fits all requested trees and reports each completed round.</summary>
    /// <param name="features">A nonempty matrix with one observation per row and one feature per column.
    /// Use NaN for a missing feature. Keep borrowed inputs unchanged until the call returns.</param>
    /// <param name="targets">One label per row, matching the label rule. Both labels must occur among
    /// the training rows with positive weight.</param>
    /// <param name="progress">A fresh monitor for this fit. Other threads can poll <see cref="BoostingProgress.Read"/>.</param>
    /// <param name="weights">One finite nonnegative weight per row, or null for equal weights.
    /// At least one weight must be positive.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>A fitted classifier with all requested trees and no early stopping report.</returns>
    /// <remarks>A round completes after updating predictions for all training rows, including rows outside
    /// that tree's sample. Without a holdout, the monitor's score fields stay null.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The matrix, labels, weights or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">The monitor has already been used.</exception>
    /// <exception cref="OverflowException">A weight or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesClassificationModel FitWithProgress(Tensor<double> features, double[] targets, BoostingProgress progress,
        double[]? weights = null, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();
        progress.Begin(Trees);
        var observed = new BoostedTreesClassifier(Trees, LearningRate, PositiveWeight, LabelRule, Tree, RowShare, ColumnShare)
        {
            Progress = progress,
        };
        return weights is null ? observed.Fit(features, targets, options, cancellationToken)
            : observed.FitWeighted(features, targets, weights, options, cancellationToken);
    }

    /// <summary>Plans a fit that scores its probabilities on held-out rows and keeps the best number of trees.</summary>
    /// <remarks>
    /// <para><see cref="Trees"/> is then the largest number of trees. Each tree learns from the training
    /// rows alone. Selecting the tree count on the holdout can make that score optimistic. Evaluate the
    /// chosen model on separate test rows.</para>
    /// <para>The fit watches every score. It ends as soon as one of them has not improved for <paramref name="patience"/> trees
    /// in a row, and keeps the number of trees that was best for that score. If several run out of patience after the same
    /// tree, the first in the list decides. The first also decides if no score runs out of patience by the last tree. The
    /// fewest trees win a tie. <see cref="EarlyStoppingClassificationReport.EndedBy"/> says which score ended the fit.</para>
    /// <para>The scores use the supplied row weights. <see cref="PositiveWeight"/> affects training only.</para>
    /// </remarks>
    /// <param name="holdout">The rows to hold out. It must have one fold. For a rare outcome,
    /// <see cref="Splits.StratifiedHoldout"/> keeps positive rows on both sides.</param>
    /// <param name="patience">Stop after this many trees in a row without a better score.</param>
    /// <param name="scores">The scores to watch, such as <see cref="ValidationScore.LogLoss"/> and
    /// <see cref="ValidationScore.AveragePrecision"/>, or null for the log loss alone.</param>
    /// <returns>A new early stopping plan. The original plan still fits all requested trees.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="holdout"/> is null.</exception>
    /// <exception cref="ArgumentException">The split has more than one fold, the list of scores is empty, a score is null, two
    /// have the same name, a score needs several declared classes, or a score uses different labels from this
    /// plan.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The patience is not positive.</exception>
    public EarlyStoppingClassifier StopEarly(ValidationSplit holdout, int patience = 50,
        IReadOnlyList<ValidationScore>? scores = null)
    {
        ArgumentNullException.ThrowIfNull(holdout);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(patience);
        if (holdout.Folds != 1)
        {
            throw new ArgumentException("Early stopping needs a split with one fold, such as a holdout.", nameof(holdout));
        }

        ValidationScore[] watched = scores is null ? [ValidationScore.LogLoss] : [.. scores];
        if (watched.Length == 0)
        {
            throw new ArgumentException("Supply at least one score.", nameof(scores));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var score in watched)
        {
            if (score is null || !names.Add(score.Name))
            {
                throw new ArgumentException("Supply scores that have different names, and no null.", nameof(scores));
            }

            if (score.Input == ScoreInput.ClassProbabilities)
            {
                throw score.NeedsSeveralClasses(nameof(scores));
            }

            if (score.DecisionRule is { } rule &&
                (rule.PositiveLabel != LabelRule.PositiveLabel || rule.NegativeLabel != LabelRule.NegativeLabel))
            {
                throw new ArgumentException($"The labels for '{score.Name}' must match the classifier's labels.", nameof(scores));
            }
        }

        return new EarlyStoppingClassifier(this, holdout, patience, watched);
    }

    /// <inheritdoc/>
    protected override BoostedTreesClassificationModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken) =>
        FitWeightedCore(features, targets, [], options, cancellationToken);

    /// <inheritdoc/>
    protected override BoostedTreesClassificationModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var run = new BoostingRun(Settings, features, targets, WeighPositives(targets, weights), options, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Progress?.Publish(0);
        for (var i = 0; i < Trees; i++)
        {
            run.AddTree();
            cancellationToken.ThrowIfCancellationRequested();
            Progress?.Publish(i + 1);
        }

        return new BoostedTreesClassificationModel(run.GetEnsemble(Trees), LabelRule, null);
    }

    // The targets are 1 or 0. Without weights every row counts once, and so no weights can come back.
    internal ReadOnlySpan<double> WeighPositives(ReadOnlySpan<double> targets, ReadOnlySpan<double> weights)
    {
        if (PositiveWeight == 1)
        {
            return weights;
        }

        var weighed = new double[targets.Length];
        for (var i = 0; i < weighed.Length; i++)
        {
            var weight = weights.IsEmpty ? 1 : weights[i];
            weighed[i] = targets[i] == 1 ? weight * PositiveWeight : weight;
            if (!(weighed[i] > 0 && double.IsFinite(weighed[i])))
            {
                throw new OverflowException("The weight of a positive row is outside the range of a double after multiplying it "
                    + "by the positive weight.");
            }
        }

        return weighed;
    }
}
