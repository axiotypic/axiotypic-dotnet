// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Learning;

/// <summary>Starts a pipeline with a transformation fitted on each training partition.</summary>
public sealed class Pipeline
{
    private Pipeline(Standardizer standardizer) => Standardizer = standardizer;

    internal Standardizer Standardizer { get; }

    /// <summary>Configures the standardization step.</summary>
    public static Pipeline Start(Standardizer transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new Pipeline(transform);
    }

    /// <summary>Uses the transformed features to fit the final estimator.</summary>
    public RegressionPipeline<TModel> Then<TModel>(IRegressor<TModel> regressor) where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new RegressionPipeline<TModel>(Standardizer, regressor);
    }

    /// <summary>Reads one saved pipeline to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new pipeline gives exactly the predictions of the original. It cannot continue training. Use
    /// <see cref="LoadClassifier{TModel}"/> for a pipeline that ends in a classifier.</remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="IRegressionModel"/> to accept any of them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or
    /// holds a model of another type.</exception>
    public static FittedPipeline<TModel> Load<TModel>(Stream source, SavedFileLimits? limits = null)
        where TModel : IRegressionModel => PipelineFormat.Load<TModel>(source, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved pipeline that ends in a classifier, and leaves the stream open.</summary>
    /// <remarks>
    /// It reads to the end of the stream. The new pipeline gives exactly the predictions of the original, with the same
    /// labels and threshold. It cannot continue training. Use <see cref="SparsePipeline.LoadClassifier{TModel}"/> for a
    /// pipeline with column scales, and <see cref="LogisticClassificationModel.Load"/> for a model that was saved alone.
    /// </remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="IBinaryClassificationModel"/> to accept any of
    /// them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, holds a
    /// model of another type, or does not hold a standardizer and a classifier.</exception>
    public static FittedClassificationPipeline<TModel> LoadClassifier<TModel>(Stream source, SavedFileLimits? limits = null)
        where TModel : IBinaryClassificationModel =>
        BinaryClassifierFormat.LoadPipeline<TModel>(source, limits ?? SavedFileLimits.Default);
}

/// <summary>Fits standardization and a regressor together on the same training rows.</summary>
public sealed class RegressionPipeline<TModel> : Regressor<FittedPipeline<TModel>> where TModel : IRegressionModel
{
    private readonly Standardizer _standardizer;
    private readonly IRegressor<TModel> _regressor;

    internal RegressionPipeline(Standardizer standardizer, IRegressor<TModel> regressor)
    {
        _standardizer = standardizer;
        _regressor = regressor;
    }

    /// <inheritdoc/>
    protected override FittedPipeline<TModel> FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
    {
        var (transform, data) = Standardize(features, [], cancellationToken);
        var model = _regressor is Regressor<TModel> estimator
            ? estimator.FitSpan(data.AsReadOnlyTensorSpan(features.Lengths), targets, options, cancellationToken)
            : _regressor.Fit(Tensor.Create(data, features.Lengths), targets.ToArray(), options, cancellationToken);
        return new FittedPipeline<TModel>(transform, model);
    }

    internal override object Last => _regressor is Regressor<TModel> estimator ? estimator.Last : _regressor;

    /// <summary>Whether the final regressor can use row weights. Standardization always can.</summary>
    public override bool AcceptsWeights => _regressor is IWeightedRegressor<TModel> { AcceptsWeights: true };

    /// <inheritdoc/>
    protected override FittedPipeline<TModel> FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
    {
        // The caller has checked AcceptsWeights.
        var (transform, data) = Standardize(features, weights, cancellationToken);
        var model = _regressor is Regressor<TModel> estimator
            ? estimator.FitWeightedSpan(data.AsReadOnlyTensorSpan(features.Lengths), targets, weights, options, cancellationToken)
            : ((IWeightedRegressor<TModel>)_regressor).FitWeighted(Tensor.Create(data, features.Lengths), targets.ToArray(),
                weights.ToArray(), options, cancellationToken);
        return new FittedPipeline<TModel>(transform, model);
    }

    private (FittedStandardizer Transform, double[] Data) Standardize(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> weights, CancellationToken cancellationToken)
    {
        var transform = _standardizer.FitValidated(features, weights);
        cancellationToken.ThrowIfCancellationRequested();
        var data = new double[checked((int)features.FlattenedLength)];
        transform.TransformValidated(features, data);
        return (transform, data);
    }
}

/// <summary>A fitted transformation and the predictor trained on its output.</summary>
public sealed class FittedPipeline<TModel> : RegressionModel where TModel : IRegressionModel
{
    internal FittedPipeline(FittedStandardizer standardizer, TModel model)
        : base(standardizer.FeatureCount)
    {
        Standardizer = standardizer;
        Model = model;
    }

    /// <summary>Location and scale learned on the training partition.</summary>
    public FittedStandardizer Standardizer { get; }

    /// <summary>The fitted predictor. Its coefficients refer to standardized features.</summary>
    public TModel Model { get; }

    /// <summary>Gets what a saved file of this pipeline keeps from the training rows.</summary>
    /// <remarks>A ridge model normally gives <see cref="SavedTrainingData.Derived"/>, because it keeps sums made from
    /// the rows, or exact results made from those sums. With few rows, these can reveal the rows. An ordinary least
    /// squares model gives <see cref="SavedTrainingData.None"/>, but its file can hold one training target exactly.</remarks>
    /// <exception cref="NotSupportedException">The final model has no saved form.</exception>
    public SavedTrainingData TrainingData => PipelineFormat.TrainingDataOf(Model);

    /// <summary>Writes this pipeline to a stream as one complete file for prediction, and leaves the stream open.</summary>
    /// <remarks>Other threads can predict meanwhile.</remarks>
    /// <param name="destination">Receives nothing if the pipeline cannot be saved.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="NotSupportedException">The final model is not from this library or has no saved form, the
    /// steps have different numbers of features, or the file exceeds a limit.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        PipelineFormat.Save(destination, Standardizer, Model, limits ?? SavedFileLimits.Default);

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        var length = checked(destination.Length * FeatureCount);
        var data = ArrayPool<double>.Shared.Rent(length);
        try
        {
            Standardizer.TransformValidated(features, data.AsSpan(0, length));
            Model.PredictInto(data.AsReadOnlyTensorSpan(features.Lengths), destination);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(data);
        }
    }
}
