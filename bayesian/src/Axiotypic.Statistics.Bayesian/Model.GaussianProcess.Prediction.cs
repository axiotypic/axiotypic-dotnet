// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Conditions a named marginal Gaussian process at each joint parameter draw.</summary>
    /// <remarks>
    /// <para>
    /// Each parameter draw gives a conditional mean and variance. If these means differ
    /// across draws, the total predictive variance includes both the average conditional
    /// variance and the variance of the conditional means.
    /// </para>
    /// Returns mean, latentVariance and observationVariance in query order. Supply a seed
    /// to include one joint latent curve and its noisy observations as latent and observed. Supply
    /// the mean at the query inputs when the training mean is a vector. For updated or resampled
    /// draws, keep the fitted model's density unchanged and retain its parameters.</remarks>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the original in-memory fit belongs to a different density.
    /// </exception>
    public Predictions PredictGaussianProcess(string name, ParameterDraws source, ReadOnlySpan<double> query,
        Expr? queryMean = null, ulong? seed = null, CancellationToken cancellationToken = default)
    {
        if (queryMean?.Owner is { } owner && owner != _owner)
        {
            throw new ArgumentException("Use a query mean from this model.", nameof(queryMean));
        }

        return Compile().PredictGaussianProcess(name, source, query, queryMean, seed, cancellationToken);
    }
}
