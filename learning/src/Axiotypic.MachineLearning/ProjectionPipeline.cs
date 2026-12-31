// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Builds a plan that replaces the columns with principal components before it looks for clusters.</summary>
/// <remarks>One call fits both steps to the same training rows. Leave out the rows that you want to test on, because the
/// means, the axes and the centers all depend on the rows of the fit.</remarks>
/// <example>
/// The four rows lie on a line, so one component keeps everything. The first two rows form one cluster and the last two the
/// other.
/// <code>
/// using Axiotypic.MachineLearning;
/// using System.Numerics.Tensors;
///
/// var plan = ProjectionPipeline.Start(Transforms.PrincipalComponents(count: 1)).Then(Clusterers.KMeans(clusters: 2));
/// var rows = Tensor.Create(new double[] { 0, 0, 2, 2, 8, 8, 10, 10 }, [4, 2]);
/// var fitted = plan.Fit(rows, new FitOptions { Seed = 42 });
/// var next = Tensor.Create(new double[] { 1, 3, 9, 7, 3, 1 }, [3, 2]);
/// int[] assigned = fitted.Assign(next); // The first and last rows get the same number.
/// </code>
/// </example>
public sealed class ProjectionPipeline
{
    private readonly PrincipalComponents _components;

    private ProjectionPipeline(PrincipalComponents components) => _components = components;

    /// <summary>Configures the projection step.</summary>
    /// <param name="transform">The plan that learns the column means and the axes.</param>
    public static ProjectionPipeline Start(PrincipalComponents transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        return new ProjectionPipeline(transform);
    }

    /// <summary>Looks for clusters in the projected rows.</summary>
    /// <param name="clusterer">The plan for the clusters. First centers from <see cref="Clusterers.KMeansFrom"/> need one
    /// column per component, not per feature.</param>
    /// <exception cref="ArgumentException">The first centers have another number of columns than there are
    /// components.</exception>
    public KMeansPipeline Then(KMeansClusterer clusterer)
    {
        ArgumentNullException.ThrowIfNull(clusterer);
        return clusterer.InitialColumns is { } columns && columns != _components.ComponentCount
            ? throw new ArgumentException($"The initial centers have {columns} columns. Supply {_components.ComponentCount}, " +
                "one per component.", nameof(clusterer))
            : new KMeansPipeline(_components, clusterer);
    }
}
