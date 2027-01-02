// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Fits boosted trees on the training rows and uses held-out rows to decide how many trees to keep.</summary>
/// <remarks>
/// <para>Create a plan with <see cref="BoostedTreesRegressor.StopEarly"/>. The fitted model reports the scores in
/// <see cref="BoostedTreesRegressionModel.EarlyStopping"/>.</para>
/// <para>In cross-validation, each fit holds out part of its own training rows. Make a split with labels, such as
/// <see cref="Splits.GroupHoldout"/>, for every row of the full data. Each fit then uses the labels of its own rows.</para>
/// <para>A pipeline leaves out the rows of weight 0 before it calls this plan, so a split with labels fails there. Leave
/// out those rows and their labels yourself.</para>
/// </remarks>
public sealed class EarlyStoppingRegressor : IWeightedRegressor<BoostedTreesRegressionModel>,
    IRowSubsetRegressor<BoostedTreesRegressionModel>
{
    private readonly ValidationScore[] _scores;
    private readonly ValidationScore? _unsupportedScore;

    internal EarlyStoppingRegressor(BoostedTreesRegressor plan, ValidationSplit holdout, int patience,
        ValidationScore[] scores)
    {
        Plan = plan;
        Holdout = holdout;
        Patience = patience;
        _scores = scores;
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(scores);
        _unsupportedScore = Array.Find(scores, score => !score.AcceptsWeights);
    }

    /// <summary>Gets the original plan. Its tree count is the maximum number of rounds to try.</summary>
    public BoostedTreesRegressor Plan { get; }

    /// <summary>Gets the rule for choosing the rows used to score each round.</summary>
    public ValidationSplit Holdout { get; }

    /// <summary>Gets how many consecutive rounds without a strict improvement in the first metric end training.</summary>
    public int Patience { get; }

    /// <summary>Gets whether a higher value of the first metric is better.</summary>
    public bool HigherIsBetter => _scores[0].Best == BestScore.Largest;

    /// <summary>Gets the scores in report order. The first score selects the number of trees.</summary>
    public IReadOnlyList<ValidationScore> Scores { get; }

    /// <summary>Gets whether every watched score can use row weights.</summary>
    public bool AcceptsWeights => _unsupportedScore is null;

    /// <summary>Gets whether a feature may be missing. NaN follows the learned direction at each split.
    /// Infinity is invalid.</summary>
    public bool AcceptsMissingFeatures => true;

    IRegressor<BoostedTreesRegressionModel> IRowSubsetRegressor<BoostedTreesRegressionModel>.ForRows(int sourceCount,
        int[] rows) => Holdout.RowCount is null ? this
        : new EarlyStoppingRegressor(Plan, Holdout.HoldoutForRows(sourceCount, rows), Patience, _scores);

    /// <summary>Fits a regression model and selects how many trees to keep using held-out rows.</summary>
    /// <param name="features">A nonempty matrix with one observation per row and one feature per column.
    /// Use NaN for a missing feature. Keep borrowed inputs unchanged until the call returns.</param>
    /// <param name="targets">One finite response per row, in feature row order.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>The selected regression model and its early stopping report. The model can retain zero trees.</returns>
    /// <remarks>The first metric selects the earliest round with the best score, including the starting value.
    /// Other metrics are recorded for comparison.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The matrix, targets, holdout or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">The first metric returned NaN.</exception>
    /// <exception cref="OverflowException">A residual or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default) => FitCore(features, targets, null, null, options, cancellationToken);

    /// <summary>Fits a regression model and selects how many trees to keep using held-out rows.</summary>
    /// <param name="features">A nonempty matrix with one observation per row and one feature per column.
    /// Use NaN for a missing feature. Keep borrowed inputs unchanged until the call returns.</param>
    /// <param name="targets">One finite response per row, in feature row order.</param>
    /// <param name="weights">One finite nonnegative weight per row.
    /// Training and holdout must each have positive total weight.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>The selected regression model and its early stopping report. The model can retain zero trees.</returns>
    /// <remarks>The first metric selects the earliest round with the best score, including the starting value.
    /// Other metrics are recorded for comparison.
    /// <para>With <see cref="Splits.Holdout"/>, only positive-weight rows enter the split. A split tied to
    /// specific rows assigns every row first, then drops zero-weight rows from training. Both training and
    /// held-out scores use the supplied weights.</para></remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The matrix, targets, weights, holdout or options are invalid.</exception>
    /// <exception cref="NotSupportedException">A watched score cannot use the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">The first metric returned NaN.</exception>
    /// <exception cref="OverflowException">A residual or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesRegressionModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(weights);
        return FitCore(features, targets, weights, null, options, cancellationToken);
    }

    /// <summary>Fits a regression model and selects how many trees to keep using held-out rows.</summary>
    /// <param name="features">A nonempty matrix with one observation per row and one feature per column.
    /// Use NaN for a missing feature. Keep borrowed inputs unchanged until the call returns.</param>
    /// <param name="targets">One finite response per row, in feature row order.</param>
    /// <param name="progress">A fresh monitor for this fit. Other threads can poll <see cref="BoostingProgress.Read"/>.</param>
    /// <param name="weights">One finite nonnegative weight per row, or null for equal weights.
    /// Training and holdout must each have positive total weight.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>The selected regression model and its early stopping report. The model can retain zero trees.</returns>
    /// <remarks>The first metric selects the earliest round with the best score, including the starting value.
    /// Other metrics are recorded for comparison. A round completes after all metrics return.
    /// <para>With <see cref="Splits.Holdout"/>, only positive-weight rows enter the split. A split tied to
    /// specific rows assigns every row first, then drops zero-weight rows from training. Both training and
    /// held-out scores use the supplied weights.</para></remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The matrix, targets, weights, holdout or options are invalid.</exception>
    /// <exception cref="NotSupportedException">A watched score cannot use the supplied weights.</exception>
    /// <exception cref="InvalidOperationException">The monitor has already been used or the first metric returned NaN.</exception>
    /// <exception cref="OverflowException">A residual or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesRegressionModel FitWithProgress(Tensor<double> features, double[] targets, BoostingProgress progress,
        double[]? weights = null, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();
        progress.Begin(Plan.Trees);
        return FitCore(features, targets, weights, progress, options, cancellationToken);
    }

    /// <summary>Fits to a table and selects how many trees to keep using held-out rows.</summary>
    /// <param name="table">The features. Its category columns must be the ones that the plan marks.</param>
    /// <param name="targets">One finite response per row, in table row order. Keep the array unchanged until the call returns.</param>
    /// <param name="weights">One finite nonnegative weight per row, or null for equal weights.
    /// Training and holdout must each have positive total weight. Keep the array unchanged until the call returns.</param>
    /// <param name="progress">A fresh monitor for this fit, or null. Other threads can poll
    /// <see cref="BoostingProgress.Read"/>.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>The selected regression model and its early stopping report. The model can retain zero trees.</returns>
    /// <remarks>
    /// The split and the scores work as they do for a matrix. The table's ranges come from all of its rows, including the
    /// held-out ones. Their targets do not affect the ranges, and each tree learns from the training rows alone.
    /// A column with more than 254 categories also lists those of all the rows, so the report counts none of them as new.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The table, targets, weights, holdout or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">The monitor has already been used or the first metric returned NaN.</exception>
    /// <exception cref="NotSupportedException">A watched score cannot use the supplied weights.</exception>
    /// <exception cref="OverflowException">A residual or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesRegressionModel FitTable(BinnedTable table, double[] targets, double[]? weights = null,
        BoostingProgress? progress = null, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        CheckWeightsSupported(weights);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = FitOptions.Resolve(options);
        BinnedTable.Check(table, Plan.Tree, targets, weights);
        DenseData.CheckTargets(targets);
        progress?.Begin(Plan.Trees);
        return FitRows(table, new TableRows(null, targets, weights), progress, settings, cancellationToken).Model;
    }

    /// <summary>Fits this plan once per fold of a table and scores the held-out predictions.</summary>
    /// <remarks>
    /// Each fold selects its rows from the same table by number and makes no second copy of the features. Folds run at the same time,
    /// up to the worker limit, and each needs its own working memory. Use fewer workers to need less.
    /// <para>The folds share the ranges of each column of numbers, which come from all the rows. The held-out rows therefore
    /// affect where a threshold can lie, but their targets do not. To learn the ranges from the training rows alone, build a
    /// table for each fold or use <c>Validation.CrossValidate</c> with a matrix. Each fold lists its own categories, unless a column
    /// has more than 254. The list and the 254 categories to keep then come from all the rows, so a category that only held-out
    /// rows have does not count as new.</para>
    /// <para>Early stopping draws its holdout from the training rows of each fold.</para>
    /// </remarks>
    /// <param name="scores">The scores to report, and optional row weights, training scores, timings and fold models.</param>
    /// <param name="table">The features. Its category columns must be the ones that the plan marks.</param>
    /// <param name="targets">One finite response per row, in table row order. Keep the array unchanged until the call returns.</param>
    /// <param name="split">The rule for the rows that each fold holds out.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">A token for canceling the run.</param>
    /// <returns>Held-out predictions in row order, the scores of each fold and a pooled score.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The table, targets, weights, split or options are invalid.</exception>
    /// <exception cref="NotSupportedException">The scores have fitting weights that a watched score cannot use.</exception>
    /// <exception cref="OverflowException">A residual, tree update or prediction is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the run.</exception>
    public CrossValidationResult<BoostedTreesRegressionModel> CrossValidateTable(ValidationScores scores, BinnedTable table,
        double[] targets, ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();
        CheckWeightsSupported(scores.FitWeights);
        BinnedTable.Check(table, Plan.Tree, targets, scores.FitWeights);
        DenseData.CheckTargets(targets);
        return TableValidation.Run(scores, null, table, targets, split, options, (rows, settings) =>
        {
            var plan = new EarlyStoppingRegressor(Plan, Holdout.HoldoutForRows(table.RowCount, rows.Numbers!), Patience, _scores);
            return plan.FitRows(table, rows, null, settings, cancellationToken);
        }, cancellationToken);
    }

    private void CheckWeightsSupported(double[]? weights)
    {
        if (weights is not null && _unsupportedScore is { } unsupported)
        {
            throw new NotSupportedException($"The score '{unsupported.Name}' does not support row weights.");
        }
    }

    private BoostedTreesRegressionModel FitCore(Tensor<double> features, double[] targets, double[]? weights,
        BoostingProgress? progress, FitOptions? options, CancellationToken cancellationToken)
    {
        CheckWeightsSupported(weights);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = FitOptions.Resolve(options);
        var view = features.AsReadOnlyTensorSpan();
        var (rows, width) = DenseData.ValidateTraining(view, targets, acceptsMissingFeatures: true);
        Plan.Tree.Categories?.Check(view);
        if (weights is not null)
        {
            RowWeights.Check(weights, rows);
        }

        var divided = StoppingRows.Divide(Holdout, rows, weights, settings.Seed!.Value, nameof(features));
        var (training, heldOut) = divided;
        var run = new BoostingRun(Plan.Settings,
            DenseData.CopyRows(view, training, cancellationToken).AsReadOnlyTensorSpan([training.Length, width]),
            RowWeights.Select(targets, training), divided.SelectTrainingWeights(weights), settings, cancellationToken);
        var heldOutFeatures = DenseData.CopyRows(view, heldOut, cancellationToken);
        return Train(run, predictions => run.AddLastTree(heldOutFeatures, predictions), heldOut,
            RowWeights.Select(targets, heldOut), weights is null ? null : RowWeights.Select(weights, heldOut),
            run.Encode(heldOutFeatures), progress, cancellationToken);
    }

    // The holdout must be for these rows.
    private TableFit<BoostedTreesRegressionModel> FitRows(BinnedTable table, TableRows rows, BoostingProgress? progress,
        FitOptions options, CancellationToken cancellationToken)
    {
        var divided = StoppingRows.Divide(Holdout, rows.Targets.Length, rows.Weights, options.Seed!.Value, nameof(table));
        var (training, heldOut) = divided;
        var run = new BoostingRun(Plan.Settings, table, rows.SelectNumbers(training), RowWeights.Select(rows.Targets, training),
            divided.SelectTrainingWeights(rows.Weights), options, cancellationToken);
        var scored = rows.Select(heldOut);
        var model = Train(run, predictions => run.AddLastTree(scored.Numbers!, predictions), heldOut, scored.Targets,
            scored.Weights, run.CountNewCategories(scored.Numbers!), progress, cancellationToken);
        return new TableFit<BoostedTreesRegressionModel>(model, run, model.TreeCount);
    }

    // Adds trees until the first score stops improving. The caller moves the held-out predictions by the last tree.
    private BoostedTreesRegressionModel Train(BoostingRun run, Action<double[]> addLastTree, int[] heldOut,
        double[] heldOutTargets, double[]? heldOutWeights, NewCategoryCounts newCategories, BoostingProgress? progress,
        CancellationToken cancellationToken)
    {
        var predictions = new double[heldOut.Length];
        Array.Fill(predictions, run.Start);
        var scores = Array.ConvertAll(_scores, _ => new List<double>());
        var best = 0;
        Score();
        progress?.Publish(0, scores[0][0], best, scores[0][0], _scores[0].Name);
        for (var trees = 1; trees <= Plan.Trees && trees - best <= Patience; trees++)
        {
            run.AddTree();
            addLastTree(predictions);
            Score();
            var (score, lead) = (scores[0][trees], scores[0][best]);
            if (HigherIsBetter ? score > lead : score < lead)
            {
                best = trees;
            }

            progress?.Publish(trees, score, best, scores[0][best], _scores[0].Name);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var model = new BoostedTreesRegressionModel(run.GetEnsemble(best), new EarlyStoppingReport(heldOut, scores, newCategories));
        cancellationToken.ThrowIfCancellationRequested();
        progress?.Complete(model.TreeCount);
        return model;

        void Score()
        {
            for (var i = 0; i < _scores.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                scores[i].Add(_scores[i].MeasureValues(heldOutTargets, predictions, heldOutWeights));
            }

            if (double.IsNaN(scores[0][^1]))
            {
                throw new InvalidOperationException(
                    $"The first metric gave NaN after {scores[0].Count - 1} trees, so it cannot choose a number of trees.");
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
