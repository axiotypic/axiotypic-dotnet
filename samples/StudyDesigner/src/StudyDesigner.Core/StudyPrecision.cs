// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.LinearAlgebra;

namespace StudyDesigner.Core;

/// <summary>
/// How precise one study of a regression could be. The cause varies more in some studies than in others, and the more it varies, the
/// smaller the standard error.
/// </summary>
/// <param name="Precision">The usual standard error divided by the one of the study.</param>
/// <param name="Share">The share of the studies that this precision stands for. The shares of a list add up to one.</param>
internal readonly record struct StudyPrecision(double Precision, double Share)
{
    // The precision has a standard deviation of at most 0.71 before it is divided by the usual one, so almost nothing lies further
    // from its top than this.
    private const double Reach = 5.5;

    /// <summary>The precision of a study whose standard error depends only on its size.</summary>
    public static ImmutableArray<StudyPrecision> Usual { get; } = [new(1, 1)];

    /// <summary>Creates the precisions of a regression.</summary>
    /// <param name="freedom">
    /// The size less the coefficients of the other variables and the intercept. It is at least three. What the other variables leave
    /// of the cause has a sum of squares with a chi-squared distribution with these degrees of freedom, if the variables are normal.
    /// The standard error is the spread divided by the root of this sum, and its usual value is the root of its mean square.
    /// </param>
    /// <returns>
    /// A few precisions that stand for all of them. Their weighted average gives the average of a smooth function, such as the power,
    /// with an error far below what the page shows.
    /// </returns>
    public static ImmutableArray<StudyPrecision> ForRegression(int freedom)
    {
        // The density of the root of the sum at many points, next to its top.
        var top = double.Sqrt(freedom - 1);
        var first = double.Max(0, top - Reach);
        var half = (top + Reach - first) / 2;
        var rule = GaussLegendreRule.Create(32);
        var roots = new double[rule.Nodes.Length];
        var shares = new double[roots.Length];
        for (var i = 0; i < roots.Length; i++)
        {
            roots[i] = first + (half * (1 + rule.Nodes[i]));
            shares[i] = rule.Weights[i]
                * double.Exp(((freedom - 1) * double.Log(roots[i] / top)) - ((roots[i] - top) * (roots[i] + top) / 2));
        }

        // The power of a plan takes long to calculate at so many points. A Gauss rule for this density needs few, and the fewer the
        // larger the study, because the precision then varies less. The polynomials that are orthogonal under the density give a
        // matrix, its eigenvalues are the points, and the first elements of its eigenvectors give the shares.
        // (Golub and Welsch, https://doi.org/10.1090/S0025-5718-69-99647-1)
        var count = int.Min(12, 3 + (int)(40 / double.Sqrt(freedom)));
        var matrix = new NumericMatrix<double>(count, count);
        var total = shares.Sum();
        var (before, current, length) = (new double[roots.Length], new double[roots.Length], 0.0);
        Array.Fill(current, 1 / double.Sqrt(total));
        for (var order = 0; order < count; order++)
        {
            var center = Enumerable.Range(0, roots.Length).Sum(i => shares[i] * current[i] * current[i] * (roots[i] - top));
            matrix[order, order] = center;
            var next = new double[roots.Length];
            for (var i = 0; i < next.Length; i++)
            {
                next[i] = ((roots[i] - top - center) * current[i]) - (length * before[i]);
            }

            length = double.Sqrt(Enumerable.Range(0, roots.Length).Sum(i => shares[i] * next[i] * next[i]));
            if (order + 1 < count)
            {
                matrix[order, order + 1] = matrix[order + 1, order] = length;
            }

            (before, current) = (current, Array.ConvertAll(next, value => value / length));
        }

        var eigen = SymmetricEigenDecomposition.Create(matrix.AsReadOnlyTensorSpan());
        var values = eigen.Eigenvalues;
        var (vectors, usual) = (eigen.GetEigenvectors(), double.Sqrt(freedom - 2));
        var precisions = ImmutableArray.CreateBuilder<StudyPrecision>(count);
        for (var i = 0; i < count; i++)
        {
            precisions.Add(new((top + values[i]) / usual, vectors[0, i] * vectors[0, i]));
        }

        return precisions.MoveToImmutable();
    }
}
