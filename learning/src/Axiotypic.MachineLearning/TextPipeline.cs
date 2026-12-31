// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Starts a pipeline for regression or classification that learns a vocabulary from each training set.
/// </summary>
/// <example>
/// Fit a text regressor in F#. Only <c>pear</c> occurs in both training documents. The query <c>apple</c> therefore
/// has a count of zero. With a penalty of 1 the slope is 2/3 and the intercept is 2.
/// <code language="fsharp">
/// open System
/// open Axiotypic.MachineLearning
///
/// let plan =
///     TextPipeline.Start(Transforms.CountWords(minDocuments = 2))
///         .Then(Regressors.SparseRidge(penalty = 1.))
///
/// let model = plan.Fit([ "red pear"; "pear pear" ], ReadOnlySpan [| 2.; 4. |])
/// let estimates = model.Predict [| "apple"; "pear" |] // About [| 2.; 2.667 |]
/// </code>
/// </example>
public sealed class TextPipeline
{
    private readonly WordCounter _wordCounter;
    private readonly WordWeighter? _weighter;
    private readonly SparseScaler? _scaler;

    private TextPipeline(WordCounter wordCounter, WordWeighter? weighter = null, SparseScaler? scaler = null)
    {
        _wordCounter = wordCounter;
        _weighter = weighter;
        _scaler = scaler;
    }

    /// <summary>Configures the step that turns documents into word counts.</summary>
    /// <param name="transform">The word counter that learns the vocabulary from training documents.</param>
    public static TextPipeline Start(WordCounter transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new TextPipeline(transform);
    }

    /// <summary>Scales the columns of the counts.</summary>
    /// <param name="transform">The scaler that divides sparse columns by their training standard deviations.</param>
    /// <exception cref="InvalidOperationException">The pipeline already scales the counts or weights the
    /// words.</exception>
    public TextPipeline Then(SparseScaler transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        CheckCountsAreUnchanged();
        return new TextPipeline(_wordCounter, scaler: transform);
    }

