// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Builds a plan that standardizes dense features before fitting a regressor or classifier.</summary>
/// <remarks>Pass the whole plan to validation. Each fold learns its own means and scales from its training rows. At
/// prediction time supply the original feature units to the fitted pipeline. It applies the learned transformation
/// before calling the model.</remarks>
/// <example>
/// <code>
/// using Axiotypic.MachineLearning;
/// using System.Numerics.Tensors;
///
/// var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 3));
/// var x = Tensor.Create(new double[] { -1, 0, 1 }, [3, 1]);
/// var fitted = plan.Fit(x, [1, 4, 4]);
/// var next = Tensor.Create(new double[] { 2 }, [1, 1]);
/// double prediction = fitted.Predict(next)[0]; // 4.5
/// </code>
/// In F#, the shape has one length per dimension. Here each observation has one feature, so the second length
/// is always 1. The fitted pipeline takes the query in the original units.
/// <code language="fsharp">
/// open System
/// open System.Numerics.Tensors
/// open Axiotypic.MachineLearning
///
/// let column (values: float[]) =
///     Tensor.Create(values, ReadOnlySpan&lt;nativeint&gt;([| nativeint values.Length; 1n |]))
///
/// let plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty = 3.))
/// let model = plan.Fit(column [| -1.; 0.; 1. |], [| 1.; 4.; 4. |])
/// let predictions = model.Predict(column [| 0.; 2. |]) // [| 3.; 4.5 |]
/// </code>
/// </example>
public sealed class Pipeline
{
    private Pipeline(Standardizer standardizer) => Standardizer = standardizer;

    internal Standardizer Standardizer { get; }

    /// <summary>Configures the standardization step.</summary>
    /// <param name="transform">The standardizer that learns training means and scales.</param>
    public static Pipeline Start(Standardizer transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new Pipeline(transform);
    }

    /// <summary>Uses the transformed features to fit the final estimator.</summary>
    /// <typeparam name="TModel">Type of fitted regression model.</typeparam>
    /// <param name="regressor">The regressor to fit on the transformed training rows.</param>
    public RegressionPipeline<TModel> Then<TModel>(IRegressor<TModel> regressor) where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new RegressionPipeline<TModel>(Standardizer, regressor);
    }

    /// <summary>Reads one saved pipeline to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new pipeline predicts from exactly the same numbers as the original. The last digits of a
    /// prediction can still depend on the processor and the version of .NET, as they do without a file. The new
    /// pipeline cannot continue training. Use <see cref="LoadClassifier{TModel}"/> for a pipeline that ends in a
    /// classifier for two labels, and <see cref="LoadMulticlassClassifier{TModel}"/> for one that ends in a classifier
    /// for several classes.</remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="IRegressionModel"/> to accept any of them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or
    /// holds a model of another type.</exception>
    public static FittedPipeline<TModel> Load<TModel>(Stream source, SavedFileLimits? limits = null)
        where TModel : IRegressionModel => PipelineFormat.Load<TModel>(source, limits ?? SavedFileLimits.Default);

    /// <summary>Reads one saved pipeline that ends in a classifier, and leaves the stream open.</summary>
    /// <remarks>
    /// It reads to the end of the stream. The new pipeline predicts from exactly the same numbers as the original and
    /// has the same decision rule. The last digits of a probability can still depend on the processor, the version of
    /// .NET and the other rows in the call, as they do without a file. A probability at the threshold can then get the
    /// other label.
    /// <para>The new pipeline cannot continue training. Use <see cref="SparsePipeline.LoadClassifier{TModel}"/> for a
    /// pipeline with column scales, and <see cref="LogisticClassificationModel.Load"/> for a model that was saved
    /// alone.</para>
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

    /// <summary>Reads one saved pipeline that ends in a classifier for several declared classes, and leaves the stream
    /// open.</summary>
    /// <remarks>
    /// It reads to the end of the stream. The new pipeline has the same classes in the same order, and predicts from
    /// exactly the same numbers as the original. The last digits of a probability can still depend on the processor, the
    /// version of .NET and the other rows in the call, as they do without a file. The label can then change if two classes
    /// are equally likely, or almost.
    /// <para>The new pipeline cannot continue training. Use <see cref="MultinomialLogisticClassificationModel.Load"/> for
    /// a model that was saved alone.</para>
    /// </remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="IMulticlassClassificationModel"/> to accept any
    /// of them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, repeats a label, exceeds a
    /// limit, holds a model of another type, or does not hold a standardizer and a classifier.</exception>
    public static FittedMulticlassClassificationPipeline<TModel> LoadMulticlassClassifier<TModel>(Stream source,
        SavedFileLimits? limits = null) where TModel : IMulticlassClassificationModel =>
        MulticlassClassifierFormat.LoadPipeline<TModel>(source, limits ?? SavedFileLimits.Default);
}
