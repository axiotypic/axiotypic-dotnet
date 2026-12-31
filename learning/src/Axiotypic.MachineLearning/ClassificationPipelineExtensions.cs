// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Ends a pipeline with a classifier for two labels or for several classes.</summary>
/// <remarks>
/// Open <c>Axiotypic.MachineLearning</c> in F# to bring the classifier extensions into scope. When passing a
/// classifier through a helper, give the parameter its interface type so the compiler can distinguish it from
/// the regressor accepted by <see cref="Pipeline.Then{TModel}(IRegressor{TModel})"/>.
/// </remarks>
/// <example>
/// This F# helper adds standardization to a classifier. The baseline ignores the features and predicts the
/// positive fraction of the training labels. One row in four is positive, so the default cutoff of 0.5 gives 0.
/// <code language="fsharp">
/// open System
/// open System.Numerics.Tensors
/// open Axiotypic.MachineLearning
///
/// let standardize (classifier: IBinaryClassifier&lt;_&gt;) =
///     Pipeline.Start(Transforms.Standardize()).Then(classifier)
///
/// let x = Tensor.Create([| 5.; 6.; 7.; 8. |], ReadOnlySpan&lt;nativeint&gt;([| 4n; 1n |]))
/// let plan = standardize (Classifiers.PositiveShare())
/// let model = plan.Fit(x, [| 0.; 0.; 1.; 0. |])
/// let p = model.PredictProbabilities(x)[0] // 0.25
/// let label = model.PredictLabels(x)[0] // 0
/// </code>
/// </example>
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

    /// <summary>Uses the transformed features to fit the final classifier for several declared classes.</summary>
    /// <typeparam name="TModel">Type of fitted classifier.</typeparam>
    /// <param name="pipeline">The plan for transforming the training and prediction rows.</param>
    /// <param name="classifier">The classifier to fit after transforming the features. The pipeline has its classes, in
    /// the same order.</param>
    public static MulticlassClassificationPipeline<TModel> Then<TModel>(this Pipeline pipeline,
        IMulticlassClassifier<TModel> classifier) where TModel : IMulticlassClassificationModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(classifier);
        return new MulticlassClassificationPipeline<TModel>(pipeline.Standardizer, classifier);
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

    /// <summary>Fits a classifier for several declared classes to word counts after any weights or scales.</summary>
    /// <typeparam name="TModel">Type of the fitted sparse classifier.</typeparam>
    /// <param name="pipeline">The word counter and optional weights or scales to fit on each training set.</param>
    /// <param name="classifier">The classifier to fit on the counts. The pipeline has its classes, in the same
    /// order.</param>
    /// <exception cref="ArgumentNullException">The pipeline or classifier is null.</exception>
    public static TextMulticlassClassificationPipeline<TModel> Then<TModel>(this TextPipeline pipeline,
        ISparseMulticlassClassifier<TModel> classifier) where TModel : ISparseMulticlassClassificationModel
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(classifier);
        return new TextMulticlassClassificationPipeline<TModel>(pipeline, classifier);
    }
}
