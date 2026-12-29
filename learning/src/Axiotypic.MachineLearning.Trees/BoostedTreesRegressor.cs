// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Fits trees one after another, so that each one reduces the errors that the trees before it leave.</summary>
/// <remarks>Create a plan with <see cref="TreeRegressors.BoostedTrees"/>. Training borrows the inputs. Training and prediction
/// accept NaN for a missing feature and reject infinity. Targets must be finite. One seed gives the same model for any
/// number of workers.</remarks>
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

    /// <summary>Gets the number of trees to fit.</summary>
    public int Trees { get; }

    /// <summary>Gets the part of each tree's correction that the model uses.</summary>
    public double LearningRate { get; }

    /// <summary>Gets the loss that the trees reduce.</summary>
    public RegressionLoss Loss { get; }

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
    /// <para>A tree cannot split if the weights of its rows add up to less than twice that limit. If all the weights add up
    /// to 1, the model has no splits and predicts one value for every row. Divide such weights by their mean first.</para>
    /// <para>The weights do not affect the edges of the bins, or which rows a tree samples. A model can then differ from one
    /// fitted to repeated rows if a column has more than 254 different values, or if <see cref="RowShare"/> is below 1.</para>
    /// </remarks>
    public override bool AcceptsWeights => true;

    internal BoostingSettings Settings => new(Loss, Tree, LearningRate, RowShare, ColumnShare);

    // Only the private copy used by FitWithProgress carries a monitor. The caller's plan stays reusable.
    private BoostingProgress? Progress { get; init; }

    /// <summary>Fits all requested trees and reports completed rounds to a monitor for this call.</summary>
    /// <remarks>
    /// This call borrows the inputs. Supply weights as for FitWeighted, or leave them null for an unweighted fit.
    /// A round completes after the tree updates the predictions on all training rows.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The monitor already belongs to a fit.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No model is returned.</exception>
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
    /// <para><see cref="Trees"/> is then the largest number of trees. The held-out rows never affect a tree. They only decide
    /// how many to keep, so the best score is a little too good. Judge the final model on other rows.</para>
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
