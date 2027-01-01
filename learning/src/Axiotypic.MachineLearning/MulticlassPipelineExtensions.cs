// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Ends a pipeline with a classifier for several classes.</summary>
/// <remarks>Open <c>Axiotypic.MachineLearning</c> in F# to bring the extension into scope.</remarks>
// F# must be able to tell this method from the one for two labels in ClassificationPipelineExtensions when a function passes
// on a classifier without a type. The separate class and the other parameter name make that possible.
public static class MulticlassPipelineExtensions
{
    /// <summary>Uses the transformed features to fit the final classifier for several declared classes.</summary>
    /// <remarks>If an F# function passes on a classifier, give the parameter its interface type. Without a type, F# infers a
    /// regressor or a classifier for two labels.</remarks>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="pipeline">The plan for transforming the training and prediction rows.</param>
    /// <param name="multiclassClassifier">The classifier to fit after transforming the features. The pipeline has its
    /// classes, in the same order.</param>
    /// <exception cref="ArgumentNullException">The pipeline or classifier is null.</exception>
    public static MulticlassClassificationPipeline<TModel> Then<TModel>(this Pipeline pipeline,
        IMulticlassClassifier<TModel> multiclassClassifier) where TModel : IMulticlassClassificationModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(multiclassClassifier);
        return new MulticlassClassificationPipeline<TModel>(pipeline.Standardizer, multiclassClassifier);
    }
}
