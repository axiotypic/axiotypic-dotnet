// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Starts a pipeline for regression or classification that learns a vocabulary from each training set.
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
    /// <param name="transform">The word counter that learns the vocabulary from training documents.</param>
    public static TextPipeline Start(WordCounter transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new TextPipeline(transform, null);
    }

    /// <summary>Scales the columns of the counts.</summary>
    /// <param name="transform">The scaler that divides sparse columns by their training standard deviations.</param>
    /// <exception cref="InvalidOperationException">The pipeline already scales the counts.</exception>
    public TextPipeline Then(SparseScaler transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return _scaler is null
            ? new TextPipeline(_wordCounter, transform)
            : throw new InvalidOperationException("The pipeline already scales the counts.");
    }

    /// <summary>Uses the counts, or the scaled counts, to fit the final estimator.</summary>
    /// <typeparam name="TModel">Type of fitted regression model.</typeparam>
    /// <param name="regressor">The regressor to fit on the word counts after any scaling.</param>
    public TextRegressionPipeline<TModel> Then<TModel>(ISparseRegressor<TModel> regressor)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new TextRegressionPipeline<TModel>(this, regressor);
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

    internal (FittedWordCounter Words, FittedSparseScaler? Scaler, SparseMatrix<double> Features) FitFeatures(
        IReadOnlyList<string> documents, CancellationToken cancellationToken)
    {
        var (words, features) = _wordCounter.FitAndCount(documents, cancellationToken);
        var scaler = _scaler?.FitValidated(features);
        if (scaler is not null)
        {
            features = scaler.TransformValidated(features);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return (words, scaler, features);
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
