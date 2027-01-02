// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;

namespace Axiotypic.MachineLearning;

public static partial class Validation
{
    // The low priorities let an F# function that passes on a plan and targets without a type keep inferring a text regressor.
    // F# 11 ignores them and needs the overloads for a regressor that have no options.
#pragma warning disable RS0026 // The plan and target types distinguish these overloads.
    /// <summary>Fits a text classifier for several declared classes once per fold and scores its probabilities with all
    /// requested measures.</summary>
    /// <remarks>
    /// <para>Each fold learns its own vocabulary, any word weights or scales, and its classifier from its training
    /// documents. A word that occurs only in held-out documents gets no column. Use
    /// <see cref="ValidationScores.KeepModels"/> to inspect the fitted steps.</para>
    /// <para>The rules for the classes of each fold, the scores and the result are the same as for dense features.</para>
    /// <para>The scores can use weights, but the word counter cannot. For weighted scores, pass
    /// <see cref="WeightUse.ScoreOnly"/> to <see cref="ValidationScores.WithWeights"/>.</para>
    /// </remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="scores">Measures and optional outputs such as training scores and fitted models.</param>
    /// <param name="plan">The text pipeline to fit on each training set. Its classes are the columns of the
    /// probabilities.</param>
    /// <param name="documents">Original documents in source order. Inputs are borrowed for the run.</param>
    /// <param name="targets">One declared label per document, in source order.</param>
    /// <param name="split">Rule identifying the documents held out for each test.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>Held-out probabilities in source order, fold scores and a pooled score.</returns>
    /// <exception cref="ArgumentException">A document is null, the numbers of documents and labels differ, a label or weight
    /// is not valid, the split does not suit the documents, a training set lacks a class or has no words that meet the
    /// document minimum, the documents times the classes exceed the maximum array length, or a score does not support
    /// several classes.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    /// <exception cref="InvalidOperationException">A fitted model changed the classes or their order, or returned
    /// probabilities that are not valid.</exception>
    [OverloadResolutionPriority(-14)]
    public static MulticlassValidationResult<FittedTextMulticlassClassificationPipeline<TModel>> CrossValidate<TModel>(
        ValidationScores scores, TextMulticlassClassificationPipeline<TModel> plan, IReadOnlyList<string> documents,
        string[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseMulticlassClassificationModel
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(split);
        cancellationToken.ThrowIfCancellationRequested();
        var classes = plan.Classes;
        var scoring = new Scoring(scores, classifier: true, severalClasses: true) { Classes = classes };
        scoring.CheckRows(targets.Length);
        if (scoring.FitWeights is not null)
        {
            RejectTextFitWeights(plan);
        }

        var (all, observed) = CheckClassDocuments(classes, documents, targets, scoring, cancellationToken);
        return RunClasses(classes, observed, scores, scoring, split, options,
            FoldFitOf(plan, all, targets, cancellationToken), cancellationToken);
    }

    /// <summary>Compares text classifiers for the same declared classes by the primary score and fits the winner to all
    /// documents.</summary>
    /// <remarks>
    /// <para>Every plan must have the same classes in the same order, because one matrix holds the probabilities. The
    /// first plan wins a tie, so put the simplest one first.</para>
    /// <para>Each fit learns its own vocabulary, any word weights or scales, and its classifier from its training
    /// documents. The scores of each plan are those that <c>CrossValidate</c> gives it with the same split and seed. A
    /// failed fit or an undefined primary score stops the search.</para>
    /// </remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan. Use
    /// <see cref="WeightUse.ScoreOnly"/> for weights.</param>
    /// <param name="plans">Text pipelines with the same classes, in order of preference for ties.</param>
    /// <param name="documents">Original documents in source order. Inputs are borrowed for the run.</param>
    /// <param name="targets">One declared label per document, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out documents to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The winner refitted on all documents, its held-out probabilities and the scores used to choose
    /// it.</returns>
    /// <exception cref="ArgumentException">There are no plans, two plans have other classes or another order, a document,
    /// label or weight is not valid, the split does not suit the documents, a training set lacks a class, the documents
    /// times the classes exceed the maximum array length, or a score does not support several classes.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    /// <exception cref="InvalidOperationException">A fit or score failed, or a primary score is NaN. The message names
    /// the plan, and the fold if one failed. A fit fails if no word occurs in enough of its training documents.</exception>
    /// <example>
    /// Compare two penalties for messages about three topics. Each half of the messages tests the model of the other half.
    /// <code>
    /// using Axiotypic.MachineLearning;
    /// using System.Linq;
    ///
    /// var topics = new ClassLabels("billing", "delivery", "returns");
    /// string[] messages = ["invoice invoice", "invoice parcel parcel", "refund", "invoice refund", "parcel", "refund refund"];
    /// string[] y = ["billing", "delivery", "returns", "billing", "delivery", "returns"];
    /// double[] penalties = [5, 0.5];
    /// var plans = penalties.Select(penalty => TextPipeline.Start(Transforms.CountWords())
    ///     .Then(Classifiers.MultinomialLogistic(topics, penalty))).ToArray();
    /// var selection = Validation.SelectBest(new ValidationScores(ValidationScore.LogLoss), plans, messages, y,
    ///     Splits.KFold(2, shuffle: false));
    /// double penalty = penalties[selection.BestIndex]; // 0.5
    /// double loss = selection.Best.PooledScore;        // 0.574
    /// string[] later = selection.Model.PredictLabels(["Where is my parcel?"]); // "delivery"
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.MachineLearning
    ///
    /// let topics = ClassLabels("billing", "delivery", "returns")
    /// let messages = [ "invoice invoice"; "invoice parcel parcel"; "refund"; "invoice refund"; "parcel"; "refund refund" ]
    /// let y = [| "billing"; "delivery"; "returns"; "billing"; "delivery"; "returns" |]
    /// let penalties = [ 5.; 0.5 ]
    ///
    /// let plans =
    ///     [ for penalty in penalties ->
    ///         TextPipeline.Start(Transforms.CountWords()).Then(Classifiers.MultinomialLogistic(topics, penalty)) ]
    ///
    /// let selection =
    ///     Validation.SelectBest(
    ///         ValidationScores ValidationScore.LogLoss, plans, messages, y, Splits.KFold(2, shuffle = false))
    ///
    /// let penalty = penalties[selection.BestIndex] // 0.5
    /// let loss = selection.Best.PooledScore        // 0.574
    /// let later = selection.Model.PredictLabels [ "Where is my parcel?" ] // "delivery"
    /// </code>
    /// </example>
    [OverloadResolutionPriority(-14)]
    public static MulticlassPlanSelection<FittedTextMulticlassClassificationPipeline<TModel>> SelectBest<TModel>(
        ValidationScores scores, IReadOnlyList<TextMulticlassClassificationPipeline<TModel>> plans,
        IReadOnlyList<string> documents, string[] targets, ValidationSplit split, FitOptions? options = null,
        CancellationToken cancellationToken = default)
        where TModel : ISparseMulticlassClassificationModel
        => Candidates(plans, documents, targets, new Scoring(scores, classifier: true, severalClasses: true),
            cancellationToken).SelectClasses(split, options);

    /// <summary>Compares text classifiers for several declared classes from typed settings and refits the winner on all
    /// documents.</summary>
    /// <remarks>Every plan must have the same classes in the same order. Each fit learns its own vocabulary. The first
    /// candidate wins a tie. Keep some documents out of the search for a separate estimate of test performance.</remarks>
    /// <typeparam name="TSettings">Type of the settings for one candidate.</typeparam>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="scores">Measures to report. Only the primary one selects the plan. Use
    /// <see cref="WeightUse.ScoreOnly"/> for weights.</param>
    /// <param name="space">Grid or sampler supplying the settings in candidate order.</param>
    /// <param name="plan">Builds a fresh plan from one setting. Use only the setting and fixed configuration.</param>
    /// <param name="documents">Original documents in source order. Inputs are borrowed for the run.</param>
    /// <param name="targets">One declared label per document, in source order.</param>
    /// <param name="split">Rule that assigns the same held-out documents to every candidate.</param>
    /// <param name="options">Seed and worker limit for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the run.</param>
    /// <returns>The drawn settings and the selection, including the winner refitted on all documents.</returns>
    /// <exception cref="ArgumentException">The inputs, scores or split rules are invalid for these plans.</exception>
    /// <exception cref="NotSupportedException">The request includes fitting weights.</exception>
    /// <exception cref="InvalidOperationException">Drawing settings, building a plan, fitting or scoring
    /// failed.</exception>
    [OverloadResolutionPriority(-14)]
    public static SearchResult<TSettings, MulticlassPlanSelection<FittedTextMulticlassClassificationPipeline<TModel>>>
        SelectBest<TSettings, TModel>(ValidationScores scores, SearchSpace<TSettings> space,
        Func<TSettings, TextMulticlassClassificationPipeline<TModel>> plan, IReadOnlyList<string> documents,
        string[] targets, ValidationSplit split, FitOptions? options = null, CancellationToken cancellationToken = default)
        where TSettings : notnull
        where TModel : ISparseMulticlassClassificationModel
        => Search(new Scoring(scores, classifier: true, severalClasses: true), space, plan, options,
            (plans, scoring, run) => Candidates(plans, documents, targets, scoring, cancellationToken)
                .SelectClasses(split, run), cancellationToken);
#pragma warning restore RS0026

    private static PlanSearch<FittedTextMulticlassClassificationPipeline<TModel>> Candidates<TModel>(
        IReadOnlyList<TextMulticlassClassificationPipeline<TModel>> plans, IReadOnlyList<string> documents,
        string[] targets, Scoring scoring, CancellationToken cancellationToken)
        where TModel : ISparseMulticlassClassificationModel
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(targets);
        var candidates = CheckSelection(plans, scoring, targets.Length, RejectTextFitWeights, cancellationToken);
        var classes = SharedClasses(candidates, plan => plan.Classes, scoring);
        var (all, observed) = CheckClassDocuments(classes, documents, targets, scoring, cancellationToken);
        return new(scoring with { Classes = classes }, Array.ConvertAll(observed, position => (double)position), null,
            Array.ConvertAll(candidates, plan => FoldFitOf(plan, all, targets, cancellationToken)),
            (i, run) => candidates[i].Fit(all, targets, run, cancellationToken), cancellationToken);
    }

    // Checks all documents and labels before a split divides them, and returns the position of each document's class.
    private static (string[] Documents, int[] Observed) CheckClassDocuments(ClassLabels classes,
        IReadOnlyList<string> documents, string[] targets, Scoring scoring, CancellationToken cancellationToken)
    {
        TextPipeline.CheckCounts(documents.Count, targets.Length);
        var all = CopyDocuments(documents, cancellationToken);
        return (all, EncodeClassRows(classes, targets, scoring));
    }

    private static FoldFit<FittedTextMulticlassClassificationPipeline<TModel>> FoldFitOf<TModel>(
        TextMulticlassClassificationPipeline<TModel> plan, string[] documents, string[] targets,
        CancellationToken cancellationToken) where TModel : ISparseMulticlassClassificationModel
        => FoldFitOf(rows => Array.ConvertAll(rows, row => documents[row]),
            (rows, training, _, _, options) =>
                plan.Fit(training, MulticlassTargets.Select<string>(targets, rows), options, cancellationToken),
            (model, rows, probabilities) =>
            {
                model.PredictProbabilitiesInto(rows, probabilities);
                CheckProbabilities(probabilities, plan.Classes);
            },
            cancellationToken, outputs: plan.Classes.Count);
}
