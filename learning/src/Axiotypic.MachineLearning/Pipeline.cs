// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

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
