// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>An estimator that can be fitted independently on each training partition.</summary>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public interface IRegressor<out TModel> where TModel : IRegressionModel
{
    /// <summary>Whether the plan and its fitted model accept NaN for a missing feature. The default is false.</summary>
    /// <remarks>Every step of a pipeline must accept NaN. Infinities and nonfinite targets are always invalid.</remarks>
    bool AcceptsMissingFeatures => false;

    /// <summary>Fits a fresh model from rows of features and one target per row. Inputs are borrowed.</summary>
    /// <param name="features">A nonempty matrix with one row per observation and one column per feature.</param>
    /// <param name="targets">One finite observed value per row, in input order.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Requests cancellation of the fit.</param>
    /// <returns>A fitted predictor for rows with the same features.</returns>
    /// <exception cref="ArgumentException">The data have the wrong shape, or a feature or target is not
    /// valid.</exception>
    TModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}

// A plan may carry a holdout with one label per original row. A fit in validation needs only the labels of its own rows.
internal interface IRowSubsetRegressor<out TModel> where TModel : IRegressionModel
{
    IRegressor<TModel> ForRows(int sourceCount, int[] rows);
}
