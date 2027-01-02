// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // These have optional parameters and low priorities for the same reasons as the overloads for a classifier.
#pragma warning disable RS0026, RS0027 // The types of the plan and the documents tell a call from the other overloads.

    /// <summary>Fits and tests a plan on each fold of a split of documents, and scores it with root mean squared
    /// error.</summary>
    /// <remarks>Each fold learns its words from its own training documents.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="plan">Pipeline that learns a vocabulary from each training set.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The split does not suit the number of documents, a document is null, the
    /// number of targets differs from the number of documents, a target is not finite, or no word occurs in enough
    /// training documents of a fold.</exception>
    [OverloadResolutionPriority(-11)]
    public static CrossValidationResult CrossValidate<TModel>(TextRegressionPipeline<TModel> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Validate(plan, documents, targets, split, DefaultScoring, options, cancellationToken);

    /// <summary>Fits and tests a plan on each fold of a split of documents, and scores each fold and all the predictions
    /// together.</summary>
    /// <remarks>
    /// Each fold learns its words, any word weights or scales, and its model from its own training documents, in source
    /// order. The same seed and split hold out the same rows as for dense features. The rules for rows that no fold holds
    /// out, several workers, failed folds and cancellation are the same too.
    /// </remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="plan">Pipeline that learns a vocabulary from each training set.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">The split does not suit the number of documents, a document is null, the
    /// number of targets differs from the number of documents, a target is not finite, or no word occurs in enough
    /// training documents of a fold.</exception>
    [OverloadResolutionPriority(-12)]
    public static CrossValidationResult CrossValidate<TModel>(TextRegressionPipeline<TModel> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit split, RegressionMetric metric,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Validate(plan, documents, targets, split, Unnamed(metric), options, cancellationToken);

    /// <summary>Scores the same predictions several ways, learning the words and any word weights or scales within
    /// each fold.</summary>
    /// <remarks>Use <see cref="ValidationScores.KeepModels"/> to inspect each fold's words. Text plans accept
    /// scoring weights only.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures and optional outputs such as training scores and fitted models.</param>
    /// <param name="plan">Pipeline that learns a vocabulary from each training set.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    [OverloadResolutionPriority(-11)]
    public static CrossValidationResult<FittedTextPipeline<TModel>> CrossValidate<TModel>(ValidationScores scores,
        TextRegressionPipeline<TModel> plan, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(documents);
        var scoring = CheckPlan(scores, plan, documents, targets, split, RejectTextFitWeights,
            classifier: false, cancellationToken);
        var all = CheckDocuments(documents, targets, cancellationToken);
        return RunNamed(scoring, targets, split, options, FoldFitOf(plan, all, cancellationToken), cancellationToken);
    }

    // F# 11 prefers an overload without optional parameters. Without this one and the two for SelectBest, a function that
    // passes on a plan and targets without a type would not compile, because a classifier for several classes fits too.

    /// <summary>Scores the same predictions several ways, learning the words within each fold, with the default
    /// options.</summary>
    /// <remarks>This gives the same result as the overload with options. An F# function that passes on its plan and targets
    /// can leave out their types, and F# then infers a regression.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures and optional outputs such as training scores and fitted models.</param>
    /// <param name="plan">Pipeline that learns a vocabulary from each training set.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Rule identifying the rows held out for each test.</param>
    /// <returns>Held-out predictions in source order, fold scores and a pooled score.</returns>
    [OverloadResolutionPriority(-11)]
    public static CrossValidationResult<FittedTextPipeline<TModel>> CrossValidate<TModel>(ValidationScores scores,
        TextRegressionPipeline<TModel> plan, IReadOnlyList<string> documents, double[] targets, ValidationSplit split)
        where TModel : ISparseRegressionModel
        => CrossValidate(scores, plan, documents, targets, split, options: null, CancellationToken.None);

    /// <summary>Compares text pipelines on the same folds, then fits the winner on all supplied documents.</summary>
    /// <remarks>Each fit learns its own words and any word weights or scales. The first plan wins a tie. A failed fit
    /// or undefined score stops the search and identifies the plan and fold.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="plans">Text pipelines in order of preference for ties. Each fit learns its own vocabulary.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="metric">Scores observed and predicted values in matching order.</param>
    /// <param name="best">Whether to prefer the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of fold scores.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
    [OverloadResolutionPriority(-11)]
    public static PlanSelection<FittedTextPipeline<TModel>> SelectBest<TModel>(
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split, RegressionMetric metric, BestScore best, ComparedScore compared = ComparedScore.Pooled,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, documents, targets, new Scoring(metric, best, compared), cancellationToken)
            .Select(split, options);

    /// <summary>Chooses a text pipeline by the primary score, then learns its words and model on all documents.</summary>
    /// <remarks>Each fold learns its own vocabulary. The first plan wins a tie. The search requires defined
    /// primary test scores. Additional measures can be undefined. Text plans accept scoring weights only.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Text pipelines in order of preference for ties. Each fit learns its own vocabulary.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
    [OverloadResolutionPriority(-11)]
    public static PlanSelection<FittedTextPipeline<TModel>> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, documents, targets, new Scoring(scores, classifier: false), cancellationToken)
            .Select(split, options);

    /// <summary>Chooses a text pipeline by the primary score, then fits it to all documents, with the default
    /// options.</summary>
    /// <remarks>This gives the same result as the overload with options. An F# function that passes on its plans and targets
    /// can leave out their types, and F# then infers a regression.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Text pipelines in order of preference for ties. Each fit learns its own vocabulary.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="split">Rule that assigns the same held-out rows to every candidate.</param>
    /// <returns>The winner refitted on all rows and the scores used to choose it.</returns>
    [OverloadResolutionPriority(-11)]
    public static PlanSelection<FittedTextPipeline<TModel>> SelectBest<TModel>(ValidationScores scores,
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit split)
        where TModel : ISparseRegressionModel
        => SelectBest(scores, plans, documents, targets, split, options: null, CancellationToken.None);

    /// <summary>Tests the choice of text pipeline on documents excluded from each search and refit.</summary>
    /// <remarks>The inner split builder receives source indices of the outer training documents in order.
    /// Its split indexes that list from zero. Every inner fit and outer refit learns its own words and
    /// any word weights or scales. Use <c>SelectBest</c> separately for a model fitted to all documents.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="plans">Text pipelines in order of preference for ties. Each fit learns its own vocabulary.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="metric">Scores both levels. An undefined inner score stops the search.</param>
    /// <param name="best">Whether to prefer the smallest or largest score.</param>
    /// <param name="compared">Whether to compare pooled scores or means of fold scores.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    [OverloadResolutionPriority(-11)]
    public static NestedValidationResult EvaluateSelection<TModel>(IReadOnlyList<TextRegressionPipeline<TModel>> plans,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit outerSplit,
        Func<IReadOnlyList<int>, ValidationSplit> innerSplit, RegressionMetric metric, BestScore best,
        ComparedScore compared = ComparedScore.Pooled, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => Candidates(plans, documents, targets, new Scoring(metric, best, compared), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options);

    /// <summary>Tests text pipeline selection and reports every measure at both levels.</summary>
    /// <remarks>The inner split indexes the list of outer training documents. Each retained outer pipeline
    /// learned its words, any word weights or scales, and its model on just those documents. Text plans accept scoring
    /// weights only.</remarks>
    /// <typeparam name="TModel">Model fitted to the word counts.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan.</param>
    /// <param name="plans">Text pipelines in order of preference for ties. Each fit learns its own vocabulary.</param>
    /// <param name="documents">Source documents in the same order as the targets.</param>
    /// <param name="targets">One finite target per document, in the same order.</param>
    /// <param name="outerSplit">Partitions that reserve test rows for evaluating each choice and refit.</param>
    /// <param name="innerSplit">Builds the search split from the source indices of the outer training rows. Number rows
    /// locally, starting at zero in that list.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Outer test results and the choices made within each outer training set.</returns>
    [OverloadResolutionPriority(-11)]
    public static NestedValidationResult<FittedTextPipeline<TModel>> EvaluateSelection<TModel>(ValidationScores scores,
        IReadOnlyList<TextRegressionPipeline<TModel>> plans, IReadOnlyList<string> documents, double[] targets,
        ValidationSplit outerSplit, Func<IReadOnlyList<int>, ValidationSplit> innerSplit,
        FitOptions? options = null, CancellationToken cancellationToken = default)
        where TModel : ISparseRegressionModel
        => new(Candidates(plans, documents, targets, new Scoring(scores, classifier: false), cancellationToken)
            .Evaluate(outerSplit, innerSplit, options));
#pragma warning restore RS0026, RS0027

    private static CrossValidationResult Validate<TModel>(TextRegressionPipeline<TModel> plan,
        IReadOnlyList<string> documents, double[] targets, ValidationSplit split, Scoring scoring, FitOptions? options,
        CancellationToken cancellationToken)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();

        var run = FitOptions.Resolve(options);
        var all = CheckDocuments(documents, targets, cancellationToken);
        return Run(all.Length, targets, split, scoring, run, FoldFitOf(plan, all, cancellationToken), rule: null,
            keepModels: false, cancellationToken);
    }

    private static void RejectTextFitWeights(object _) =>
        throw new NotSupportedException("The WordCounter step cannot fit with row weights. Use WeightUse.ScoreOnly.");

    private static string[] CheckDocuments(IReadOnlyList<string> documents, double[] targets,
        CancellationToken cancellationToken)
    {
        TextPipeline.CheckTraining(documents.Count, targets);
        return CopyDocuments(documents, cancellationToken);
    }

    // An F# list finds an item by walking to it. Copy the references once, without learning any words.
    private static string[] CopyDocuments(IReadOnlyList<string> documents, CancellationToken cancellationToken)
    {
        var all = new string[documents.Count];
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
        => FoldFitOf(rows => Array.ConvertAll(rows, row => documents[row]),
            (_, training, targets, _, options) => plan.Fit(training, targets, options, cancellationToken),
            (model, rows, estimates) => model.PredictInto(rows, estimates), cancellationToken);
}
