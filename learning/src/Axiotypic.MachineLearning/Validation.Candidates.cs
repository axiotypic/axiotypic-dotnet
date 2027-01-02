// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    private static PlanSearch<TModel> Candidates<TModel>(
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        Scoring scoring, CancellationToken cancellationToken)
        where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        return new(scoring, targets, null,
            Array.ConvertAll(candidates, plan => FoldFitOf(plan, features, cancellationToken,
                fitWeights: scoring.FitWeights)),
            (i, run) => FitPlan(candidates[i], features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    private static PlanSearch<TModel> Candidates<TModel>(
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        Scoring scoring, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        SparseData.ValidateTraining(features, targets,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        return new(scoring, targets, null,
            Array.ConvertAll(candidates, plan => FoldFitOf(plan, features, cancellationToken,
                fitWeights: scoring.FitWeights)),
            (i, run) => FitPlan(candidates[i], features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    private static PlanSearch<TModel> Candidates<TModel>(
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        Scoring scoring, CancellationToken cancellationToken)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(),
            acceptsMissingFeatures: Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        var classifiers = Array.ConvertAll(candidates, plan => (Plan: plan, Rule: plan.LabelRule));
        var rule = SharedLabels(classifiers, candidate => candidate.Rule, scoring);
        return new(scoring, scoring.EncodeTraining(rule, targets), rule,
            Array.ConvertAll(classifiers, candidate => FoldFitOf(candidate.Plan, candidate.Rule, features, targets,
                cancellationToken, scoring.FitWeights)),
            (i, run) => FitPlan(classifiers[i].Plan, classifiers[i].Rule, features, targets,
                scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    private static PlanSearch<TModel> Candidates<TModel>(
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        Scoring scoring, CancellationToken cancellationToken)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        var classifiers = Array.ConvertAll(candidates, plan => (Plan: plan, Rule: plan.LabelRule));
        var rule = SharedLabels(classifiers, candidate => candidate.Rule, scoring);
        return new(scoring, scoring.EncodeTraining(rule, targets), rule,
            Array.ConvertAll(classifiers, candidate => FoldFitOf(candidate.Plan, candidate.Rule, features, targets,
                cancellationToken, scoring.FitWeights)),
            (i, run) => FitPlan(classifiers[i].Plan, classifiers[i].Rule, features, targets,
                scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    private static PlanSearch<FittedTextPipeline<TModel>> Candidates<TModel>(
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        Scoring scoring, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RejectTextFitWeights, cancellationToken);
        var all = CheckDocuments(documents, targets, cancellationToken);
        return new(scoring, targets, null, Array.ConvertAll(candidates, plan => FoldFitOf(plan, all, cancellationToken)),
            (i, run) => candidates[i].Fit(all, targets, run, cancellationToken), cancellationToken);
    }

    private static PlanSearch<FittedTextClassificationPipeline<TModel>> Candidates<TModel>(
        IReadOnlyList<TextClassificationPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        Scoring scoring, CancellationToken cancellationToken)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RejectTextFitWeights, cancellationToken);
        var all = CheckDocuments(documents, targets, cancellationToken);
        var rule = SharedLabels(candidates, plan => plan.LabelRule, scoring);
        return new(scoring, scoring.EncodeTraining(rule, targets), rule,
            Array.ConvertAll(candidates, plan => FoldFitOf(plan, all, targets, cancellationToken)),
            (i, run) => candidates[i].Fit(all, targets, run, cancellationToken), cancellationToken);
    }

    // Array.AsReadOnly exposes the training array through ICollection.SyncRoot. The builder must not be able
    // to substitute a held-out row before the inner fits or the outer refit.
    private static TSplit BuildInnerSplit<TSplit>(Func<IReadOnlyList<int>, TSplit> builder, int[] training)
        where TSplit : class =>
        builder(ImmutableCollectionsMarshal.AsImmutableArray(training))
            ?? throw new InvalidOperationException("The inner split builder returned null.");

    // The candidates of one search, on data that are already checked. Every kind of plan follows the same rules here.
    private sealed partial class PlanSearch<TModel>(Scoring scoring, double[] targets, LabelRule? rule,
        FoldFit<TModel>[] fits, Func<int, FitOptions, TModel> refit, CancellationToken cancellationToken)
    {
        internal PlanSelection<TModel> Select(ValidationSplit split, FitOptions? options)
        {
            var (model, index, report, scores) = SelectAndRefit(split, options,
                assignments => CheckFolds(rule, targets, assignments, split, scoring.FitWeights));
            return new PlanSelection<TModel>(model, index, report, scores, scoring.Compared, scoring.Scores?.Primary.Name);
        }

        // For plans with several classes. The targets are then the positions of the classes.
        internal MulticlassPlanSelection<TModel> SelectClasses(ValidationSplit split, FitOptions? options)
        {
            var classes = scoring.Classes!;
            var observed = Array.ConvertAll(targets, position => (int)position);
            var (model, index, report, scores) = SelectAndRefit(split, options,
                assignments => CheckFoldClasses(classes, observed, assignments, split, scoring.FitWeights));
            return new MulticlassPlanSelection<TModel>(model, index, new MulticlassValidationResult<TModel>(classes,
                observed, scoring.ScoreWeights, (CrossValidationResult<TModel>)report), scores);
        }

        private (TModel Model, int BestIndex, CrossValidationResult BestReport, PlanScores[] Scores) SelectAndRefit(
            ValidationSplit split, FitOptions? options, Action<int[]> checkFolds)
        {
            ArgumentNullException.ThrowIfNull(split);
            var run = FitOptions.Resolve(options);
            var assignments = AssignFolds(split, targets.Length, run.Seed!.Value);
            checkFolds(assignments);
            scoring.Scores?.Progress?.Begin(split.Folds, fits.Length);
            var (index, report, scores) = Compare(fits, assignments, split.Folds, targets, scoring, run,
                scoring.KeepModels, search: 0);
            return (Refit(index, run, "on all rows, after it had the best score"), index, report, scores);
        }

        internal NestedValidationResult Evaluate(ValidationSplit outerSplit,
            Func<IReadOnlyList<int>, ValidationSplit> innerSplit, FitOptions? options)
        {
            ArgumentNullException.ThrowIfNull(outerSplit);
            ArgumentNullException.ThrowIfNull(innerSplit);
            var run = FitOptions.Resolve(options);
            var assignments = AssignFolds(outerSplit, targets.Length, run.Seed!.Value);
            CheckFolds(rule, targets, assignments, outerSplit, scoring.FitWeights);
            var selections = new FoldSelection[outerSplit.Folds];
            scoring.Scores?.Progress?.Begin(outerSplit.Folds, fits.Length, nested: true);

            // Outer rows can have different cutoffs. Score their actual decisions, including in the pooled score.
            double[]? decisions = null;
            var outerScoring = scoring;
            if (scoring.Search is { } threshold)
            {
                decisions = new double[targets.Length];
                Array.Fill(decisions, double.NaN);
                outerScoring = new Scoring((_, _, rows) =>
                    ScoreDecisions(threshold, targets, decisions, rule!, scoring.ScoreWeights, rows));
            }

            var outer = RunFolds<TModel>(assignments, outerSplit.Folds, targets, outerScoring, run, Search,
                rule, scoring.KeepModels, planIndex: null, cancellationToken, selections);
            return new NestedValidationResult(outer, selections, decisions);

            (TModel, double[]) Search(int fold, int[] training, double[] y, int[] test, FitOptions fitOptions,
                FoldMeasurements? measurements)
            {
                try
                {
                    var settings = fitOptions with { Seed = InnerSeed(run.Seed.Value, fold) };
                    var split = BuildInnerSplit(innerSplit, training);
                    cancellationToken.ThrowIfCancellationRequested();
                    var inner = AssignFolds(split, training.Length, settings.Seed.Value, nameof(innerSplit));
                    var local = scoring.ForRows(training);
                    CheckFolds(rule, y, inner, split, local.FitWeights, nameof(innerSplit));
                    var (index, _, scores) = Compare(Array.ConvertAll(fits, fit => ForTrainingRows(fit, training)), inner,
                        split.Folds, y, local, settings, keepModels: false, search: fold);
                    cancellationToken.ThrowIfCancellationRequested();
                    var result = scoring.NameFailure(index, "when refitting and predicting the outer test rows",
                        () => fits[index](fold, training, y, test, settings, measurements), cancellationToken);
                    selections[fold] = new FoldSelection(test, settings.Seed.Value, index, scores);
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
            }
        }

        // A standalone search refits on every row. A nested search refits only on its outer training rows.
        private (int BestIndex, CrossValidationResult BestReport, PlanScores[] Scores) Compare(FoldFit<TModel>[] candidates,
            int[] assignments, int folds, double[] actual, Scoring local, FitOptions run, bool keepModels, int search)
        {
            var scores = new PlanScores[candidates.Length];
            var bestIndex = 0;
            CrossValidationResult? bestReport = null;
            for (var i = 0; i < candidates.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                local.Scores?.Progress?.StartCandidate(search, i, folds);
                var report = RunFolds(assignments, folds, actual, local, run, candidates[i], rule, keepModels,
                    planIndex: i, cancellationToken, search: search);
                scores[i] = new PlanScores(report);

                // Fold scores of opposite infinities have no mean.
                var score = scoring.CheckScore(i, "on average over the folds", Compared(scores[i]));
                if (bestReport is null || IsBetter(local.Best, score, Compared(scores[bestIndex])))
                {
                    (bestIndex, bestReport) = (i, report);
                }
            }

            return (bestIndex, bestReport!, scores);

            double Compared(PlanScores plan) =>
                local.Compared == ComparedScore.Pooled ? plan.PooledScore : plan.MeanFoldScore;
        }

        private TModel Refit(int index, FitOptions run, string place)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var progress = scoring.Scores?.Progress;
            progress?.StartRefit(0);
            var model = scoring.NameFailure(index, place, () => refit(index, run), cancellationToken);
            progress?.CompleteRefit(0);
            cancellationToken.ThrowIfCancellationRequested();
            return model;
        }

        internal RepeatedPlanSelection<TModel> Select(SplitSequence split, FitOptions? options)
        {
            ArgumentNullException.ThrowIfNull(split);
            var run = FitOptions.Resolve(options);
            var comparison = new RepeatedRun(scoring, targets, split, run, rule, nameof(split), cancellationToken);
            comparison.Begin(fits.Length);
            var (index, best, scores) = comparison.Compare(fits);
            return new RepeatedPlanSelection<TModel>(Refit(index, run, "when refitting on all rows"), index, best!, scores);
        }

        internal RepeatedNestedValidationResult<TModel> Evaluate(SplitSequence outerSplit,
            Func<IReadOnlyList<int>, SplitSequence> innerSplit, FitOptions? options)
        {
            ArgumentNullException.ThrowIfNull(outerSplit);
            ArgumentNullException.ThrowIfNull(innerSplit);
            var outer = new RepeatedRun(scoring, targets, outerSplit, FitOptions.Resolve(options), rule,
                nameof(outerSplit), cancellationToken);
            outer.Begin(fits.Length, nested: true);
            var selections = new RepeatedFoldSelection[outer.FoldCount];
            var report = outer.Run<TModel>(Search, selections: selections);
            return new RepeatedNestedValidationResult<TModel>(report, selections);

            (TModel, double[]) Search(int search, int[] training, double[] y, int[] test, FitOptions settings,
                FoldMeasurements? measurements)
            {
                var (repetition, fold) = Math.DivRem(search, outerSplit.SplitsPerRepetition);
                try
                {
                    var seed = InnerSeed(settings.Seed!.Value, fold);
                    var local = settings with { Seed = seed };
                    var split = BuildInnerSplit(innerSplit, training);
                    cancellationToken.ThrowIfCancellationRequested();
                    var inner = new RepeatedRun(scoring.ForRows(training), y, split, local, rule,
                        nameof(innerSplit), cancellationToken);
                    var candidates = Array.ConvertAll(fits, fit => ForTrainingRows(fit, training));
                    var (index, _, scores) = inner.Compare(candidates, search);
                    cancellationToken.ThrowIfCancellationRequested();
                    var result = scoring.NameFailure(index, "when refitting and predicting the outer test rows",
                        () => fits[index](fold, training, y, test, local, measurements), cancellationToken);
                    selections[search] = new RepeatedFoldSelection(repetition, fold, seed, index, scores);
                    return result;
                }
                catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    throw new InvalidOperationException(
                        $"The search in outer repetition {repetition}, split {fold} failed: {error.Message}", error);
                }
            }
        }
    }
}
