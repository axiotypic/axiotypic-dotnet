// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Fits a sequence of trees that add corrections to a starting prediction.</summary>
/// <remarks>Create a plan with <see cref="TreeRegressors.BoostedTrees"/>. Each row needs a feature vector
/// and a finite response. Training and prediction allow NaN for missing features and reject infinity.
/// For a fixed seed, changing the number of workers leaves the fitted model unchanged.</remarks>
public sealed class BoostedTreesRegressor : Regressor<BoostedTreesRegressionModel>
{
    internal BoostedTreesRegressor(int trees, double learningRate, RegressionLoss loss, RegressionTreeRegressor tree,
        double rowShare, double columnShare)
    {
        Trees = trees;
        LearningRate = learningRate;
        Loss = loss;
        Tree = tree;
        RowShare = rowShare;
        ColumnShare = columnShare;
    }

    /// <summary>Gets the requested tree count. With early stopping this is an upper limit.</summary>
    public int Trees { get; }

    /// <summary>Gets the fraction of each tree's correction added to the current prediction.</summary>
    public double LearningRate { get; }

    /// <summary>Gets the loss that determines the starting value and how each tree learns from residuals.</summary>
    public RegressionLoss Loss { get; }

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
    /// A row with weight 2 counts twice as much as a row with weight 1 in a weighted mean or median.
    /// <see cref="RegressionTreeRegressor.MinRowsPerLeaf"/> uses total weight.
    /// If the total for a tree is less than twice that limit, the tree cannot split. Rescaling every
    /// weight can change the effects of penalties and size limits.
    /// <para>After zero-weight rows are removed, numeric binning and random row selection ignore the
    /// magnitudes of the weights. Weights can affect which category codes are pooled. Duplicating rows
    /// can therefore give a different model.</para>
    /// </remarks>
    public override bool AcceptsWeights => true;

    internal BoostingSettings Settings => new(Loss, Tree, LearningRate, RowShare, ColumnShare);

    // Only the private copy used by FitWithProgress carries a monitor. The caller's plan stays reusable.
    private BoostingProgress? Progress { get; init; }

    /// <summary>Fits all requested trees and reports each completed round.</summary>
    /// <param name="features">A nonempty matrix with one observation per row and one feature per column.
    /// Use NaN for a missing feature. Keep borrowed inputs unchanged until the call returns.</param>
    /// <param name="targets">One finite response per row, in feature row order.</param>
    /// <param name="progress">A fresh monitor for this fit. Other threads can poll <see cref="BoostingProgress.Read"/>.</param>
    /// <param name="weights">One finite nonnegative weight per row, or null for equal weights.
    /// At least one weight must be positive.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>A fitted regression model with all requested trees and no early stopping report.</returns>
    /// <remarks>A round completes after updating predictions for all training rows, including rows outside
    /// that tree's sample. Without a holdout, the monitor's score fields stay null.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The matrix, targets, weights or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">The monitor has already been used.</exception>
    /// <exception cref="OverflowException">A residual or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesRegressionModel FitWithProgress(Tensor<double> features, double[] targets, BoostingProgress progress,
        double[]? weights = null, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();
        progress.Begin(Trees);
        // Use the base regressor's validation and treatment of zero and unit weights.
        var observed = new BoostedTreesRegressor(Trees, LearningRate, Loss, Tree, RowShare, ColumnShare) { Progress = progress };
        return weights is null ? observed.Fit(features, targets, options, cancellationToken)
            : observed.FitWeighted(features, targets, weights, options, cancellationToken);
    }

    /// <summary>Plans a fit that watches its error on held-out rows and keeps the best number of trees.</summary>
    /// <remarks>
    /// <para><see cref="Trees"/> is then the largest number of trees. Each tree learns from the training
    /// rows alone. Selecting the tree count on the holdout can make that score optimistic. Evaluate the
    /// chosen model on separate test rows.</para>
    /// <para>The first metric chooses the number of trees. The scores of the others are only recorded. The fewest trees win a
    /// tie. If no number of trees beats the starting value, the model has no trees.</para>
    /// </remarks>
    /// <param name="holdout">The rows to hold out. It must have one fold, such as <see cref="Splits.Holdout"/> or
    /// <see cref="Splits.GroupHoldout"/>.</param>
    /// <param name="patience">Stop after this many trees in a row without a better score.</param>
    /// <param name="metrics">The scores to watch, or null for <see cref="RegressionLoss.Score"/>. Each gets the weights of the
    /// held-out rows, which are 1 for a fit without weights.</param>
    /// <param name="higherIsBetter">Whether a higher value of the first metric is better. Leave it false if
    /// <paramref name="metrics"/> is null, because a lower loss is always better.</param>
    /// <returns>A new early stopping plan. The original plan still fits all requested trees.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="holdout"/> is null.</exception>
    /// <exception cref="ArgumentException">The split has more than one fold, the list of metrics is empty or has a null, or
    /// <paramref name="higherIsBetter"/> is true without a list of metrics.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The patience is not positive.</exception>
    public EarlyStoppingRegressor StopEarly(ValidationSplit holdout, int patience = 50,
        IReadOnlyList<WeightedRegressionMetric>? metrics = null, bool higherIsBetter = false)
    {
        ArgumentNullException.ThrowIfNull(holdout);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(patience);
        if (holdout.Folds != 1)
        {
            throw new ArgumentException("Early stopping needs a split with one fold, such as a holdout.", nameof(holdout));
        }

        if (metrics is null && higherIsBetter)
        {
            throw new ArgumentException("A lower loss is always better. Supply the metric for which a higher value is better.",
                nameof(higherIsBetter));
        }

        WeightedRegressionMetric[] watched = metrics is null ? [Loss.Score] : [.. metrics];
        if (watched.Length == 0 || Array.IndexOf(watched, null) >= 0)
        {
            throw new ArgumentException("Supply at least one metric, and no null.", nameof(metrics));
        }

        return new EarlyStoppingRegressor(this, holdout, patience, watched, higherIsBetter);
    }

    /// <inheritdoc/>
    protected override BoostedTreesRegressionModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken) =>
        FitWeightedCore(features, targets, [], options, cancellationToken);

    /// <inheritdoc/>
    protected override BoostedTreesRegressionModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var run = new BoostingRun(Settings, features, targets, weights, options, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Progress?.Publish(0);
        for (var i = 0; i < Trees; i++)
        {
            run.AddTree();
            cancellationToken.ThrowIfCancellationRequested();
            Progress?.Publish(i + 1);
        }

        return new BoostedTreesRegressionModel(run.GetEnsemble(Trees), null);
    }
}
