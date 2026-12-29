// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>A regressor that can count some training rows for more or less than others.</summary>
/// <remarks>A row with weight 2 has the same effect on the fit as two copies of that row, and a row with weight 0 has
/// none.</remarks>
/// <typeparam name="TModel">Type of the fitted predictor.</typeparam>
public interface IWeightedRegressor<out TModel> : IRegressor<TModel> where TModel : IRegressionModel
{
    /// <summary>Whether this plan can use weights. The default is true.</summary>
    /// <remarks>A type that fits several steps needs every step to use them, so the answer can differ between two plans
    /// of one type.</remarks>
    bool AcceptsWeights => true;

    /// <summary>Fits a fresh model from rows of features, with one target and one weight per row. Inputs are borrowed.</summary>
    /// <param name="features">One row per observation.</param>
    /// <param name="targets">One target per row.</param>
    /// <param name="weights">One finite weight of 0 or more per row, with at least one above 0.</param>
    /// <param name="options">Settings for the run, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the fit.</param>
    /// <exception cref="NotSupportedException"><see cref="AcceptsWeights"/> is false.</exception>
    TModel FitWeighted(Tensor<double> features, double[] targets, double[] weights, FitOptions? options = null,
        CancellationToken cancellationToken = default);
}
