// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Learning;

public static partial class Validation
{
    // RS0026 keeps a call from matching two overloads if a later release adds an optional parameter to one of them.
    // The types of the plans and the features tell these apart.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters

    /// <summary>Tests several plans on the same folds, and fits the one with the best score to all rows.</summary>
    /// <remarks>
    /// <para>
    /// The scores of each plan are those that <c>CrossValidate</c> gives it with the same split and with
    /// <see cref="PlanSelection{TModel}.Seed"/>. The plans run one after another. With multiple workers, the folds of
    /// one plan run at the same time, so the plan and the metric must support concurrent calls.
    /// </para>
    /// <para>
    /// The first plan that fails stops the run, and so does a score of NaN. A fold score of NaN stops it even if the
    /// pooled scores are compared. If the plan or the metric threw an exception, that is the
    /// <see cref="Exception.InnerException"/>. The rules for rows that no fold holds out, for several failed folds and
    /// for cancellation are the same as for <c>CrossValidate</c>.
    /// </para>
    /// <para>The best score is a little too good, because it was chosen for being the best. For a fair estimate, keep some
    /// rows out of this call and score the returned model on them.</para>
    /// </remarks>
    /// <param name="plans">One or more regressors or pipelines to compare. If two scores are equal, the
    /// plan that is earlier in the list wins, so put the simplest one first.</param>
    /// <param name="features">One row per observation.</param>
    /// <param name="targets">One target per row.</param>
    /// <param name="split">The rows that each fold holds out. They are chosen once, and are the same for every plan.</param>
    /// <param name="metric">The score. It must be a number for every fold.</param>
    /// <param name="best">Whether the smallest or the largest score is the best.</param>
    /// <param name="compared">Whether to compare the pooled scores or the means of the fold scores.</param>
    /// <param name="options">Settings for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="ArgumentException">There are no plans, the data have the wrong shape, the split does not suit the
    /// rows, a target is not finite, a feature is infinite, or a feature is missing and a plan does not accept it.</exception>
    /// <exception cref="InvalidOperationException">A fit or the metric failed, or a score is NaN. The message gives the
    /// position of the plan in the list and the fold.</exception>
    public static PlanSelection<TModel> SelectBest<TModel>(IReadOnlyList<IRegressor<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit split, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => SelectBest(plans, features, targets, split, new Scoring(metric, best, compared), options, cancellationToken);

    private static PlanSelection<TModel> SelectBest<TModel>(IReadOnlyList<IRegressor<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit split, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        var run = FitOptions.Resolve(options);
        DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        var assignments = AssignFolds(split, targets.Length, run.Seed!.Value);
        CheckFoldWeights(scoring.FitWeights, assignments, split.Folds);
        return Select(candidates, assignments, split.Folds, targets, scoring, run,
            plan => FoldFitOf(plan, features, cancellationToken, fitWeights: scoring.FitWeights),
            plan => FitPlan(plan, features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    /// <summary>Tests several plans on the same folds of sparse features, and fits the one with the best score to all
    /// rows.</summary>
    /// <remarks>The rules are the same as for dense features.</remarks>
    /// <param name="plans">One or more regressors or pipelines to compare. If two scores are equal, the
    /// plan that is earlier in the list wins, so put the simplest one first.</param>
    /// <param name="features">One row per observation.</param>
    /// <param name="targets">One target per row.</param>
    /// <param name="split">The rows that each fold holds out. They are chosen once, and are the same for every plan.</param>
    /// <param name="metric">The score. It must be a number for every fold.</param>
    /// <param name="best">Whether the smallest or the largest score is the best.</param>
    /// <param name="compared">Whether to compare the pooled scores or the means of the fold scores.</param>
    /// <param name="options">Settings for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="ArgumentException">There are no plans, the data have the wrong shape, the split does not suit the
    /// rows, a target is not finite, a feature is infinite, or a feature is missing and a plan does not accept it.</exception>
    /// <exception cref="InvalidOperationException">A fit or the metric failed, or a score is NaN. The message gives the
    /// position of the plan in the list and the fold.</exception>
    public static PlanSelection<TModel> SelectBest<TModel>(IReadOnlyList<ISparseRegressor<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => SelectBest(plans, features, targets, split, new Scoring(metric, best, compared), options, cancellationToken);

    private static PlanSelection<TModel> SelectBest<TModel>(IReadOnlyList<ISparseRegressor<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        var run = FitOptions.Resolve(options);
        SparseData.ValidateTraining(features, targets,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        var assignments = AssignFolds(split, targets.Length, run.Seed!.Value);
        CheckFoldWeights(scoring.FitWeights, assignments, split.Folds);
        return Select(candidates, assignments, split.Folds, targets, scoring, run,
            plan => FoldFitOf(plan, features, cancellationToken, fitWeights: scoring.FitWeights),
            plan => FitPlan(plan, features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    /// <summary>Tests several classifiers on the same folds, and fits the one with the best score to all
    /// rows.</summary>
    /// <remarks>The metric gets the probabilities of the positive label. As targets it gets 1 for that label and 0 for
    /// the other. Every plan must have the same positive label and the same negative label, but the thresholds can
    /// differ. The other rules are the same as for a regressor.</remarks>
    /// <param name="plans">One or more classifiers to compare. If two scores are equal, the
    /// plan that is earlier in the list wins, so put the simplest one first.</param>
    /// <param name="features">One row per observation.</param>
    /// <param name="targets">One label per row.</param>
    /// <param name="split">The rows that each fold holds out. They are chosen once, and are the same for every plan.</param>
    /// <param name="metric">The score. It must be a number for every fold.</param>
    /// <param name="best">Whether the smallest or the largest score is the best.</param>
    /// <param name="compared">Whether to compare the pooled scores or the means of the fold scores.</param>
    /// <param name="options">Settings for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="ArgumentException">There are no plans, two plans have different labels, the data have the wrong
    /// shape, the split does not suit the rows, a target is not one of the two labels, a fold trains on one label only, a
    /// feature is infinite, or a feature is missing and a plan does not accept it.</exception>
    /// <exception cref="InvalidOperationException">A fit or the metric failed, or a score is NaN. The message gives the
    /// position of the plan in the list and the fold.</exception>
    public static PlanSelection<TModel> SelectBest<TModel>(IReadOnlyList<IBinaryClassifier<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit split, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => SelectBest(plans, features, targets, split, new Scoring(metric, best, compared), options, cancellationToken);

    private static PlanSelection<TModel> SelectBest<TModel>(IReadOnlyList<IBinaryClassifier<TModel>> plans,
        Tensor<double> features, double[] targets, ValidationSplit split, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(),
            acceptsMissingFeatures: Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        var rule = SharedLabels(candidates, plan => plan.LabelRule);
        var encoded = scoring.EncodeTraining(rule, targets);
        var assignments = AssignFolds(split, targets.Length, run.Seed!.Value);
        CheckFoldLabels(rule, encoded, assignments, split, scoring.FitWeights);
        return Select(candidates, assignments, split.Folds, encoded, scoring, run,
            plan => FoldFitOf(plan, features, targets, cancellationToken, fitWeights: scoring.FitWeights),
            plan => FitPlan(plan, features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    /// <summary>Tests several classifiers on the same folds of sparse features, and fits the one with the best score to all
    /// rows.</summary>
    /// <remarks>The metric gets the probabilities of the positive label. As targets it gets 1 for that label and 0 for
    /// the other. Every plan must have the same positive label and the same negative label, but the thresholds can
    /// differ. The other rules are the same as for a regressor.</remarks>
    /// <param name="plans">One or more classifiers to compare. If two scores are equal, the
    /// plan that is earlier in the list wins, so put the simplest one first.</param>
    /// <param name="features">One row per observation.</param>
    /// <param name="targets">One label per row.</param>
    /// <param name="split">The rows that each fold holds out. They are chosen once, and are the same for every plan.</param>
    /// <param name="metric">The score. It must be a number for every fold.</param>
    /// <param name="best">Whether the smallest or the largest score is the best.</param>
    /// <param name="compared">Whether to compare the pooled scores or the means of the fold scores.</param>
    /// <param name="options">Settings for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the run.</param>
    /// <exception cref="ArgumentException">There are no plans, two plans have different labels, the data have the wrong
    /// shape, the split does not suit the rows, a target is not one of the two labels, a fold trains on one label only, a
    /// feature is infinite, or a feature is missing and a plan does not accept it.</exception>
    /// <exception cref="InvalidOperationException">A fit or the metric failed, or a score is NaN. The message gives the
    /// position of the plan in the list and the fold.</exception>
    public static PlanSelection<TModel> SelectBest<TModel>(IReadOnlyList<ISparseBinaryClassifier<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => SelectBest(plans, features, targets, split, new Scoring(metric, best, compared), options, cancellationToken);

    private static PlanSelection<TModel> SelectBest<TModel>(IReadOnlyList<ISparseBinaryClassifier<TModel>> plans,
        SparseMatrix<double> features, double[] targets, ValidationSplit split, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        var run = FitOptions.Resolve(options);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features, Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        var rule = SharedLabels(candidates, plan => plan.LabelRule);
        var encoded = scoring.EncodeTraining(rule, targets);
        var assignments = AssignFolds(split, targets.Length, run.Seed!.Value);
        CheckFoldLabels(rule, encoded, assignments, split, scoring.FitWeights);
        return Select(candidates, assignments, split.Folds, encoded, scoring, run,
            plan => FoldFitOf(plan, features, targets, cancellationToken, fitWeights: scoring.FitWeights),
            plan => FitPlan(plan, features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }
#pragma warning restore RS0026

    // Check the whole list before fitting any candidate, including the last step of each pipeline.
    private static TPlan[] CheckSelection<TPlan>(IReadOnlyList<TPlan> plans, Scoring scoring, int rows,
        Action<TPlan> requireWeightedFit, CancellationToken cancellationToken)
        where TPlan : class
    {
        ArgumentNullException.ThrowIfNull(plans);
        cancellationToken.ThrowIfCancellationRequested();
        TPlan[] candidates = [.. plans];
        if (candidates.Length == 0)
        {
            throw new ArgumentException("Supply at least one plan.", nameof(plans));
        }

        var missing = Array.IndexOf(candidates, null);
        if (missing >= 0)
        {
            throw new ArgumentException($"The plan at index {missing} is null.", nameof(plans));
        }

        scoring.CheckRows(rows);
        if (scoring.FitWeights is not null)
        {
            foreach (var candidate in candidates)
            {
                requireWeightedFit(candidate);
            }
        }

        return candidates;
    }

    // The metric gets 1 for the positive label, so scores compare only if every plan means the same label by that.
    private static LabelRule SharedLabels<TPlan>(TPlan[] plans, Func<TPlan, LabelRule> ruleOf)
    {
        var first = ruleOf(plans[0]);
        var other = Array.FindIndex(plans, plan => ruleOf(plan) is var rule
            && (rule.PositiveLabel != first.PositiveLabel || rule.NegativeLabel != first.NegativeLabel));
        return other < 0 ? first
            : throw new ArgumentException($"The plan at index {other} has other labels than the first plan.", nameof(plans));
    }

    // Runs the plans on data that are already checked.
    private static PlanSelection<TModel> Select<TPlan, TModel>(TPlan[] plans, int[] assignments, int folds, double[] targets,
        Scoring scoring, FitOptions run,
        Func<TPlan, FoldFit<TModel>> foldFitOf, Func<TPlan, TModel> fitAllRows, CancellationToken cancellationToken)
    {
        var progress = scoring.Scores?.Progress;
        progress?.Begin(folds, plans.Length);
        var (bestIndex, bestReport, scores) = Compare(plans, assignments, folds, targets, scoring, run,
            foldFitOf, scoring.KeepModels, search: 0, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        progress?.StartRefit(0);
        var model = NameFailure(bestIndex, "on all rows, after it had the best score", () => fitAllRows(plans[bestIndex]),
            cancellationToken);
        progress?.CompleteRefit(0);
        cancellationToken.ThrowIfCancellationRequested();
        return new PlanSelection<TModel>(model, bestIndex, bestReport, scores);
    }

    // A standalone search refits on every row. A nested search refits only on its outer training rows.
    private static (int BestIndex, CrossValidationResult BestReport, PlanScores[] Scores) Compare<TPlan, TModel>(
        TPlan[] plans, int[] assignments, int folds, double[] targets, Scoring scoring, FitOptions run,
        Func<TPlan, FoldFit<TModel>> foldFitOf, bool keepModels, int search, CancellationToken cancellationToken)
    {
        var scores = new PlanScores[plans.Length];
        var bestIndex = 0;
        CrossValidationResult? bestReport = null;
        for (var i = 0; i < plans.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            scoring.Scores?.Progress?.StartCandidate(search, i, folds);
            var report = RunFolds(assignments, folds, targets, scoring, run, foldFitOf(plans[i]), keepModels,
                planIndex: i, cancellationToken, search: search);
            scores[i] = new PlanScores(report);

            // Fold scores of opposite infinities have no mean.
            var score = CheckScore(i, "on average over the folds", Compared(scores[i]));

            // An equal score does not replace an earlier plan.
            if (bestReport is null || (scoring.Best == BestScore.Smallest ? score < Compared(scores[bestIndex])
                : score > Compared(scores[bestIndex])))
            {
                (bestIndex, bestReport) = (i, report);
            }
        }

        return (bestIndex, bestReport!, scores);

        double Compared(PlanScores plan) =>
            scoring.Compared == ComparedScore.Pooled ? plan.PooledScore : plan.MeanFoldScore;
    }

    // Scores some rows. If the run compares several plans, a failure or a score of NaN names the plan.
    private static double Score(int? planIndex, string place, Func<double> score, CancellationToken cancellationToken) =>
        planIndex is { } plan ? CheckScore(plan, place, NameFailure(plan, place, score, cancellationToken)) : score();

    private static double CheckScore(int plan, string place, double score) => !double.IsNaN(score) ? score
        : throw new InvalidOperationException($"The score of the plan at index {plan} is not a number {place}.");

    private static T NameFailure<T>(int plan, string place, Func<T> action, CancellationToken cancellationToken)
    {
        try
        {
            return action();
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException($"The plan at index {plan} failed {place}: {error.Message}", error);
        }
    }
}
