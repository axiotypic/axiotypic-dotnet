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

    /// <summary>Fits a binary classifier to word counts after any scaling.</summary>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="pipeline">The word counter and optional column scaler to fit on each training set.</param>
    /// <param name="classifier">The classifier that defines the positive label and decision threshold.</param>
    /// <exception cref="ArgumentNullException">The pipeline or classifier is null.</exception>
    public static TextClassificationPipeline<TModel> Then<TModel>(this TextPipeline pipeline,
        ISparseBinaryClassifier<TModel> classifier) where TModel : ISparseBinaryClassificationModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(classifier);
        return new TextClassificationPipeline<TModel>(pipeline, classifier);
    }
}
