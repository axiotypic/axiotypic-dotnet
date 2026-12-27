// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Learning;

/// <summary>Starts a regression pipeline for documents, with a list of words learned on each training partition.
/// </summary>
public sealed class TextPipeline
{
    private readonly WordCounter _wordCounter;
    private readonly SparseScaler? _scaler;

    private TextPipeline(WordCounter wordCounter, SparseScaler? scaler)
    {
        _wordCounter = wordCounter;
        _scaler = scaler;
    }

    /// <summary>Configures the step that turns documents into word counts.</summary>
    public static TextPipeline Start(WordCounter transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new TextPipeline(transform, null);
    }

    /// <summary>Scales the columns of the counts.</summary>
    /// <exception cref="InvalidOperationException">The pipeline already scales the counts.</exception>
    public TextPipeline Then(SparseScaler transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return _scaler is null
            ? new TextPipeline(_wordCounter, transform)
            : throw new InvalidOperationException("The pipeline already scales the counts.");
    }

    /// <summary>Uses the counts, or the scaled counts, to fit the final estimator.</summary>
    public TextRegressionPipeline<TModel> Then<TModel>(ISparseRegressor<TModel> regressor)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new TextRegressionPipeline<TModel>(_wordCounter, _scaler, regressor);
    }

    /// <summary>Reads one saved pipeline to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>
    /// The new pipeline gives exactly the predictions of the original, if <see cref="FittedWordCounter.UnicodeVersion"/>
    /// is equal to <see cref="WordCounter.CurrentUnicodeVersion"/>. Another version can have other rules for some
    /// characters. A document with one of them can then have other words and another prediction. The load accepts that, so
    /// compare the two versions if it matters. The new pipeline cannot continue training. Use
    /// <see cref="SparsePipeline.Load{TModel}"/> for a pipeline that takes counts.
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
}

/// <summary>Fits a list of words, any column scales and a regressor together on the same training documents.</summary>
public sealed class TextRegressionPipeline<TModel> where TModel : ISparseRegressionModel
{
    private readonly WordCounter _wordCounter;
    private readonly SparseScaler? _scaler;
    private readonly ISparseRegressor<TModel> _regressor;

    internal TextRegressionPipeline(WordCounter wordCounter, SparseScaler? scaler, ISparseRegressor<TModel> regressor)
    {
        _wordCounter = wordCounter;
        _scaler = scaler;
        _regressor = regressor;
    }

    /// <summary>Learns the words, then any scales, and fits the regressor to the counts. Inputs are borrowed.</summary>
    /// <param name="documents">The training documents. An empty one is allowed.</param>
    /// <param name="targets">One target per document.</param>
    /// <param name="options">Settings of the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the fit.</param>
    /// <exception cref="ArgumentException">There are no documents, one of them is null, no word occurs in enough of them,
    /// the number of targets differs from the number of documents, or a target is not finite.</exception>
    public FittedTextPipeline<TModel> Fit(IReadOnlyList<string> documents, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        CheckTraining(documents.Count, targets);
        var (words, features) = _wordCounter.FitAndCount(documents, cancellationToken);
        var scaler = _scaler?.FitValidated(features);
        if (scaler is not null)
        {
            features = scaler.TransformValidated(features);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var model = _regressor.Fit(features, targets, run, cancellationToken);
        return new FittedTextPipeline<TModel>(words, scaler, model);
    }

    internal static void CheckTraining(int documents, ReadOnlySpan<double> targets)
    {
        if (documents == 0)
        {
            throw new ArgumentException("Training requires at least one document.", nameof(documents));
        }

        if (documents != targets.Length)
        {
            throw new ArgumentException("Supply one target per document.", nameof(targets));
        }

        DenseData.CheckTargets(targets);
    }
}

/// <summary>A fitted list of words, any column scales, and the predictor trained on the counts.</summary>
public sealed class FittedTextPipeline<TModel> where TModel : ISparseRegressionModel
{
    internal FittedTextPipeline(FittedWordCounter wordCounter, FittedSparseScaler? scaler, TModel model)
    {
        WordCounter = wordCounter;
        Scaler = scaler;
        Model = model;
    }

    /// <summary>The words learned on the training partition, one for each feature of the model.</summary>
    public FittedWordCounter WordCounter { get; }

    /// <summary>Scales learned on the training partition, or null if the pipeline does not scale the counts.</summary>
    public FittedSparseScaler? Scaler { get; }

    /// <summary>The fitted predictor. Its coefficients refer to the counts, after any scaling.</summary>
    public TModel Model { get; }

    /// <summary>Gets what a saved file of this pipeline keeps from the training documents.</summary>
    /// <remarks>It is <see cref="SavedTrainingData.None"/> for every model that can be saved, because the file holds no
    /// document. That does not make a file anonymous. It holds the words, which can include names.</remarks>
    /// <exception cref="NotSupportedException">The final model has no saved form.</exception>
    public SavedTrainingData TrainingData => SparsePipelineFormat.TrainingDataOf(Model);

    /// <summary>Writes this pipeline to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>The file holds every word of the list as readable text.</remarks>
    /// <param name="destination">Receives nothing if the pipeline cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults. The words count toward
    /// <see cref="SavedFileLimits.MaxManifestBytes"/>.</param>
    /// <exception cref="NotSupportedException">The final model is not from this library or has no saved form, the
    /// steps have different numbers of features, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        SparsePipelineFormat.Save(destination, Scaler, Model, limits ?? SavedFileLimits.Default, WordCounter);

    /// <summary>Returns one prediction per document, in input order.</summary>
    /// <remarks>Words that the training documents did not contain have no effect.</remarks>
    /// <exception cref="ArgumentException">A document is null.</exception>
    /// <exception cref="OverflowException">A scaled count or a prediction is outside the finite double range.</exception>
    public double[] Predict(IReadOnlyList<string> documents) => Model.Predict(Count(documents));

    /// <summary>Writes one prediction per document to a destination of exactly that length.</summary>
    /// <remarks>Words that the training documents did not contain have no effect.</remarks>
    /// <exception cref="ArgumentException">A document is null, or the destination has the wrong length.</exception>
    /// <exception cref="OverflowException">A scaled count or a prediction is outside the finite double range.</exception>
    public void PredictInto(IReadOnlyList<string> documents, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(documents);
        if (documents.Count != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per document.", nameof(destination));
        }

        Model.PredictInto(Count(documents), destination);
    }

    private SparseMatrix<double> Count(IReadOnlyList<string> documents)
    {
        var counts = WordCounter.Transform(documents);
        return Scaler is null ? counts : Scaler.TransformValidated(counts);
    }
}
