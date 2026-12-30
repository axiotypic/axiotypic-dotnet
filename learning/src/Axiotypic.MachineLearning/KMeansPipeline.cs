// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Fits principal components and k-means together on the same training rows.</summary>
/// <remarks>Create one with <see cref="ProjectionPipeline"/>. The distances between rows and centers are those between their
/// components, so what the projection drops cannot affect the clusters.</remarks>
public sealed class KMeansPipeline
{
    private readonly PrincipalComponents _components;
    private readonly KMeansClusterer _clusterer;

    internal KMeansPipeline(PrincipalComponents components, KMeansClusterer clusterer)
    {
        _components = components;
        _clusterer = clusterer;
    }

    /// <summary>Learns the means and the axes, projects the training rows, and finds the centers of their
    /// clusters.</summary>
    /// <remarks>The seed in the options decides the first centers. The number of workers does not change the
    /// result.</remarks>
    /// <param name="features">A matrix with one row per observation and one column per feature.</param>
    /// <param name="options">Seed and worker limit for the fit, or null for the defaults.</param>
    /// <param name="cancellationToken">Stops the fit, but not during the decomposition that finds the axes.</param>
    /// <returns>The projection and the centers, which can assign new rows to clusters.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, a value is not finite, or there are fewer
    /// different projected rows than clusters.</exception>
    /// <exception cref="InvalidOperationException">The rows do not determine all the axes, the decomposition did not
    /// converge, or no start of k-means ended within the largest number of iterations.</exception>
    /// <exception cref="OverflowException">A centered value, a variance or the sum of squared distances is outside the
    /// range that <see cref="PrincipalComponents.Fit"/> or <see cref="KMeansClusterer.Fit"/> accepts.</exception>
    public FittedKMeansPipeline Fit(Tensor<double> features, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        return FitSpan(features.AsReadOnlyTensorSpan(), options, cancellationToken);
    }

    /// <summary>Fits both steps to a borrowed, possibly strided matrix.</summary>
    /// <inheritdoc cref="Fit"/>
    public FittedKMeansPipeline FitSpan(in ReadOnlyTensorSpan<double> features, FitOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        var components = _components.FitSpan(features, cancellationToken);

        // Project the training rows in the same way as new ones, so that a row gets the same cluster in both roles.
        var rows = (int)features.Lengths[0];
        var projected = new double[checked(rows * components.ComponentCount)];
        components.TransformValidated(features, projected, cancellationToken: cancellationToken);
        var model = _clusterer.Fit(Tensor.Create(projected, [rows, components.ComponentCount]), run, cancellationToken);
        return new FittedKMeansPipeline(components, model);
    }
}
