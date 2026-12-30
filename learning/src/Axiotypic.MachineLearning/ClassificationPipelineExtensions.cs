// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Ends a pipeline with a classifier for two labels.</summary>
/// <remarks>
/// These are extension methods, and <see cref="Pipeline.Then{TModel}(IRegressor{TModel})"/> is not, for the sake of F#.
/// With two ordinary overloads, F# 11 no longer compiles a function that passes on a regressor of no stated type.
/// </remarks>
public static class ClassificationPipelineExtensions
{
    /// <summary>Uses the transformed features to fit the final classifier.</summary>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="pipeline">The plan for transforming the training and prediction rows.</param>
    /// <param name="classifier">The classifier to fit after transforming the features.</param>
    public static ClassificationPipeline<TModel> Then<TModel>(this Pipeline pipeline, IBinaryClassifier<TModel> classifier)
        where TModel : IBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(classifier);
        return new ClassificationPipeline<TModel>(pipeline.Standardizer, classifier);
    }

    /// <summary>Uses the scaled features to fit the final classifier.</summary>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="pipeline">The plan for transforming the training and prediction rows.</param>
    /// <param name="classifier">The classifier to fit after transforming the features.</param>
    public static SparseClassificationPipeline<TModel> Then<TModel>(this SparsePipeline pipeline,
        ISparseBinaryClassifier<TModel> classifier) where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(classifier);
        return new SparseClassificationPipeline<TModel>(pipeline.Scaler, classifier);
    }
}
