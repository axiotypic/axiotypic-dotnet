// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.Learning;

public static partial class Validation
{
    // These have optional parameters and low priorities for the same reasons as the overloads for a classifier.
#pragma warning disable RS0026, RS0027 // The types of the plan and the documents tell a call from the other overloads.

    /// <summary>Fits and tests a plan on each fold of a split of documents, and scores it with root mean squared
    /// error.</summary>
    /// <remarks>Each fold learns its words from its own training documents.</remarks>
    /// <exception cref="ArgumentException">The split does not suit the number of documents, a document is null, the
    /// number of targets differs from the number of documents, a target is not finite, or no word occurs in enough
    /// training documents of a fold.</exception>
    [OverloadResolutionPriority(-11)]
    public static CrossValidationResult CrossValidate<TModel>(TextRegressionPipeline<TModel> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => CrossValidate(plan, documents, targets, split, Metrics.RootMeanSquaredError, options, cancellationToken);

    /// <summary>Fits and tests a plan on each fold of a split of documents, and scores each fold and all the predictions
    /// together.</summary>
    /// <remarks>
    /// Each fold learns its words, any scales and its model from its own training documents, in source order. The same
    /// seed and split hold out the same rows as for dense features. The rules for rows that no fold holds out, several
    /// workers, failed folds and cancellation are the same too.
    /// </remarks>
    /// <exception cref="ArgumentException">The split does not suit the number of documents, a document is null, the
    /// number of targets differs from the number of documents, a target is not finite, or no word occurs in enough
    /// training documents of a fold.</exception>
    [OverloadResolutionPriority(-12)]
    public static CrossValidationResult CrossValidate<TModel>(TextRegressionPipeline<TModel> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        ArgumentNullException.ThrowIfNull(metric);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        var all = CheckDocuments<TModel>(documents, targets, cancellationToken);
        return Run(all.Length, targets, split, (actual, predicted, _) => metric(actual, predicted), run,
            FoldFitOf(plan, all, cancellationToken), keepModels: false, cancellationToken);
    }

    /// <summary>Scores the same predictions several ways, learning the words and any scales within each fold.</summary>
    /// <remarks>Use <see cref="ValidationScores.KeepModels"/> to inspect each fold's words. Text plans accept
    /// scoring weights only.</remarks>
    [OverloadResolutionPriority(-11)]
    public static CrossValidationResult<FittedTextPipeline<TModel>> CrossValidate<TModel>(ValidationScores scores,
        TextRegressionPipeline<TModel> plan, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(documents);
        var scoring = CheckPlan(scores, plan, documents, targets, split, RejectTextFitWeights,
            classifier: false, cancellationToken);
        var all = CheckDocuments<TModel>(documents, targets, cancellationToken);
        return RunNamed(scoring, targets, split, options, FoldFitOf(plan, all, cancellationToken), cancellationToken);
    }

    /// <summary>Compares text pipelines on the same folds, then fits the winner on all supplied documents.</summary>
    /// <remarks>Each fit learns its own words and any scales. The first plan wins a tie. A failed fit or
    /// undefined score stops the search and identifies the plan and fold.</remarks>
    [OverloadResolutionPriority(-11)]
    public static PlanSelection<FittedTextPipeline<TModel>> SelectBest<TModel>(
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split, RegressionMetric metric, BestScore best, ComparedScore compared = ComparedScore.Pooled,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => SelectBest(plans, documents, targets, split, new Scoring(metric, best, compared), options, cancellationToken);

    /// <summary>Chooses a text pipeline by the primary score, then learns its words and model on all documents.</summary>
    /// <remarks>Each fold learns its own vocabulary. The first plan wins a tie. The search requires defined
    /// primary test scores. Additional measures can be undefined. Text plans accept scoring weights only.</remarks>
    [OverloadResolutionPriority(-11)]
    public static PlanSelection<FittedTextPipeline<TModel>> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => SelectBest(plans, documents, targets, split, new Scoring(scores, classifier: false), options, cancellationToken);

    /// <summary>Tests the choice of text pipeline on documents excluded from each search and refit.</summary>
    /// <remarks>The inner split builder receives source indices of the outer training documents in order.
    /// Its split indexes that list from zero. Every inner fit and outer refit learns its own words and any scales.
    /// Use <c>SelectBest</c> separately for a model fitted to all documents.</remarks>
    [OverloadResolutionPriority(-11)]
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<TextRegressionPipeline<TModel>> plans,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => EvaluateSelection(plans, documents, targets, outerSplit, innerSplit, new Scoring(metric, best, compared),
            options, cancellationToken);

    /// <summary>Tests text pipeline selection and reports every measure at both levels.</summary>
    /// <remarks>The inner split indexes the list of outer training documents. Each retained outer pipeline
    /// learned its words, any scales and its model on just those documents. Text plans accept scoring weights only.</remarks>
    [OverloadResolutionPriority(-11)]
    public static NestedValidationResult<FittedTextPipeline<TModel>> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => new(EvaluateSelection(plans, documents, targets, outerSplit, innerSplit,
            new Scoring(scores, classifier: false), options, cancellationToken));
#pragma warning restore RS0026, RS0027

    private static PlanSelection<FittedTextPipeline<TModel>> SelectBest<TModel>(
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split, Scoring scoring, FitOptions? options, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        var candidates = CheckSelection(plans, scoring, targets.Length, RejectTextFitWeights, cancellationToken);
        var run = FitOptions.Resolve(options);
        var all = CheckDocuments<TModel>(documents, targets, cancellationToken);
        var assignments = AssignFolds(split, all.Length, run.Seed!.Value);
        return Select(candidates, assignments, split.Folds, targets, scoring, run,
            plan => FoldFitOf(plan, all, cancellationToken),
            plan => plan.Fit(all, targets, run, cancellationToken), cancellationToken);
    }

    private static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<TextRegressionPipeline<TModel>> plans,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(outerSplit);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RejectTextFitWeights, cancellationToken);
        var all = CheckDocuments<TModel>(documents, targets, cancellationToken);
        return Evaluate(candidates, targets, outerSplit, innerSplit, scoring, options,
            plan => FoldFitOf(plan, all, cancellationToken), cancellationToken);
    }

