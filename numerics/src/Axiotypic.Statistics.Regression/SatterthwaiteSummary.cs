// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Regression;

/// <summary>The matrices that give the degrees of freedom of any population contrast. None grows with the rows or groups.</summary>
/// <remarks>
/// <see cref="SatterthwaiteInference"/> describes the calculation. With p coefficients and s variance parameters:
/// Root is the p by p factor U with U'U = X'V^-1 X at a residual variance of one. Products holds s matrices Q'E_i Q of
/// the orthonormal basis, p by p. Scales has one entry for each parameter and one for the residual variance.
/// Information is the observed information divided by the scales of its row and column.
/// </remarks>
internal sealed class SatterthwaiteSummary
{
    private const string NotEstimable = "The contrast variance uncertainty is not estimable.";

    private readonly CholeskyFactorization _factor;

    /// <exception cref="NumericsArgumentException">The information is not positive definite.</exception>
    internal SatterthwaiteSummary(int rank, ReadOnlyMemory<double> root, ReadOnlyMemory<double> products,
        ReadOnlyMemory<double> scales, ReadOnlyMemory<double> information)
    {
        (Rank, Root, Products, Scales, Information) = (rank, root, products, scales, information);
        _factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(information.Span, [scales.Length, scales.Length]));
    }

    internal int Rank { get; }
    internal ReadOnlyMemory<double> Root { get; }
    internal ReadOnlyMemory<double> Products { get; }
    internal ReadOnlyMemory<double> Scales { get; }
    internal ReadOnlyMemory<double> Information { get; }

    internal double DegreesOfFreedom(ReadOnlySpan<double> weights, double variance, string parameter)
    {
        if (!(variance > 0) || !double.IsFinite(variance))
        {
            throw new ArgumentException("Supply a contrast with finite positive variance.", parameter);
        }

        var root = Root.Span;
        var products = Products.Span;
        var scales = Scales.Span;
        // Solve U'q = weights. The contrast variance is s² q'q, and its derivative along
        // component k is s² q'B_k q. Its relative derivative along V is one.
        var q = new double[Rank];
        for (var i = 0; i < Rank; i++)
        {
            var sum = weights[i];
            for (var j = 0; j < i; j++)
            {
                sum -= root[j * Rank + i] * q[j];
            }

            q[i] = sum / root[i * Rank + i];
        }

        PinnedPrimitives.Divide<double>(q, PinnedPrimitives.Norm<double>(q), q);
        var gradient = new double[scales.Length];
        gradient[^1] = 1;
        for (var k = 0; k < scales.Length - 1; k++)
        {
            for (var i = 0; i < Rank; i++)
            {
                gradient[k] += q[i] * PinnedPrimitives.Dot<double>(q, products.Slice((k * Rank + i) * Rank, Rank));
            }
        }

        PinnedPrimitives.Divide<double>(gradient, scales, gradient);
        double relativeVariance;
        try
        {
            relativeVariance = PinnedPrimitives.Dot<double>(gradient, _factor.Solve(gradient));
        }
        catch (Exception error) when (error is NumericsArgumentException or OverflowException)
        {
            // A file with extreme numbers can take the gradient or the solution out of the range of a double.
            throw new InvalidOperationException(NotEstimable, error);
        }

        if (!(relativeVariance > 0) || !double.IsFinite(relativeVariance))
        {
            throw new InvalidOperationException(NotEstimable);
        }

        return 2 / relativeVariance;
    }

    /// <summary>Returns the degrees of freedom of a test if its reference distribution accepts them.</summary>
    /// <remarks>
    /// They never exceed the number of observations, but can be close to zero if the data say little about a variance. The
    /// parts of a joint test need no check, because <see cref="JointDegreesOfFreedom"/> can combine them into a valid number.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The degrees of freedom are out of range.</exception>
    internal static double CheckDegreesOfFreedom(double degrees) => ContinuousDistribution.AcceptsDegreesOfFreedom(degrees)
        ? degrees
        : throw new InvalidOperationException("The Satterthwaite reference distribution is not estimable. " +
            "It needs from 0.01 to 1e15 degrees of freedom.");

    internal static double JointDegreesOfFreedom(ReadOnlySpan<double> degrees)
    {
        // Match the expected sum of squared t statistics. Preserve the common df even
        // when its second moment does not exist. For mixed components follow lmerTest.
        var min = TensorPrimitives.Min(degrees);
        // The fitted variance components can separate equal degrees by several
        // parts per million. Below two the fallback is discontinuous.
        if (TensorPrimitives.Max(degrees) - min <= 1e-4 * min)
        {
            return PinnedPrimitives.Sum(degrees) / degrees.Length;
        }

        if (min <= 2)
        {
            return 2;
        }

        var sum = 0.0;
        foreach (var df in degrees)
        {
            sum += 1 / (df - 2);
        }

        return 2 + degrees.Length / sum;
    }
}
