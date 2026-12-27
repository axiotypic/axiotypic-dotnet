// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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
    /// <remarks>The new pipeline gives exactly the predictions of the original. It cannot continue training.</remarks>
    /// <typeparam name="TModel">The type of the final model, or <see cref="IRegressionModel"/> to accept any of them.</typeparam>
    /// <param name="source">The stream, at the start of the file. It does not need to seek.</param>
    /// <param name="limits">The limits that the file must meet, or null for the defaults.</param>
    /// <exception cref="FormatException">The file is damaged, has an unknown version or step, exceeds a limit, or
    /// holds a model of another type.</exception>
    public static FittedPipeline<TModel> Load<TModel>(Stream source, SavedFileLimits? limits = null)
        where TModel : IRegressionModel => PipelineFormat.Load<TModel>(source, limits ?? SavedFileLimits.Default);
}
