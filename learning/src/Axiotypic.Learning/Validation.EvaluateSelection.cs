// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Learning;

public static partial class Validation
{
#pragma warning disable RS0026 // The plan and feature types distinguish the four calls, as for SelectBest.
    /// <summary>Tests the choice of regressors on rows excluded from each search.</summary>
    /// <remarks>
    /// <para>Each outer fold compares all plans on the same inner split and refits the winner on the outer training rows.
    /// The first plan wins a tie. Run <c>SelectBest</c> separately for a final model on all development rows.</para>
    /// <para>The inner split builder receives the original indices of the outer training rows in source order.
    /// It returns a split numbered from zero within those rows. The plans, builder and metric must support concurrent calls
    /// when several workers run outer folds.</para>
    /// </remarks>
    /// <param name="plans">The plans to compare, in order of preference for ties. The list is copied.</param>
    /// <param name="features">One row per observation. The call borrows the features and targets.</param>
    /// <param name="targets">One outcome per row.</param>
    /// <param name="outerSplit">Which rows to set aside to test each choice.</param>
    /// <param name="innerSplit">Builds one split per search from the source indices of its training rows.</param>
    /// <param name="metric">Scores both levels. A NaN stops an inner search but can appear in the outer report.</param>
    /// <param name="best">Whether to choose the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of the inner fold scores.</param>
    /// <param name="options">Seed and worker limit for the whole evaluation.</param>
    /// <param name="cancellationToken">Stops the run without returning a partial result.</param>
    /// <exception cref="ArgumentException">The list, data, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit, prediction or metric failed. A failed
    /// candidate fit names the outer fold, plan and inner fold.</exception>
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<IRegressor<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => EvaluateSelection(plans, features, targets, outerSplit, innerSplit, new Scoring(metric, best, compared),
            options, cancellationToken);

