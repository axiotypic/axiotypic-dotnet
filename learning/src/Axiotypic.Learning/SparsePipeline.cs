// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Learning;

/// <summary>Starts a regression pipeline for sparse features, with a transformation fitted on each training partition.
/// </summary>
public sealed class SparsePipeline
{
    private readonly SparseScaler _scaler;

    private SparsePipeline(SparseScaler scaler) => _scaler = scaler;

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
        return new SparseRegressionPipeline<TModel>(_scaler, regressor);
    }

    /// <summary>Reads one saved pipeline to the end of a stream, and leaves the stream open.</summary>
    /// <remarks>The new pipeline gives exactly the predictions of the original. It cannot continue training. Use
    /// <see cref="SparseRidgeRegressionModel.Load"/> for a model that was saved without column scales, and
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
}
