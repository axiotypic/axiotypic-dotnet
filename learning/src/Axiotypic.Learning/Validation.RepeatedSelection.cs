// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Learning;

public static partial class Validation
{
#pragma warning disable RS0026 // Plan and feature types distinguish these overloads.
    /// <summary>Compares dense regressors on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search.</remarks>
    public static RepeatedPlanSelection<TModel> SelectBestRepeated<TModel>(
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => Candidates(plans, features, targets, scores, cancellationToken).Select(split, options);

    /// <summary>Compares sparse regressors on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search.</remarks>
    public static RepeatedPlanSelection<TModel> SelectBestRepeated<TModel>(
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, features, targets, scores, cancellationToken).Select(split, options);

    /// <summary>Compares dense binary classifiers on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search. Classifiers must agree on both labels.</remarks>
    public static RepeatedPlanSelection<TModel> SelectBestRepeated<TModel>(
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Candidates(plans, features, targets, scores, cancellationToken).Select(split, options);

    /// <summary>Compares sparse binary classifiers on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search. Classifiers must agree on both labels.</remarks>
    public static RepeatedPlanSelection<TModel> SelectBestRepeated<TModel>(
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Candidates(plans, features, targets, scores, cancellationToken).Select(split, options);

    /// <summary>Compares text pipelines on the same draws and fits the winner to all rows.</summary>
    /// <remarks>Copies the candidate list. The first plan wins a tie on the mean primary comparison score.
    /// An undefined primary test score stops the search. Use scoring weights only.</remarks>
    public static RepeatedPlanSelection<FittedTextPipeline<TModel>> SelectBestRepeated<TModel>(
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        SplitSequence split, ValidationScores? scores = null, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, documents, targets, scores, cancellationToken).Select(split, options);

    /// <summary>Tests repeated selection for dense regression on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.</remarks>
    public static RepeatedNestedValidationResult<TModel> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IRegressionModel
        => Candidates(plans, features, targets, scores, cancellationToken).Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests repeated selection for sparse regression on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.</remarks>
    public static RepeatedNestedValidationResult<TModel> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, features, targets, scores, cancellationToken).Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests repeated selection for dense binary classification on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.</remarks>
    public static RepeatedNestedValidationResult<TModel> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : IBinaryClassificationModel
        => Candidates(plans, features, targets, scores, cancellationToken).Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests repeated selection for sparse binary classification on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.</remarks>
    public static RepeatedNestedValidationResult<TModel> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseBinaryClassificationModel
        => Candidates(plans, features, targets, scores, cancellationToken).Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests repeated selection for text regression on rows excluded from each search and refit.</summary>
    /// <remarks>Copies the candidate list. The builder receives the outer training rows in split order and
    /// returns a sequence indexed within that list. It can run concurrently for different outer splits.
    /// Each fit learns its own vocabulary. Use scoring weights only.</remarks>
    public static RepeatedNestedValidationResult<FittedTextPipeline<TModel>> EvaluateSelectionRepeated<TModel>(
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        SplitSequence outerSplit, Func<IReadOnlyList<int>, SplitSequence> innerSplit,
        ValidationScores? scores = null, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, documents, targets, scores, cancellationToken).Evaluate(outerSplit, innerSplit, options);
#pragma warning restore RS0026

    private static RepeatedCandidates<TModel> Candidates<TModel>(
        IReadOnlyList<IRegressor<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationScores? scores, CancellationToken cancellationToken)
        where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var scoring = new Scoring(scores ?? s_defaultScores, classifier: false);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        DenseData.ValidateTraining(features.AsReadOnlyTensorSpan(), targets,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        return new(scoring, targets, null,
            Array.ConvertAll(candidates, plan => FoldFitOf(plan, features, cancellationToken,
                bindRows: true, fitWeights: scoring.FitWeights)),
            (i, run) => FitPlan(candidates[i], features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    private static RepeatedCandidates<TModel> Candidates<TModel>(
        IReadOnlyList<ISparseRegressor<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationScores? scores, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var scoring = new Scoring(scores ?? s_defaultScores, classifier: false);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        SparseData.ValidateTraining(features, targets,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        return new(scoring, targets, null,
            Array.ConvertAll(candidates, plan => FoldFitOf(plan, features, cancellationToken,
                fitWeights: scoring.FitWeights)),
            (i, run) => FitPlan(candidates[i], features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    private static RepeatedCandidates<TModel> Candidates<TModel>(
        IReadOnlyList<IBinaryClassifier<TModel>> plans, Tensor<double> features, double[] targets,
        ValidationScores? scores, CancellationToken cancellationToken)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var scoring = new Scoring(scores ?? s_defaultScores, classifier: true);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        DenseData.TrainingShape(features.Lengths, targets.Length);
        DenseData.CheckFeatures(features.AsReadOnlyTensorSpan(),
            acceptsMissingFeatures: Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        var rule = SharedLabels(candidates, plan => plan.LabelRule);
        return new(scoring, scoring.EncodeTraining(rule, targets), rule,
            Array.ConvertAll(candidates, plan => FoldFitOf(plan, features, targets, cancellationToken,
                fitWeights: scoring.FitWeights)),
            (i, run) => FitPlan(candidates[i], features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    private static RepeatedCandidates<TModel> Candidates<TModel>(
        IReadOnlyList<ISparseBinaryClassifier<TModel>> plans, SparseMatrix<double> features, double[] targets,
        ValidationScores? scores, CancellationToken cancellationToken)
        where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        var scoring = new Scoring(scores ?? s_defaultScores, classifier: true);
        var candidates = CheckSelection(plans, scoring, targets.Length, RequireWeightedFit, cancellationToken);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features,
            Array.TrueForAll(candidates, plan => plan.AcceptsMissingFeatures));
        var rule = SharedLabels(candidates, plan => plan.LabelRule);
        return new(scoring, scoring.EncodeTraining(rule, targets), rule,
            Array.ConvertAll(candidates, plan => FoldFitOf(plan, features, targets, cancellationToken,
                fitWeights: scoring.FitWeights)),
            (i, run) => FitPlan(candidates[i], features, targets, scoring.FitWeights?.ToArray(), run, cancellationToken),
            cancellationToken);
    }

    private static RepeatedCandidates<FittedTextPipeline<TModel>> Candidates<TModel>(
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationScores? scores, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        var scoring = new Scoring(scores ?? s_defaultScores, classifier: false);
        var candidates = CheckSelection(plans, scoring, targets.Length, RejectTextFitWeights, cancellationToken);
        var all = CheckDocuments<TModel>(documents, targets, cancellationToken);
        return new(scoring, targets, null, Array.ConvertAll(candidates, plan => FoldFitOf(plan, all, cancellationToken)),
            (i, run) => candidates[i].Fit(all, targets, run, cancellationToken), cancellationToken);
    }

    private sealed class RepeatedCandidates<TModel>(Scoring scoring, double[] targets, LabelRule? rule,
        FoldFit<TModel>[] fits, Func<int, FitOptions, TModel> refit, CancellationToken cancellationToken)
    {
        internal RepeatedPlanSelection<TModel> Select(SplitSequence split, FitOptions? options)
        {
            ArgumentNullException.ThrowIfNull(split);
            var run = FitOptions.Resolve(options);
            var comparison = new RepeatedRun(scoring, targets, split, run, rule, nameof(split), cancellationToken);
            comparison.Begin(fits.Length);
            var (index, best, scores) = comparison.Compare(fits);
            cancellationToken.ThrowIfCancellationRequested();
            var progress = scoring.Scores!.Progress;
            progress?.StartRefit(0);
            var model = NameFailure(index, "when refitting on all rows", () => refit(index, run), cancellationToken);
            progress?.CompleteRefit(0);
            cancellationToken.ThrowIfCancellationRequested();
            return new RepeatedPlanSelection<TModel>(model, index, best!, scores);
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
                    // The builder must not be able to substitute a gap or test row before the refit.
                    var split = innerSplit(ImmutableCollectionsMarshal.AsImmutableArray(training))
                        ?? throw new InvalidOperationException("The inner split builder returned null.");
                    cancellationToken.ThrowIfCancellationRequested();
                    var inner = new RepeatedRun(scoring.ForRows(training), y, split, local, rule,
                        nameof(innerSplit), cancellationToken);
                    var candidates = Array.ConvertAll(fits, fit => ForTrainingRows(fit, training));
                    var (index, _, scores) = inner.Compare(candidates, search);
                    cancellationToken.ThrowIfCancellationRequested();
                    var result = NameFailure(index, "when refitting and predicting the outer test rows",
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
