// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning.Trees;

/// <summary>Fits boosted trees to most of the rows, and uses the others to decide how many trees to keep.</summary>
/// <remarks>
/// <para>Create a plan with <see cref="BoostedTreesRegressor.StopEarly"/>. The fitted model reports the scores in
/// <see cref="BoostedTreesRegressionModel.EarlyStopping"/>.</para>
/// <para>In cross-validation, each fit holds out part of its own training rows. A split with labels, such as
/// <see cref="Splits.GroupHoldout"/>, has one label for each row that it was made for, so it cannot divide the smaller number
/// of rows in a fold. Use <see cref="Splits.Holdout"/> there, or fit each fold yourself.
/// In nested validation, <c>Validation.EvaluateSelection</c> selects the corresponding labels for each fit from
/// a holdout made for the original rows.</para>
/// <para>A pipeline leaves out the rows of weight 0 before it calls this plan, so a split with labels fails there too. Leave
/// out those rows and their labels yourself.</para>
/// </remarks>
public sealed class EarlyStoppingRegressor : IWeightedRegressor<BoostedTreesRegressionModel>,
    IRowSubsetRegressor<BoostedTreesRegressionModel>
{
    private readonly WeightedRegressionMetric[] _metrics;

    internal EarlyStoppingRegressor(BoostedTreesRegressor plan, ValidationSplit holdout, int patience,
        WeightedRegressionMetric[] metrics, bool higherIsBetter)
    {
        Plan = plan;
        Holdout = holdout;
        Patience = patience;
        _metrics = metrics;
        HigherIsBetter = higherIsBetter;
    }

    /// <summary>Gets the settings of the trees. Its number of trees is the largest that a fit can keep.</summary>
    public BoostedTreesRegressor Plan { get; }

    /// <summary>Gets the split that chooses the rows to hold out.</summary>
    public ValidationSplit Holdout { get; }

    /// <summary>Gets the number of trees in a row without a better score that ends a fit.</summary>
    public int Patience { get; }

    /// <summary>Gets whether a higher value of the first metric is better.</summary>
    public bool HigherIsBetter { get; }

    /// <inheritdoc/>
    public bool AcceptsMissingFeatures => true;

    IRegressor<BoostedTreesRegressionModel> IRowSubsetRegressor<BoostedTreesRegressionModel>.ForRows(int sourceCount,
        int[] rows) => Holdout.RowCount is null ? this
        : new EarlyStoppingRegressor(Plan, Holdout.HoldoutForRows(sourceCount, rows), Patience, _metrics, HigherIsBetter);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split is for another number of rows, or a value is
    /// not valid.</exception>
    /// <exception cref="InvalidOperationException">The first metric gave NaN, so it cannot choose a number of trees.</exception>
    public BoostedTreesRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default) => FitCore(features, targets, null, null, options, cancellationToken);

    /// <inheritdoc/>
    /// <remarks>Both the trees and the scores use the weights. A split without labels, such as <see cref="Splits.Holdout"/>,
    /// divides only the rows with a weight above 0, so the others have no effect. A split with labels divides every row, and those
    /// of weight 0 count toward the share to hold out.</remarks>
    /// <exception cref="ArgumentException">The data have the wrong shape, the split is for another number of rows, a value is not
    /// valid, or too few rows have a weight above 0 to train on some and hold out others.</exception>
    /// <exception cref="InvalidOperationException">The first metric gave NaN, so it cannot choose a number of trees.</exception>
    public BoostedTreesRegressionModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(weights);
        return FitCore(features, targets, weights, null, options, cancellationToken);
    }

    /// <summary>Fits with early stopping and reports completed rounds and the best tree count so far.</summary>
    /// <remarks>
    /// This call borrows the inputs. Supply weights as for FitWeighted, or leave them null for an unweighted fit.
    /// A round completes after all held-out metrics return. The first metric chooses the tree count.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The monitor already belongs to a fit or the first metric gave NaN.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No model is returned.</exception>
    public BoostedTreesRegressionModel FitWithProgress(Tensor<double> features, double[] targets, BoostingProgress progress,
        double[]? weights = null, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();
        progress.Begin(Plan.Trees);
        return FitCore(features, targets, weights, progress, options, cancellationToken);
    }

    private BoostedTreesRegressionModel FitCore(Tensor<double> features, double[] targets, double[]? weights,
        BoostingProgress? progress, FitOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = FitOptions.Resolve(options);
        var view = features.AsReadOnlyTensorSpan();
        var (rows, width) = DenseData.ValidateTraining(view, targets, acceptsMissingFeatures: true);
        if (weights is not null)
        {
            RowWeights.Check(weights, rows);
        }

        if (Holdout.RowCount is { } expected && expected != rows)
        {
            throw new ArgumentException($"The split is for {expected} rows, but the data have {rows}. Cross-validation fits part of " +
                "the rows, and a pipeline leaves out those of weight 0.", nameof(features));
        }

        // Labels belong to every row. Without them, a row of weight 0 must not take a place in the holdout.
        var divided = weights is null || Holdout.RowCount is not null ? null : RowWeights.FindPositive(weights);
        if ((divided?.Length ?? rows) < 2)
        {
            throw new ArgumentException("Early stopping needs a row to train on and one to hold out.",
                divided is null ? nameof(features) : nameof(weights));
        }

        var (training, heldOut) = Divide(divided ?? [.. Enumerable.Range(0, rows)], weights, settings.Seed!.Value);
        double[] heldOutWeights;
        if (weights is null)
        {
            heldOutWeights = new double[heldOut.Length];
            Array.Fill(heldOutWeights, 1);
        }
        else
        {
            heldOutWeights = RowWeights.Select(weights, heldOut);
            if (!heldOutWeights.AsSpan().ContainsAnyExcept(0))
            {
                throw new ArgumentException("Every held-out row has weight 0.", nameof(weights));
            }
        }

        // As in Regressor, rows that all count once give the same bits as a fit without weights.
        var trainingWeights = weights is null ? [] : RowWeights.Select(weights, training);
        if (!trainingWeights.AsSpan().ContainsAnyExcept(1))
        {
            trainingWeights = [];
        }

        var run = new BoostingRun(Plan,
            DenseData.CopyRows(view, training, cancellationToken).AsReadOnlyTensorSpan([training.Length, width]),
            RowWeights.Select(targets, training), trainingWeights, settings, cancellationToken);
        var heldOutFeatures = DenseData.CopyRows(view, heldOut, cancellationToken);
        var heldOutTargets = RowWeights.Select(targets, heldOut);
        var predictions = new double[heldOut.Length];
        Array.Fill(predictions, run.Start);
        var scores = Array.ConvertAll(_metrics, _ => new List<double>());
        var best = 0;
        Score();
        progress?.Publish(0, scores[0][0], best, scores[0][0]);
        for (var trees = 1; trees <= Plan.Trees && trees - best <= Patience; trees++)
        {
            run.AddTree();
            run.AddLastTree(heldOutFeatures, predictions);
            Score();
            var (score, lead) = (scores[0][trees], scores[0][best]);
            if (HigherIsBetter ? score > lead : score < lead)
            {
                best = trees;
            }

            progress?.Publish(trees, score, best, scores[0][best]);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var model = run.GetModel(best, new EarlyStoppingReport(heldOut, scores));
        cancellationToken.ThrowIfCancellationRequested();
        return model;

        void Score()
        {
            for (var i = 0; i < _metrics.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                scores[i].Add(_metrics[i](heldOutTargets, predictions, heldOutWeights));
            }

            if (double.IsNaN(scores[0][^1]))
            {
                throw new InvalidOperationException(
                    $"The first metric gave NaN after {scores[0].Count - 1} trees, so it cannot choose a number of trees.");
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    // Lists the training rows with a weight above 0, and the held-out rows. Both are in source order.
    private (int[] Training, int[] HeldOut) Divide(int[] rows, double[]? weights, ulong seed)
    {
        var assignments = Holdout.Assign(rows.Length, seed);
        var training = new List<int>();
        var heldOut = new List<int>();
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            if (assignments[i] != FoldAssignment.NotHeldOut)
            {
                heldOut.Add(row);
            }
            else if (weights is null || weights[row] > 0)
            {
                training.Add(row);
            }
        }

        return training.Count > 0
            ? ([.. training], [.. heldOut])
            : throw new ArgumentException("Every training row has weight 0.", nameof(weights));
    }
}
