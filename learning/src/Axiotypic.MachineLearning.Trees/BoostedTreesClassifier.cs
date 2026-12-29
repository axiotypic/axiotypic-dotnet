// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Fits trees one after another to predict the probability of the positive label.</summary>
/// <remarks>Create a plan with <see cref="TreeClassifiers.BoostedTrees"/>. Training borrows the inputs. Training and prediction
/// accept NaN for a missing feature and reject infinity. One seed gives the same model for any number of workers.</remarks>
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

    /// <summary>Gets the number of trees to fit.</summary>
    public int Trees { get; }

    /// <summary>Gets the part of each tree's correction that the model uses.</summary>
    public double LearningRate { get; }

    /// <summary>Gets what the weight of each positive row is multiplied by.</summary>
    /// <remarks>
    /// <para>A value of 3 has the same effect as three copies of each positive row, also in
    /// <see cref="RegressionTreeRegressor.MinRowsPerLeaf"/>. The model then learns from data in which the outcome is more common
    /// than it really is, so its probabilities are too high. A value below 1 makes them too low.</para>
    /// <para>A model that fits well gives about this many times the true odds. Subtract the logarithm of this value from
    /// the log odds to correct for most of that. To use the probabilities as they are, leave the value at 1. Average precision
    /// depends only on the order of the probabilities, so it can judge a model with any value.</para>
    /// <para>A fit throws <see cref="OverflowException"/> if this value times the weight of a row is too large or too small for
    /// a double.</para>
    /// </remarks>
    public double PositiveWeight { get; }

    /// <summary>Gets the limits and penalties of each tree.</summary>
    public RegressionTreeRegressor Tree { get; }

    /// <summary>Gets the share of the training rows that each tree learns from.</summary>
    public double RowShare { get; }

    /// <summary>Gets the share of the columns that each tree can split on.</summary>
    public double ColumnShare { get; }

    /// <inheritdoc/>
    public override bool AcceptsMissingFeatures => true;

    /// <summary>Whether this plan can use row weights. It always can.</summary>
    /// <remarks>
    /// <para>A row with weight 2 counts as two copies of that row in the starting value, the leaves, the choice of splits and
    /// <see cref="RegressionTreeRegressor.MinRowsPerLeaf"/>. That limit is therefore a total weight. Multiplying every
    /// weight by the same number changes the effect of the penalties and the limits.</para>
    /// <para>If all the weights add up to 1, the model has no splits and predicts one probability for every row. Divide such
    /// weights by their mean first.</para>
    /// <para>The weights do not affect the edges of the bins, or which rows a tree samples. A model can then differ from one
    /// fitted to repeated rows if a column has more than 254 different values, or if <see cref="RowShare"/> is below 1.</para>
    /// </remarks>
    public override bool AcceptsWeights => true;

    internal BoostingSettings Settings => new(BinaryLogLoss.Instance, Tree, LearningRate, RowShare, ColumnShare);

    // Only the private copy used by FitWithProgress carries a monitor. The caller's plan stays reusable.
    private BoostingProgress? Progress { get; init; }

    /// <summary>Fits all requested trees and reports completed rounds to a monitor for this call.</summary>
    /// <remarks>
    /// This call borrows the inputs. Supply weights as for FitWeighted, or leave them null for an unweighted fit.
    /// A round completes after the tree updates the predictions on all training rows. The score fields stay null.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The monitor already belongs to a fit.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No model is returned.</exception>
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
    /// <para><see cref="Trees"/> is then the largest number of trees. The held-out rows never affect a tree. They only decide
    /// how many to keep, so the best score is a little too good. Judge the final model on other rows.</para>
    /// <para>The fit watches every score. It ends as soon as one of them has not improved for <paramref name="patience"/> trees
    /// in a row, and keeps the number of trees that was best for that score. If several run out of patience after the same
    /// tree, the first in the list decides. The first also decides if no score runs out of patience by the last tree. The
    /// fewest trees win a tie. <see cref="EarlyStoppingClassificationReport.EndedBy"/> says which score ended the fit.</para>
    /// <para>The scores use the row weights, but not <see cref="PositiveWeight"/>. They then describe the rows as they are.</para>
    /// </remarks>
    /// <param name="holdout">The rows to hold out. It must have one fold. For a rare outcome,
    /// <see cref="Splits.StratifiedHoldout"/> keeps positive rows on both sides.</param>
    /// <param name="patience">Stop after this many trees in a row without a better score.</param>
    /// <param name="scores">The scores to watch, such as <see cref="ValidationScore.LogLoss"/> and
    /// <see cref="ValidationScore.AveragePrecision"/>, or null for the log loss alone.</param>
    /// <exception cref="ArgumentException">The split has more than one fold, the list of scores is empty, a score is null, two
    /// have the same name, or one counts other labels than this plan.</exception>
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
