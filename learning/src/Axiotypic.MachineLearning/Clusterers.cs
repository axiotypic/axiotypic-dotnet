// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

/// <summary>Creates plans for dividing rows into clusters without known labels.</summary>
/// <remarks>Rows in one cluster are close together. The units of a feature affect which rows are close, so consider
/// <see cref="Transforms.Standardize"/> if the features have different units.</remarks>
/// <example>
/// The first two rows form one cluster and the last two the other. Their means are 1 and 9. Each of the four rows is 1
/// away from its mean, so the sum of squared distances is 4.
/// <code>
/// using Axiotypic.MachineLearning;
/// using System.Numerics.Tensors;
///
/// var rows = Tensor.Create(new double[] { 0, 2, 8, 10 }, [4, 1]);
/// var model = Clusterers.KMeans(clusters: 2).Fit(rows, new FitOptions { Seed = 42 });
/// double sum = model.SumOfSquaredDistances; // 4
///
/// var next = Tensor.Create(new double[] { 3, 7, -5 }, [3, 1]);
/// int[] assigned = model.Assign(next); // The first and last rows get the same number.
/// </code>
/// </example>
public static class Clusterers
{
    /// <summary>Finds clusters with a small sum of squared distances from the rows to the centers of their
    /// clusters.</summary>
    /// <remarks>
    /// <para>
    /// The fit chooses rows at random as the first centers. It then repeats two steps: assign each row to its closest
    /// center, and move each center to the mean of its rows. The result can depend on the first centers, so the fit
    /// starts several times and keeps the smallest sum.
    /// </para>
    /// <para>
    /// The choice of first centers is k-means++. It takes the first one uniformly from the rows. It takes each later one
    /// with a probability in proportion to the squared distance from a row to its closest center so far.
    /// </para>
    /// </remarks>
    /// <param name="clusters">Number of clusters, from 1 to the number of different training rows.</param>
    /// <param name="starts">Number of times to start from other first centers. More starts take longer. With the same
    /// seed, they never give a larger sum.</param>
    /// <param name="tolerance">A start ends when an iteration lowers the sum by no more than this share of it. It must be
    /// at least 0 and less than 1. With 0, a start goes on until the clusters stay the same or rounding hides any further
    /// gain.</param>
    /// <param name="maxIterations">Largest number of iterations for one start. The fit leaves out a start that needs more,
    /// and throws an exception if none is left.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number of clusters, starts or iterations is not positive, or the
    /// tolerance is outside its range.</exception>
    public static KMeansClusterer KMeans(int clusters, int starts = 10, double tolerance = 1e-5,
        int maxIterations = 1000)
        => new(clusters, starts, tolerance, maxIterations);

    /// <summary>Improves the centers that you supply in the same way as <see cref="KMeans"/>, from one start.</summary>
    /// <remarks>The fit makes no random choices, and cluster <c>i</c> starts from row <c>i</c> of the centers. If no
    /// training row is closest to a center, the center moves to the training row farthest from its own center. The method
    /// has its own name because F# cannot choose between two overloads for a parameter without a type.</remarks>
    /// <param name="initialCenters">One row per cluster, with the columns of the features. The plan keeps a copy.</param>
    /// <param name="tolerance">The fit ends when an iteration lowers the sum of squared distances by no more than this
    /// share of it. It must be at least 0 and less than 1.</param>
    /// <param name="maxIterations">Largest number of iterations. A fit that needs more throws an exception.</param>
    /// <exception cref="ArgumentException">There are no centers or no columns, or a value is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is outside its range, or the number of iterations is
    /// not positive.</exception>
    public static KMeansClusterer KMeansFrom(Tensor<double> initialCenters, double tolerance = 1e-5, int maxIterations = 1000)
    {
        ArgumentNullException.ThrowIfNull(initialCenters);
        return new KMeansClusterer(initialCenters, tolerance, maxIterations);
    }
}