    private static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<IRegressor<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(outerSplit);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        return Evaluate(candidates, targets, outerSplit, innerSplit, scoring, options,
            plan => FoldFitOf(plan, features, cancellationToken, bindRows: true, fitWeights: scoring.FitWeights),
            cancellationToken);
    }

    /// <summary>Tests the choice of sparse regressors on rows excluded from each search.</summary>
    /// <remarks>
    /// <para>Each outer fold compares all plans on the same inner split and refits the winner on the outer training rows.
    /// The first plan wins a tie. Run <c>SelectBest</c> separately for a final model on all development rows.</para>
    /// <para>The inner split builder receives the original indices of the outer training rows in source order.
    /// It returns a split numbered from zero within those rows. The plans, builder and metric must support concurrent calls
    /// when several workers run outer folds.</para>
    /// </remarks>
    /// <param name="plans">The plans to compare, in order of preference for ties. The list is copied.</param>
    /// <param name="features">One row per observation. The call borrows the features and targets.</param>
    /// <param name="targets">One outcome per row.</param>
    /// <param name="outerSplit">Which rows to set aside to test each choice.</param>
    /// <param name="innerSplit">Builds one split per search from the source indices of its training rows.</param>
    /// <param name="metric">Scores both levels. A NaN stops an inner search but can appear in the outer report.</param>
    /// <param name="best">Whether to choose the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of the inner fold scores.</param>
    /// <param name="options">Seed and worker limit for the whole evaluation.</param>
    /// <param name="cancellationToken">Stops the run without returning a partial result.</param>
    /// <exception cref="ArgumentException">The list, data, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit, prediction or metric failed. A failed
    /// candidate fit names the outer fold, plan and inner fold.</exception>
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<ISparseRegressor<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => EvaluateSelection(plans, features, targets, outerSplit, innerSplit, new Scoring(metric, best, compared),
            options, cancellationToken);

    private static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<ISparseRegressor<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(outerSplit);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        SparseData.ValidateTraining(features, targets,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        return Evaluate(candidates, targets, outerSplit, innerSplit, scoring, options,
            plan => FoldFitOf(plan, features, cancellationToken, fitWeights: scoring.FitWeights), cancellationToken);
    }

    /// <summary>Tests the choice of binary classifiers on rows excluded from each search.</summary>
    /// <remarks>
    /// <para>Each outer fold compares all plans on the same inner split and refits the winner on the outer training rows.
    /// The first plan wins a tie. Run <c>SelectBest</c> separately for a final model on all development rows.</para>
    /// <para>The inner split builder receives the original indices of the outer training rows in source order.
    /// It returns a split numbered from zero within those rows. The plans, builder and metric must support concurrent calls
    /// when several workers run outer folds.</para>
    /// <para>The plans must agree on both labels. The metric receives 1 for the positive label, 0 for the other, and
    /// predictions of the probability of the positive label.</para>
    /// </remarks>
    /// <param name="plans">The plans to compare, in order of preference for ties. The list is copied.</param>
    /// <param name="features">One row per observation. The call borrows the features and targets.</param>
    /// <param name="targets">One outcome per row.</param>
    /// <param name="outerSplit">Which rows to set aside to test each choice.</param>
    /// <param name="innerSplit">Builds one split per search from the source indices of its training rows.</param>
    /// <param name="metric">Scores both levels. A NaN stops an inner search but can appear in the outer report.</param>
    /// <param name="best">Whether to choose the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of the inner fold scores.</param>
    /// <param name="options">Seed and worker limit for the whole evaluation.</param>
    /// <param name="cancellationToken">Stops the run without returning a partial result.</param>
    /// <exception cref="ArgumentException">The list, data, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit, prediction or metric failed. A failed
    /// candidate fit names the outer fold, plan and inner fold.</exception>
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<IBinaryClassifier<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => EvaluateSelection(plans, features, targets, outerSplit, innerSplit, new Scoring(metric, best, compared),
            options, cancellationToken);

    private static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<IBinaryClassifier<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(outerSplit);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(),
            acceptsMissingFeatures: Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        return Evaluate(candidates, targets, outerSplit, innerSplit, scoring, options,
            plan => FoldFitOf(plan, features, targets, cancellationToken, fitWeights: scoring.FitWeights),
            cancellationToken, SharedLabels(candidates, plan => plan.LabelRule));
    }

    /// <summary>Tests the choice of sparse binary classifiers on rows excluded from each search.</summary>
    /// <remarks>
    /// <para>Each outer fold compares all plans on the same inner split and refits the winner on the outer training rows.
    /// The first plan wins a tie. Run <c>SelectBest</c> separately for a final model on all development rows.</para>
    /// <para>The inner split builder receives the original indices of the outer training rows in source order.
    /// It returns a split numbered from zero within those rows. The plans, builder and metric must support concurrent calls
    /// when several workers run outer folds.</para>
    /// <para>The plans must agree on both labels. The metric receives 1 for the positive label, 0 for the other, and
    /// predictions of the probability of the positive label.</para>
    /// </remarks>
    /// <param name="plans">The plans to compare, in order of preference for ties. The list is copied.</param>
    /// <param name="features">One row per observation. The call borrows the features and targets.</param>
    /// <param name="targets">One outcome per row.</param>
    /// <param name="outerSplit">Which rows to set aside to test each choice.</param>
    /// <param name="innerSplit">Builds one split per search from the source indices of its training rows.</param>
    /// <param name="metric">Scores both levels. A NaN stops an inner search but can appear in the outer report.</param>
    /// <param name="best">Whether to choose the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of the inner fold scores.</param>
    /// <param name="options">Seed and worker limit for the whole evaluation.</param>
    /// <param name="cancellationToken">Stops the run without returning a partial result.</param>
    /// <exception cref="ArgumentException">The list, data, options or outer split are invalid.</exception>
    /// <exception cref="InvalidOperationException">A split builder, fit, prediction or metric failed. A failed
    /// candidate fit names the outer fold, plan and inner fold.</exception>
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<ISparseBinaryClassifier<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => EvaluateSelection(plans, features, targets, outerSplit, innerSplit, new Scoring(metric, best, compared),
            options, cancellationToken);

    private static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<ISparseBinaryClassifier<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(outerSplit);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features, Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        return Evaluate(candidates, targets, outerSplit, innerSplit, scoring, options,
            plan => FoldFitOf(plan, features, targets, cancellationToken, fitWeights: scoring.FitWeights),
            cancellationToken, SharedLabels(candidates, plan => plan.LabelRule));
    }
