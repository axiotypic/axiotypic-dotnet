// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Learning;

/// <summary>Starts a pipeline for sparse features, with a transformation fitted on each training partition.</summary>
public sealed class SparsePipeline
{
    private SparsePipeline(SparseScaler scaler) => Scaler = scaler;

    internal SparseScaler Scaler { get; }

    /// <summary>Configures the scaling step.</summary>
    public static SparsePipeline Start(SparseScaler transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new SparsePipeline(transform);
    }

    /// <summary>Uses the scaled features to fit the final estimator.</summary>
    public SparseRegressionPipeline<TModel> Then<TModel>(ISparseRegressor<TModel> regressor)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new SparseRegressionPipeline<TModel>(Scaler, regressor);
    }

    /// <summary>Reads one saved pipeline to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new pipeline gives exactly the predictions of the original. It cannot continue training. Use
    /// <see cref="SparseRidgeRegressionModel.Load"/> for a model that was saved without column scales,
    /// <see cref="LoadClassifier{TModel}"/> for a pipeline that ends in a classifier, and
    /// <see cref="Pipeline.Load{TModel}"/> for a dense pipeline.</remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="ISparseRegressionModel"/> to accept any of
    /// them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, holds a
    /// model of another type, or holds a model without column scales.</exception>
    public static FittedSparsePipeline<TModel> Load<TModel>(Stream source, SavedFileLimits? limits = null)
        where TModel : ISparseRegressionModel =>
        SparsePipelineFormat.LoadPipeline<TModel>(source, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved pipeline that ends in a classifier, and leaves the stream open.</summary>
    /// <remarks>
    /// It reads to the end of the stream. The new pipeline gives exactly the predictions of the original, with the same
    /// labels and threshold. It cannot continue training. Use <see cref="LogisticClassificationModel.Load"/> for a model
    /// that was saved without column scales, and <see cref="Pipeline.LoadClassifier{TModel}"/> for a dense pipeline.
    /// </remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="ISparseBinaryClassificationModel"/> to accept any
    /// of them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, holds a
    /// model of another type, or does not hold column scales and a classifier.</exception>
    public static FittedSparseClassificationPipeline<TModel> LoadClassifier<TModel>(Stream source,
        SavedFileLimits? limits = null) where TModel : ISparseBinaryClassificationModel =>
        BinaryClassifierFormat.LoadSparsePipeline<TModel>(source, limits ?? SavedFileLimits.Default);
}

/// <summary>Fits column scales and a regressor together on the same sparse training rows.</summary>
public sealed class SparseRegressionPipeline<TModel> : ISparseRegressor<FittedSparsePipeline<TModel>>
    where TModel : ISparseRegressionModel
{
    private readonly SparseScaler _scaler;
    private readonly ISparseRegressor<TModel> _regressor;

    internal SparseRegressionPipeline(SparseScaler scaler, ISparseRegressor<TModel> regressor)
    {
        _scaler = scaler;
        _regressor = regressor;
    }

    /// <summary>Learns the scales, then fits the regressor to the scaled rows. Inputs are borrowed.</summary>
    /// <exception cref="ArgumentException">There are no rows or no columns, the number of targets differs from the
    /// number of rows, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A column varies, but its scale is below the smallest normal double.</exception>
    public FittedSparsePipeline<TModel> Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        SparseData.ValidateTraining(features, targets);
        var scaler = _scaler.FitValidated(features);
        var scaled = scaler.TransformValidated(features);
        cancellationToken.ThrowIfCancellationRequested();
        var model = _regressor.Fit(scaled, targets, run, cancellationToken);
        return new FittedSparsePipeline<TModel>(scaler, model);
    }
}

/// <summary>Fitted column scales and the predictor trained on the scaled features.</summary>
public sealed class FittedSparsePipeline<TModel> : ISparseRegressionModel where TModel : ISparseRegressionModel
{
    internal FittedSparsePipeline(FittedSparseScaler scaler, TModel model)
    {
        Scaler = scaler;
        Model = model;
    }

    /// <summary>Scales learned on the training partition.</summary>
    public FittedSparseScaler Scaler { get; }

    /// <summary>The fitted predictor. Its coefficients refer to scaled features, and so does any error bound.</summary>
    public TModel Model { get; }

    /// <inheritdoc/>
    public int FeatureCount => Scaler.FeatureCount;

    /// <summary>Gets what a saved file of this pipeline keeps from the training rows.</summary>
    /// <remarks>It is <see cref="SavedTrainingData.None"/> for every model that can be saved. That does not make a file
    /// anonymous, because the scales and coefficients come from the rows.</remarks>
    /// <exception cref="NotSupportedException">The final model has no saved form.</exception>
    public SavedTrainingData TrainingData => SparsePipelineFormat.TrainingDataOf(Model);

    /// <summary>Writes this pipeline to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <param name="destination">Receives nothing if the pipeline cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The final model is not from this library or has no saved form, the
    /// steps have different numbers of features, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        SparsePipelineFormat.Save(destination, Scaler, Model, limits ?? SavedFileLimits.Default);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, or a
    /// value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public double[] Predict(SparseMatrix<double> features) => Model.Predict(Scaler.Transform(features));

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have another number of columns than the training data, the
    /// destination has the wrong length, or a value is not finite.</exception>
    /// <exception cref="OverflowException">A scaled value is outside the finite double range.</exception>
    public void PredictInto(SparseMatrix<double> features, Span<double> destination)
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        Model.PredictInto(Scaler.Transform(features), destination);
    }
}
