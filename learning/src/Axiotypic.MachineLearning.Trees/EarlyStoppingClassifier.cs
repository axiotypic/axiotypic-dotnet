// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Fits a boosted classifier on the training rows and uses held-out rows to decide how many trees to keep.</summary>
/// <remarks>
/// <para>Create a plan with <see cref="BoostedTreesClassifier.StopEarly"/>. The fitted model reports the scores in
/// <see cref="BoostedTreesClassificationModel.EarlyStopping"/>.</para>
/// <para>A split with labels, such as <see cref="Splits.StratifiedHoldout"/>, needs one for each row of the fit. Methods of
/// <see cref="Validation"/> fit a classifier to part of the rows, so they refuse such a split here. Use
/// <see cref="Splits.Holdout"/> there.</para>
/// </remarks>
public sealed class EarlyStoppingClassifier : IWeightedBinaryClassifier<BoostedTreesClassificationModel>
{
    private readonly ValidationScore[] _scores;
    private readonly ValidationScore? _unsupportedScore;

    internal EarlyStoppingClassifier(BoostedTreesClassifier plan, ValidationSplit holdout, int patience,
        ValidationScore[] scores, bool stopOnAnyScore)
    {
        Plan = plan;
        Holdout = holdout;
        Patience = patience;
        StopOnAnyScore = stopOnAnyScore;
        _scores = scores;
        Scores = ImmutableCollectionsMarshal.AsImmutableArray(scores);
        _unsupportedScore = Array.Find(scores, score => !score.AcceptsWeights);
    }

    /// <summary>Gets the original plan. Its tree count is the maximum number of rounds to try.</summary>
    public BoostedTreesClassifier Plan { get; }

    /// <summary>Gets the rule for choosing the rows used to score each round.</summary>
    public ValidationSplit Holdout { get; }

    /// <summary>Gets how many rounds a single watched score can go without improving before training stops.</summary>
    public int Patience { get; }

    /// <summary>Gets whether any score can end training. By default only the first score can.</summary>
    public bool StopOnAnyScore { get; }

    /// <summary>Gets the scores in priority order. The monitor reports the first score.
    /// If several scores run out of patience together, the earliest of them in this list decides.</summary>
    public IReadOnlyList<ValidationScore> Scores { get; }

    /// <summary>Gets whether every watched score can use row weights.</summary>
    public bool AcceptsWeights => _unsupportedScore is null;

    /// <summary>Gets whether a feature may be missing. NaN follows the learned direction at each split.
    /// Infinity is invalid.</summary>
    public bool AcceptsMissingFeatures => true;

    /// <summary>Gets the positive and negative labels, probability threshold and tie rule used by the classifier.</summary>
    public LabelRule LabelRule => Plan.LabelRule;

    /// <summary>Fits a classifier and selects how many trees to keep using held-out rows.</summary>
    /// <param name="features">A nonempty matrix with one observation per row and one feature per column.
    /// Use NaN for a missing feature. Keep borrowed inputs unchanged until the call returns.</param>
    /// <param name="targets">One label per row, matching the label rule. Both labels must occur among
    /// the training rows with positive weight.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>The selected classifier and its early stopping report. The model can retain zero trees.</returns>
    /// <remarks>The first score selects the best round unless <see cref="StopOnAnyScore"/> allows
    /// another score to end training first.</remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The matrix, labels, holdout or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">A watched score is undefined.</exception>
    /// <exception cref="OverflowException">A weight or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesClassificationModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default) => FitCore(features, targets, null, null, options, cancellationToken);

