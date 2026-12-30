// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Serialization;

namespace Axiotypic.MachineLearning;

/// <summary>Starts a pipeline for sparse features, with a transformation fitted on each training partition.</summary>
/// <example>
/// This F# example stores only the last entry of a column containing 0 and 4. The population standard deviation
/// is 2. Dividing by 2 leaves the zero in place and changes 4 to 2.
/// <code language="fsharp">
/// open System
/// open Axiotypic.MachineLearning
/// open Axiotypic.Numerics.LinearAlgebra
///
/// let x = SparseMatrix.FromCoordinates(2, 1, ReadOnlySpan [| 1 |], ReadOnlySpan [| 0 |], ReadOnlySpan [| 4. |])
/// let plan = SparsePipeline.Start(Transforms.ScaleSparse()).Then(Regressors.SparseRidge(1.))
/// let model = plan.Fit(x, ReadOnlySpan [| 1.; 3. |])
/// let scale = model.Scaler.Scales[0] // 2
/// </code>
/// </example>
public sealed class SparsePipeline
{
    private SparsePipeline(SparseScaler scaler) => Scaler = scaler;

    internal SparseScaler Scaler { get; }

    /// <summary>Configures the scaling step.</summary>
    /// <param name="transform">The scaler that divides sparse columns by their training standard deviations.</param>
    public static SparsePipeline Start(SparseScaler transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new SparsePipeline(transform);
    }

    /// <summary>Uses the scaled features to fit the final estimator.</summary>
    /// <typeparam name="TModel">Type of fitted regression model.</typeparam>
    /// <param name="regressor">The regressor to fit on the transformed training rows.</param>
    public SparseRegressionPipeline<TModel> Then<TModel>(ISparseRegressor<TModel> regressor)
        where TModel : ISparseRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new SparseRegressionPipeline<TModel>(Scaler, regressor);
    }

    /// <summary>Reads one saved pipeline to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new pipeline predicts from exactly the same numbers as the original. The last digits of a
    /// prediction can still depend on the processor and the version of .NET, as they do without a file. The new
    /// pipeline cannot continue training. Use <see cref="SparseRidgeRegressionModel.Load"/> for a model that was saved
    /// without column scales, <see cref="LoadClassifier{TModel}"/> for a pipeline that ends in a classifier, and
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
    /// It reads to the end of the stream. The new pipeline predicts from exactly the same numbers as the original and
    /// has the same decision rule. The last digits of a probability can still depend on the processor, the version of
    /// .NET and the other rows in the call, as they do without a file. A probability at the threshold can then get the
    /// other label.
    /// <para>The new pipeline cannot continue training. Use <see cref="LogisticClassificationModel.Load"/> for a model
    /// that was saved without column scales, and <see cref="Pipeline.LoadClassifier{TModel}"/> for a dense
    /// pipeline.</para>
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
