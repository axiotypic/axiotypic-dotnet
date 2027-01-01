// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Statistics.Bayesian.Samples.Launches;

/// <summary>The highest point of a log density, and how fast the density falls in each direction from there.</summary>
/// <remarks>
/// At the top, the second derivatives describe a normal distribution with the same curvature. Its main axes do not depend
/// on each other. This code is for an example with a few parameters. To fit a model, use
/// <see cref="Model.Sample(NutsOptions, IReadOnlyList{double[]}, CancellationToken)"/>.
/// </remarks>
public sealed class Peak
{
    private Peak(double[] position, double logDensity, double[][] axes, double logVolume) =>
        (Position, LogDensity, Axes, LogVolume) = (position, logDensity, axes, logVolume);

    public IReadOnlyList<double> Position { get; }

    public double LogDensity { get; }

    /// <summary>Gets one step along each main axis, as long as one standard deviation of the matching normal.</summary>
    public IReadOnlyList<IReadOnlyList<double>> Axes { get; }

    /// <summary>Gets the log volume of the box whose edges are those steps.</summary>
    internal double LogVolume { get; }

    /// <summary>Gets the log integral of the matching normal. This is the Laplace approximation of the total.</summary>
    public double LogLaplaceIntegral => LogDensity + (Position.Count / 2.0 * Math.Log(2 * Math.PI)) + LogVolume;

    /// <summary>Climbs from a starting point and measures the curvature at the top.</summary>
    /// <exception cref="InvalidOperationException">The search does not end on a peak.</exception>
    public static Peak Find(CompiledModel model, ReadOnlySpan<double> start)
    {
        ArgumentNullException.ThrowIfNull(model);
        var result = Lbfgs.Minimize(Loss, start, new LbfgsOptions { GradientTolerance = 1e-8 });
        if (!result.Converged)
        {
            throw new InvalidOperationException($"The search for the peak stopped early: {result.Status}.");
        }

        // Each column of second derivatives is the change in the slope over a small step on both sides.
        const double Step = 1e-5;
        var count = start.Length;
        var top = result.Point.ToArray();
        var curvature = new NumericMatrix<double>(count, count);
        var (above, below) = (new double[count], new double[count]);
        for (var j = 0; j < count; j++)
        {
            var point = (double[])top.Clone();
            point[j] = top[j] + Step;
            Loss(point, above);
            point[j] = top[j] - Step;
            Loss(point, below);
            for (var i = 0; i < count; i++)
            {
                curvature[i, j] = (above[i] - below[i]) / (2 * Step);
            }
        }

        var decomposition = SymmetricEigenDecomposition.Create<double>(curvature.AsTensorSpan(), Triangle.Lower);
        var smallest = decomposition.Eigenvalues[0];
        if (!(smallest > 1e-8 * Math.Max(1, decomposition.Eigenvalues[^1])))
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The density does not fall in every direction from this point. The smallest curvature is {smallest:G3}."));
        }

        var directions = decomposition.GetEigenvectors();
        var axes = new double[count][];
        var logVolume = 0.0;
        for (var k = 0; k < count; k++)
        {
            var width = 1 / Math.Sqrt(decomposition.Eigenvalues[k]);
            axes[k] = [.. Enumerable.Range(0, count).Select(i => directions[i, k] * width)];
            logVolume += Math.Log(width);
        }

        return new Peak(top, -result.Value, axes, logVolume);

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var value = model.Evaluate(point, gradient);
            for (var i = 0; i < gradient.Length; i++)
            {
                gradient[i] = -gradient[i];
            }

            return -value;
        }
    }
}