    private static void RejectTextFitWeights(object _) =>
        throw new NotSupportedException("The WordCounter step cannot fit with row weights. Use WeightUse.ScoreOnly.");

    // An F# list finds an item by walking to it. Copy the references once, without learning any words.
    private static string[] CheckDocuments<TModel>(IReadOnlyList<string> documents, double[] targets,
        CancellationToken cancellationToken) where TModel : ISparseRegressionModel
    {
        TextRegressionPipeline<TModel>.CheckTraining(documents.Count, targets);
        var all = new string[targets.Length];
        var row = 0;
        foreach (var document in documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            all[row] = FittedWordCounter.Check(document, row, nameof(documents));
            row++;
        }

        return all;
    }

    private static FoldFit<FittedTextPipeline<TModel>> FoldFitOf<TModel>(TextRegressionPipeline<TModel> plan,
        string[] documents, CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
        => (_, trainRows, trainTargets, testRows, fitOptions, measurements) =>
        {
            var training = Array.ConvertAll(trainRows, row => documents[row]);
            measurements?.StartFit();
            var model = plan.Fit(training, trainTargets, fitOptions, cancellationToken);
            measurements?.StartPrediction();
            cancellationToken.ThrowIfCancellationRequested();
            var estimates = new double[testRows.Length];
            model.PredictInto(Array.ConvertAll(testRows, row => documents[row]), estimates);
            measurements?.EndPrediction();
            if (measurements is { IncludeTraining: true })
            {
                cancellationToken.ThrowIfCancellationRequested();
                measurements.TrainingPredictions = new double[training.Length];
                model.PredictInto(training, measurements.TrainingPredictions);
            }

            return (model, estimates);
        };
}