    /// <summary>Uses the counts, or the weighted or scaled counts, to fit the final estimator.</summary>
    /// <typeparam name="TModel">Type of fitted regression model.</typeparam>
    /// <param name="regressor">The regressor to fit on the word counts after any weights or scales.</param>
    public TextRegressionPipeline<TModel> Then<TModel>(ISparseRegressor<TModel> regressor)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new TextRegressionPipeline<TModel>(this, regressor);
    }

    /// <summary>Reads one saved pipeline to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>
    /// The new pipeline predicts from exactly the same words and numbers as the original. The last digits of a
    /// prediction can still depend on the processor and the version of .NET, as they do without a file.
    /// <para>If <see cref="FittedWordCounter.UnicodeVersion"/> differs from
    /// <see cref="WordCounter.CurrentUnicodeVersion"/>, some characters can have other rules. The load fails if a saved
    /// word is not a word by the current rules. Otherwise it succeeds, and a document with such a character can have
    /// another prediction, so compare the two versions if it matters.</para>
    /// <para>The new pipeline cannot continue training. Use <see cref="LoadClassifier{TModel}"/> for a pipeline that
    /// ends in a classifier, and <see cref="SparsePipeline.Load{TModel}"/> for a pipeline that takes counts.</para>
    /// </remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="ISparseRegressionModel"/> to accept any of
    /// them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or holds
    /// a model of another type or a pipeline that does not take documents.</exception>
    public static FittedTextPipeline<TModel> Load<TModel>(Stream source, SavedFileLimits? limits = null)
        where TModel : ISparseRegressionModel =>
        SparsePipelineFormat.LoadTextPipeline<TModel>(source, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved pipeline that ends in a classifier, and leaves the stream open.</summary>
    /// <remarks>
    /// It reads to the end of the stream. The new pipeline predicts from exactly the same words and numbers as the
    /// original and has the same decision rule. The last digits of a probability can still depend on the processor,
    /// the version of .NET and the other documents in the call, as they do without a file. A probability at the
    /// threshold can then get the other label.
    /// <para>If <see cref="FittedWordCounter.UnicodeVersion"/> differs from
    /// <see cref="WordCounter.CurrentUnicodeVersion"/>, some characters can have other rules. The load fails if a saved
    /// word is not a word by the current rules. Otherwise it succeeds, and a document with such a character can have
    /// another prediction, so compare the two versions if it matters.</para>
    /// <para>The new pipeline cannot continue training. Use <see cref="LoadMulticlassClassifier{TModel}"/> for a
    /// classifier with several classes, and <see cref="SparsePipeline.LoadClassifier{TModel}"/> for one that takes
    /// counts.</para>
    /// </remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="ISparseBinaryClassificationModel"/> to accept any
    /// of them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or holds
    /// a model of another type or a pipeline that does not classify documents.</exception>
    public static FittedTextClassificationPipeline<TModel> LoadClassifier<TModel>(Stream source,
        SavedFileLimits? limits = null) where TModel : ISparseBinaryClassificationModel =>
        BinaryClassifierFormat.LoadTextPipeline<TModel>(source, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved pipeline that ends in a classifier for several declared classes, and leaves the stream
    /// open.</summary>
    /// <remarks>
    /// It reads to the end of the stream. The new pipeline has the same classes in the same order, and predicts from exactly
    /// the same words and numbers as the original. The last digits of a probability can still depend on the processor, the
    /// version of .NET and the other documents in the call, as they do without a file. The label can then change if two
    /// classes are equally likely, or almost.
    /// <para>If <see cref="FittedWordCounter.UnicodeVersion"/> differs from
    /// <see cref="WordCounter.CurrentUnicodeVersion"/>, some characters can have other rules. The load fails if a saved
    /// word is not a word by the current rules. Otherwise it succeeds, and a document with such a character can have
    /// another prediction, so compare the two versions if it matters.</para>
    /// <para>The new pipeline cannot continue training. Use <see cref="LoadClassifier{TModel}"/> for a classifier with two
    /// labels.</para>
    /// </remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="ISparseMulticlassClassificationModel"/> to accept
    /// any of them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or holds
    /// a model of another type or a pipeline that does not sort documents into several classes.</exception>
    public static FittedTextMulticlassClassificationPipeline<TModel> LoadMulticlassClassifier<TModel>(Stream source,
        SavedFileLimits? limits = null) where TModel : ISparseMulticlassClassificationModel =>
        MulticlassClassifierFormat.LoadTextPipeline<TModel>(source, limits ?? SavedFileLimits.Default);

    internal TextPipeline WithWeights(WordWeighter weighter)
    {
        CheckCountsAreUnchanged();
        return new TextPipeline(_wordCounter, weighter: weighter);
    }

    // At most one of the weighter and the scaler is not null.
    internal (FittedWordCounter Words, FittedWordWeighter? Weighter, FittedSparseScaler? Scaler,
        SparseMatrix<double> Features) FitFeatures(IReadOnlyList<string> documents, CancellationToken cancellationToken)
    {
        var (words, counts) = _wordCounter.FitAndCount(documents, cancellationToken);
        var weighter = _weighter?.FitValidated(counts);
        var scaler = _scaler?.FitValidated(counts);
        var features = Change(counts, weighter, scaler);
        cancellationToken.ThrowIfCancellationRequested();
        return (words, weighter, scaler, features);
    }

    /// <summary>Applies the fitted step between the words and the model, if there is one.</summary>
    internal static SparseMatrix<double> Change(SparseMatrix<double> counts, FittedWordWeighter? weighter,
        FittedSparseScaler? scaler) =>
        weighter?.TransformValidated(counts) ?? scaler?.TransformValidated(counts) ?? counts;

    internal static void CheckTraining(int documents, ReadOnlySpan<double> targets)
    {
        CheckCounts(documents, targets.Length);
        DenseData.CheckTargets(targets);
    }

    internal static void CheckCounts(int documents, int targets)
    {
        if (documents == 0)
        {
            throw new ArgumentException("Training requires at least one document.", nameof(documents));
        }

        if (documents != targets)
        {
            throw new ArgumentException("Supply one target per document.", nameof(targets));
        }
    }

    private void CheckCountsAreUnchanged()
    {
        if (_scaler is not null)
        {
            throw new InvalidOperationException("The pipeline already scales the counts.");
        }

        if (_weighter is not null)
        {
            throw new InvalidOperationException("The pipeline already weights the words.");
        }
    }
}