#pragma warning restore RS0026

    private static NestedValidationResult Evaluate<TPlan, TModel>(TPlan[] plans, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit, Scoring scoring,
        FitOptions? options, Func<TPlan, FoldFit<TModel>> foldFitOf,
        CancellationToken cancellationToken, LabelRule? rule = null)
    {
        ArgumentNullException.ThrowIfNull(innerSplit);
        var run = FitOptions.Resolve(options);
        var actual = rule is null ? targets : scoring.EncodeTraining(rule, targets);
        var assignments = AssignFolds(outerSplit, targets.Length, run.Seed!.Value);
        if (rule is not null)
        {
            CheckFoldLabels(rule, actual, assignments, outerSplit, scoring.FitWeights);
        }
        else
        {
            CheckFoldWeights(scoring.FitWeights, assignments, outerSplit.Folds);
        }

        var selections = new FoldSelection[outerSplit.Folds];
        scoring.Scores?.Progress?.Begin(outerSplit.Folds, plans.Length, nested: true);
        // Outer rows can have different cutoffs. Score their actual decisions, including in the pooled score.
        double[]? decisions = null;
        var outerScoring = scoring;
        if (scoring.Search is { } search)
        {
            decisions = new double[targets.Length];
            Array.Fill(decisions, double.NaN);
            outerScoring = new Scoring((_, _, rows) =>
                ScoreDecisions(search, targets, decisions, scoring.ScoreWeights, rows));
        }

        var outer = RunFolds<TModel>(assignments, outerSplit.Folds, actual, outerScoring, run, Search,
            scoring.KeepModels, planIndex: null, cancellationToken, selections);
        return new NestedValidationResult(outer, selections, decisions);

        (TModel, double[]) Search(int fold, int[] training, double[] y, int[] test, FitOptions fitOptions,
            FoldMeasurements? measurements)
        {
            try
            {
                // Run zero draws the outer split. Separate jobs make inner seeds independent of worker scheduling.
                var seed = PhiloxStreams.Create(run.Seed.Value, RandomStreamOperation.LearningSplit, run: 1, job: fold)
                    .NextUInt64();
                var settings = fitOptions with { Seed = seed };
                var split = innerSplit(Array.AsReadOnly(training))
                    ?? throw new InvalidOperationException("The inner split builder returned null.");
                cancellationToken.ThrowIfCancellationRequested();
                var inner = AssignFolds(split, training.Length, seed, nameof(innerSplit));
                var local = scoring.ForRows(training);
                if (rule is not null)
                {
                    CheckFoldLabels(rule, y, inner, split, local.FitWeights, nameof(innerSplit));
                }
                else
                {
                    CheckFoldWeights(local.FitWeights, inner, split.Folds);
                }

                var (index, _, scores) = Compare<TPlan, TModel>(plans, inner, split.Folds, y, local,
                    settings, InnerFit, keepModels: false, search: fold, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var result = NameFailure(index, "when refitting and predicting the outer test rows",
                    () => foldFitOf(plans[index])(fold, training, y, test, settings, measurements), cancellationToken);
                selections[fold] = new FoldSelection(test, seed, index, scores);
                if (decisions is not null)
                {
                    var chosen = selections[fold].LabelRule!;
                    var probabilities = result.Item2;
                    for (var i = 0; i < test.Length; i++)
                    {
                        Metrics.CheckProbability(probabilities[i], test[i], nameof(probabilities));
                        decisions[test[i]] = chosen.IsPositive(probabilities[i]) ? chosen.PositiveLabel : chosen.NegativeLabel;
                    }
                }

                return result;
            }
            catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                throw new InvalidOperationException($"The search in outer fold {fold} failed: {error.Message}", error);
            }

            // The inner runner indexes y locally. Select features, original labels and any early stopping groups
            // from the source directly, without copying a whole feature matrix for each outer fold.
            FoldFit<TModel> InnerFit(TPlan plan)
            {
                var fit = foldFitOf(plan);
                return (innerFold, trainRows, trainTargets, testRows, settings, innerMeasurements) =>
                    fit(innerFold, SourceRows(trainRows), trainTargets, SourceRows(testRows), settings, innerMeasurements);
            }

            int[] SourceRows(int[] rows) => Array.ConvertAll(rows, row => training[row]);
        }
    }
}
