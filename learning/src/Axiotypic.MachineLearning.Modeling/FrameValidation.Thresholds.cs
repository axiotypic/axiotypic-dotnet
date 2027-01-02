// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

public static partial class FrameValidation
{
    /// <summary>Chooses a classifier and a decision threshold from held-out probabilities, then refits on all rows.</summary>
    /// <remarks>
    /// <para>
    /// Every plan uses the same split. Each fit learns the fill values, scales, inferred levels and coefficients
    /// from its own training rows. The search pools a plan's held-out probabilities and scores the thresholds in the
    /// order that <see cref="ThresholdSearch"/> describes. Another threshold needs no new fit. The first plan with
    /// the best pooled score wins, then the first best threshold within it.
    /// </para>
    /// <para>
    /// The objective decides ties at a threshold taken from the held-out probabilities. The search leaves out
    /// probabilities of rows with zero scoring weight. It also tries two rules that ignore the objective's tie rule.
    /// One flags no row, with threshold 1 and ties negative. The other flags every row, with threshold 0 and ties
    /// positive. The chosen rule can be either of these.
    /// </para>
    /// <para>
    /// The winning score is optimistic because the same rows chose it. Use <see cref="EvaluateThreshold"/> to
    /// estimate the score on rows that took no part in the choice.
    /// </para>
    /// </remarks>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for ties.
    /// They can differ in penalty and in feature rules. The list is copied.</param>
    /// <param name="data">The frame in the row order used by the split.</param>
    /// <param name="target">The outcome column. Each training set must contain both labels.</param>
    /// <param name="split">A rule that holds each row out at most once. Use <see cref="Splits.GroupKFold{T}"/> to
    /// keep related rows together.</param>
    /// <param name="search">The decision score to optimize, such as <see cref="ValidationScore.TotalCost"/>. It must
    /// use the classifiers' labels. Use <see cref="WeightUse.ScoreOnly"/> to weight decisions without changing any fit.</param>
    /// <param name="options">Optional seed and positive worker limit.</param>
    /// <param name="splitKey">A column to exclude from predictors and outcome. The split determines the groups.</param>
    /// <param name="cancellationToken">A token for canceling the search.</param>
    /// <returns>The winning plan fitted to all rows and its chosen rule. Call
    /// <see cref="FrameThresholdSelectionExtensions.PredictProbabilities"/>,
    /// <see cref="FrameThresholdSelectionExtensions.PredictLabels"/> and
    /// <see cref="ThresholdSelection{TModel}.Save"/> on the selection. The labels and the saved file use that rule.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The plans, columns, labels, split, search, weights or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a plan has no threshold with a defined
    /// pooled score. The message names the plan.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the search.</exception>
    public static ThresholdSelection<FittedFrameLogistic> SelectThreshold(IReadOnlyList<FrameLogisticPlan> plans,
        IReadOnlyDataFrame data, ColumnRef<double> target, ValidationSplit split, ThresholdSearch search,
        FitOptions? options = null, ColumnRef? splitKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plans);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(split);
        ArgumentNullException.ThrowIfNull(search);
        var rows = new FrameColumnIndex(data, nameof(data)).RowCount;
        return Validation.SelectFrameThreshold(plans, plan => plan.LabelRule, rows, split, search, options,
            candidates => BindPlans(candidates, data, target, splitKey, cancellationToken), cancellationToken);
    }

    /// <summary>Tests the choice of classifier and threshold on rows left out of each search and refit.</summary>
    /// <remarks>
    /// <para>
    /// Each outer fold runs <see cref="SelectThreshold"/> on its training rows alone. It refits the winning plan on
    /// those rows and applies the chosen rule to the outer test rows once. Different folds can choose different
    /// plans and thresholds. The pooled score covers all the outer decisions together.
    /// </para>
    /// <para>
    /// The result estimates how well the whole procedure works. Call <see cref="SelectThreshold"/> separately on all
    /// development rows for a classifier to use.
    /// </para>
    /// </remarks>
    /// <param name="plans">Classifiers with the same positive and negative labels, in order of preference for ties.
    /// They can differ in penalty and in feature rules. The list is copied.</param>
    /// <param name="data">The frame in the row order used by the outer split.</param>
    /// <param name="target">The outcome column. Each training set at both levels must contain both labels.</param>
    /// <param name="outerSplit">A rule that reserves test rows. It holds each row out at most once.</param>
    /// <param name="innerSplit">Builds the split for one search. It receives the source indices of the outer training
    /// rows in order. Use them to look up group labels. Return a split that numbers those rows from zero.
    /// It must allow concurrent calls when there are several workers.</param>
    /// <param name="search">The decision score to optimize, such as <see cref="ValidationScore.TotalCost"/>. It must
    /// use the classifiers' labels. Use <see cref="WeightUse.ScoreOnly"/> to weight decisions without changing any fit.</param>
    /// <param name="options">Optional seed and positive worker limit for the whole evaluation.</param>
    /// <param name="splitKey">A column to exclude from predictors and outcome. The splits determine the groups.</param>
    /// <param name="cancellationToken">A token for canceling the evaluation.</param>
    /// <returns>The outer probabilities, decisions and scores, with the choice and fitted classifier of each fold.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The plans, columns, labels, outer split, search, weights or options are invalid.</exception>
    /// <exception cref="InvalidOperationException">The inner split, a fit or a score failed, or a plan has no threshold
    /// with a defined pooled score. The message names the outer fold.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the evaluation.</exception>
    public static FrameThresholdResult EvaluateThreshold(IReadOnlyList<FrameLogisticPlan> plans,
        IReadOnlyDataFrame data, ColumnRef<double> target, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, ThresholdSearch search, FitOptions? options = null,
        ColumnRef? splitKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plans);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(outerSplit);
        ArgumentNullException.ThrowIfNull(innerSplit);
        ArgumentNullException.ThrowIfNull(search);
        var rows = new FrameColumnIndex(data, nameof(data)).RowCount;
        return new(Validation.EvaluateFrameThreshold(plans, plan => plan.LabelRule, rows, outerSplit, innerSplit,
            search, options, candidates => BindPlans(candidates, data, target, splitKey, cancellationToken),
            cancellationToken));
    }

    // Plans can use different columns, so bind each one. They share the outcome.
    private static (double[] Labels, Validation.FramePlanFit<FittedFrameLogistic>[] Fits) BindPlans(
        FrameLogisticPlan[] plans, IReadOnlyDataFrame data, ColumnRef<double> target, ColumnRef? splitKey,
        CancellationToken cancellationToken)
    {
        double[] labels = [];
        var fits = new Validation.FramePlanFit<FittedFrameLogistic>[plans.Length];
        for (var i = 0; i < plans.Length; i++)
        {
            var plan = plans[i];
            var predictors = BindPredictors(plan, data, target, splitKey, cancellationToken, out var response);
            if (i == 0)
            {
                labels = response.ToArray();
            }

            fits[i] = new(FoldFits(plan, predictors, labels, cancellationToken)(null),
                run => plan.Fit(new FrameColumnIndex(predictors), labels, run, null, cancellationToken, out _));
        }

        return (labels, fits);
    }
}