    /// <summary>Fits a classifier and selects how many trees to keep using held-out rows.</summary>
    /// <param name="features">A nonempty matrix with one observation per row and one feature per column.
    /// Use NaN for a missing feature. Keep borrowed inputs unchanged until the call returns.</param>
    /// <param name="targets">One label per row, matching the label rule. Both labels must occur among
    /// the training rows with positive weight.</param>
    /// <param name="weights">One finite nonnegative weight per row.
    /// Training and holdout must each have positive total weight.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>The selected classifier and its early stopping report. The model can retain zero trees.</returns>
    /// <remarks>The first score selects the best round unless <see cref="StopOnAnyScore"/> allows
    /// another score to end training first.
    /// <para>With <see cref="Splits.Holdout"/>, only positive-weight rows enter the split. A split tied to
    /// specific rows assigns every row first, then drops zero-weight rows from training. Held-out scores
    /// use the supplied row weights without the positive-label multiplier.</para></remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The matrix, labels, weights, holdout or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">A watched score is undefined.</exception>
    /// <exception cref="NotSupportedException">A watched score cannot use the supplied weights.</exception>
    /// <exception cref="OverflowException">A weight or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesClassificationModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(weights);
        return FitCore(features, targets, weights, null, options, cancellationToken);
    }

    /// <summary>Fits a classifier and selects how many trees to keep using held-out rows.</summary>
    /// <param name="features">A nonempty matrix with one observation per row and one feature per column.
    /// Use NaN for a missing feature. Keep borrowed inputs unchanged until the call returns.</param>
    /// <param name="targets">One label per row, matching the label rule. Both labels must occur among
    /// the training rows with positive weight.</param>
    /// <param name="progress">A fresh monitor for this fit. Other threads can poll <see cref="BoostingProgress.Read"/>.</param>
    /// <param name="weights">One finite nonnegative weight per row, or null for equal weights.
    /// Training and holdout must each have positive total weight.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>The selected classifier and its early stopping report. The model can retain zero trees.</returns>
    /// <remarks>The first score selects the best round unless <see cref="StopOnAnyScore"/> allows
    /// another score to end training first. The monitor always tracks the first score.
    /// <para>With <see cref="Splits.Holdout"/>, only positive-weight rows enter the split. A split tied to
    /// specific rows assigns every row first, then drops zero-weight rows from training. Held-out scores
    /// use the supplied row weights without the positive-label multiplier.</para></remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The matrix, labels, weights, holdout or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">The monitor has already been used or a watched score is undefined.</exception>
    /// <exception cref="NotSupportedException">A watched score cannot use the supplied weights.</exception>
    /// <exception cref="OverflowException">A weight or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesClassificationModel FitWithProgress(Tensor<double> features, double[] targets, BoostingProgress progress,
        double[]? weights = null, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        cancellationToken.ThrowIfCancellationRequested();
        progress.Begin(Plan.Trees);
        return FitCore(features, targets, weights, progress, options, cancellationToken);
    }

    /// <summary>Fits to a table and selects how many trees to keep using held-out rows.</summary>
    /// <param name="table">The features. Its category columns must be the ones that the plan marks.</param>
    /// <param name="targets">One label per row, matching the label rule. Both labels must occur among the training rows with positive weight. Keep the array unchanged until the call returns.</param>
    /// <param name="weights">One finite nonnegative weight per row, or null for equal weights.
    /// Training and holdout must each have positive total weight. Keep the array unchanged until the call returns.</param>
    /// <param name="progress">A fresh monitor for this fit, or null. Other threads can poll
    /// <see cref="BoostingProgress.Read"/>.</param>
    /// <param name="options">Optional seed and positive worker limit. The default uses one worker.</param>
    /// <param name="cancellationToken">A token for canceling the fit.</param>
    /// <returns>The selected classifier and its early stopping report. The model can retain zero trees.</returns>
    /// <remarks>
    /// The split and the scores work as they do for a matrix. The table's ranges come from all of its rows, including the
    /// held-out ones. Their targets do not affect the ranges, and each tree learns from the training rows alone.
    /// A column with more than 254 categories also lists those of all the rows, so the report counts none of them as new.
    /// </remarks>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The table, targets, weights, holdout or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">The monitor has already been used or a watched score is undefined.</exception>
    /// <exception cref="NotSupportedException">A watched score cannot use the supplied weights.</exception>
    /// <exception cref="OverflowException">A weight or tree update is outside the supported numeric range.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit. No partial model is returned.</exception>
    public BoostedTreesClassificationModel FitTable(BinnedTable table, double[] targets, double[]? weights = null,
        BoostingProgress? progress = null, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        CheckWeightsSupported(weights);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = FitOptions.Resolve(options);
        BinnedTable.Check(table, Plan.Tree, targets, weights);
        var encoded = LabelRule.EncodeTargets(targets);
        progress?.Begin(Plan.Trees);
        return FitRows(table, new TableRows(null, encoded, weights), progress, settings, cancellationToken).Model;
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
    /// <para>A holdout tied to labels, such as <see cref="Splits.StratifiedHoldout"/>, needs the labels of every row of the
    /// table. Each fold then draws it again from its own training rows.</para>
    /// </remarks>
    /// <param name="scores">The scores to report, and optional row weights, training scores, timings and fold models.</param>
    /// <param name="table">The features. Its category columns must be the ones that the plan marks.</param>
    /// <param name="targets">One label per row, matching the label rule. The training rows of each fold need both labels. Keep the array unchanged until the call returns.</param>
    /// <param name="split">The rule for the rows that each fold holds out.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">A token for canceling the run.</param>
    /// <returns>Held-out predictions in row order, the scores of each fold and a pooled score.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The table, targets, weights, split or options are invalid.</exception>
    /// <exception cref="NotSupportedException">The scores have fitting weights that a watched score cannot use.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the run.</exception>
    public CrossValidationResult<BoostedTreesClassificationModel> CrossValidateTable(ValidationScores scores, BinnedTable table,
        double[] targets, ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();
        CheckWeightsSupported(scores.FitWeights);
        BinnedTable.Check(table, Plan.Tree, targets, scores.FitWeights);
        return TableValidation.Run(scores, LabelRule, table, targets, split, options, (rows, settings) =>
        {
            var plan = new EarlyStoppingClassifier(Plan, Holdout.HoldoutForRows(table.RowCount, rows.Numbers!), Patience, _scores,
                StopOnAnyScore);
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

    private BoostedTreesClassificationModel FitCore(Tensor<double> features, double[] targets, double[]? weights,
        BoostingProgress? progress, FitOptions? options, CancellationToken cancellationToken)
    {
        CheckWeightsSupported(weights);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        var settings = FitOptions.Resolve(options);
        var view = features.AsReadOnlyTensorSpan();
        var (rows, width) = DenseData.TrainingShape(view.Lengths, targets.Length);
        DenseData.CheckFeatures(view, acceptsMissingFeatures: true);
        Plan.Tree.Categories?.Check(view);
        if (weights is not null)
        {
            RowWeights.Check(weights, rows);
        }

        var encoded = LabelRule.EncodeTargets(targets);
        var divided = StoppingRows.Divide(Holdout, rows, weights, settings.Seed!.Value, nameof(features));
        var (training, heldOut) = divided;
        var trainingTargets = SelectTrainingTargets(encoded, training, nameof(targets));
        var run = new BoostingRun(Plan.Settings,
            DenseData.CopyRows(view, training, cancellationToken).AsReadOnlyTensorSpan([training.Length, width]),
            trainingTargets, Plan.WeighPositives(trainingTargets, divided.SelectTrainingWeights(weights)), settings,
            cancellationToken);
        var heldOutFeatures = DenseData.CopyRows(view, heldOut, cancellationToken);
        return Train(run, logOdds => run.AddLastTree(heldOutFeatures, logOdds), heldOut, RowWeights.Select(encoded, heldOut),
            weights is null ? null : RowWeights.Select(weights, heldOut), run.Encode(heldOutFeatures), progress,
            cancellationToken);
    }

    // The targets are 1 or 0, and the holdout must be for these rows.
    private TableFit<BoostedTreesClassificationModel> FitRows(BinnedTable table, TableRows rows, BoostingProgress? progress,
        FitOptions options, CancellationToken cancellationToken)
    {
        var divided = StoppingRows.Divide(Holdout, rows.Targets.Length, rows.Weights, options.Seed!.Value, nameof(table));
        var (training, heldOut) = divided;
        var trainingTargets = SelectTrainingTargets(rows.Targets, training, "targets");
        var run = new BoostingRun(Plan.Settings, table, rows.SelectNumbers(training), trainingTargets,
            Plan.WeighPositives(trainingTargets, divided.SelectTrainingWeights(rows.Weights)), options, cancellationToken);
        var scored = rows.Select(heldOut);
        var model = Train(run, logOdds => run.AddLastTree(scored.Numbers!, logOdds), heldOut, scored.Targets, scored.Weights,
            run.CountNewCategories(scored.Numbers!), progress, cancellationToken);
        return new TableFit<BoostedTreesClassificationModel>(model, run, model.TreeCount);
    }

    private double[] SelectTrainingTargets(double[] encoded, int[] training, string parameter)
    {
        var targets = RowWeights.Select(encoded, training);
        return LabelRule.FindOnlyLabel(training.Length, BinaryTargets.CountPositive(targets)) is { } label
            ? throw new ArgumentException($"Every row to train on has the label {label}, but a classifier needs rows with both "
                + "labels. A stratified holdout keeps some of each.", parameter)
            : targets;
    }

    // Adds trees until a score runs out of patience. The caller moves the held-out log odds by the last tree.
    private BoostedTreesClassificationModel Train(BoostingRun run, Action<double[]> addLastTree, int[] heldOut,
        double[] heldOutTargets, double[]? heldOutWeights, NewCategoryCounts newCategories, BoostingProgress? progress,
        CancellationToken cancellationToken)
    {
        var logOdds = new double[heldOut.Length];
        Array.Fill(logOdds, run.Start);
        var probabilities = new double[heldOut.Length];
        var values = Array.ConvertAll(_scores, _ => new List<double>());
        var best = new int[_scores.Length];
        Score();
        progress?.Publish(0, values[0][0], 0, values[0][0], _scores[0].Name);
        var ended = -1;
        for (var trees = 1; trees <= Plan.Trees && ended < 0; trees++)
        {
            run.AddTree();
            addLastTree(logOdds);
            Score();
            for (var i = 0; i < best.Length; i++)
            {
                var (value, lead) = (values[i][trees], values[i][best[i]]);
                if (_scores[i].Best == BestScore.Largest ? value > lead : value < lead)
                {
                    best[i] = trees;
                }
                else if ((i == 0 || StopOnAnyScore) && ended < 0 && trees - best[i] >= Patience)
                {
                    ended = i;
                }
            }

            progress?.Publish(trees, values[0][trees], best[0], values[0][best[0]], _scores[0].Name);
        }

        var report = new EarlyStoppingClassificationReport(heldOut, [.. _scores], values, best,
            ended < 0 ? null : _scores[ended], newCategories);
        var model = new BoostedTreesClassificationModel(run.GetEnsemble(best[Math.Max(ended, 0)]), LabelRule, report);
        cancellationToken.ThrowIfCancellationRequested();
        progress?.Complete(model.TreeCount);
        return model;

        void Score()
        {
            logOdds.CopyTo(probabilities, 0);
            LogOdds.ToProbabilities(probabilities);

            // Scores that rank the rows, or count decisions by the same rule, share that work.
            ScoreRanking? ranking = null;
            Dictionary<LabelRule, ConfusionMatrix.Counts>? decisions = null;
            for (var i = 0; i < _scores.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var score = _scores[i].Measure(heldOutTargets, probabilities, heldOutWeights, ref ranking, ref decisions);
                if (score.UndefinedReason is { } reason)
                {
                    throw new InvalidOperationException($"The score '{_scores[i].Name}' is undefined after {values[i].Count} trees, "
                        + $"so it cannot choose a number of trees. {reason}");
                }

                values[i].Add(score.Value);
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
