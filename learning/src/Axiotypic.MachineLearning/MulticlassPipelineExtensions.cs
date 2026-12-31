// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Ends a text pipeline with a classifier for several classes.</summary>
/// <remarks>Open <c>Axiotypic.MachineLearning</c> in F# to bring the extension into scope.</remarks>
// F# must be able to tell this method from the one for two labels in ClassificationPipelineExtensions when a function passes
// on a classifier without a type. The separate class and the other parameter name make that possible.
public static class MulticlassPipelineExtensions
{
    /// <summary>Fits a classifier for several declared classes to word counts after any weights or scales.</summary>
    /// <remarks>If an F# function passes on a classifier, give the parameter its interface type. Without a type, F# infers a
    /// regressor or a classifier for two labels.</remarks>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="pipeline">The word counter and optional weights or scales to fit on each training set.</param>
    /// <param name="multiclassClassifier">The classifier to fit on the counts. The pipeline has its classes, in the same
    /// order.</param>
    /// <exception cref="ArgumentNullException">The pipeline or classifier is null.</exception>
    public static TextMulticlassClassificationPipeline<TModel> Then<TModel>(this TextPipeline pipeline,
        ISparseMulticlassClassifier<TModel> multiclassClassifier) where TModel : ISparseMulticlassClassificationModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(multiclassClassifier);
        return new TextMulticlassClassificationPipeline<TModel>(pipeline, multiclassClassifier);
    }
}
