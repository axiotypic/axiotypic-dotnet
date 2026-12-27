// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>Finds which weighted sums of the coefficients the rows of a design can estimate.</summary>
/// <remarks>
/// A design cannot tell two sets of coefficients apart if they give the same fitted values in every row. The difference
/// between two such sets is in the null space of the design. A weighted sum is estimable if it is the same for both sets,
/// which means that its weights are orthogonal to the null space.
/// </remarks>
internal sealed class Estimability
{
    // Rounding in the design and in the decomposition is about 1e-15 of the largest singular value, which is at least 1.
    private const double RankTolerance = 1e-12;

    // The share of the weights that can lie in the null space. The R package estimability uses the same rule and the same
    // value. See https://CRAN.R-project.org/package=estimability.
    private const double WeightTolerance = 1e-8;

    // A column has the size Largest * Length. The product can overflow, so the two factors stay apart.
    private readonly (double Largest, double Length)[] _sizes;
    private readonly int[] _columns;

    // One row for each direction that the design cannot see, over the columns that are not all zero.
    private readonly double[] _null;

    private Estimability((double Largest, double Length)[] sizes, int[] columns, int rank, double[] hidden)
        => (_sizes, _columns, Rank, _null) = (sizes, columns, rank, hidden);

    /// <summary>Gets the number of independent columns.</summary>
    public int Rank { get; }

    public static Estimability Find(DesignMatrix design)
    {
        var sizes = new (double Largest, double Length)[design.ColumnCount];
        for (var j = 0; j < sizes.Length; j++)
        {
            sizes[j] = Size(design, j);
        }

        var columns = Enumerable.Range(0, sizes.Length).Where(j => sizes[j].Largest > 0).ToArray();
        if (columns.Length == 0)
        {
            return new Estimability(sizes, columns, 0, []);
        }

        // Every column gets a size of one, so that the unit of a predictor does not affect the result.
        var scaled = new double[checked(design.RowCount * columns.Length)];
        for (var i = 0; i < design.RowCount; i++)
        {
            for (var k = 0; k < columns.Length; k++)
            {
                scaled[(i * columns.Length) + k] = Divide(design[i, columns[k]], sizes[columns[k]]);
            }
        }

        var svd = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(scaled, [design.RowCount, columns.Length]));
        var rank = svd.GetRank(RankTolerance);
        var hidden = rank == columns.Length ? [] : svd.CopyVT(full: true)[(rank * columns.Length)..];
        return new Estimability(sizes, columns, rank, hidden);
    }

    /// <summary>Whether the rows can estimate the sum of the coefficients times these weights.</summary>
    public bool Contains(ReadOnlySpan<double> weights)
    {
        for (var j = 0; j < weights.Length; j++)
        {
            // The design has no information about the coefficient of a column of zeros.
            if (_sizes[j].Largest == 0 && weights[j] != 0)
            {
                return false;
            }
        }

        if (_null.Length == 0)
        {
            return true;
        }

        // The coefficient of a scaled column is the original one times the size, so its weight is divided by the size.
        var scaled = new double[_columns.Length];
        var largest = 0.0;
        for (var k = 0; k < scaled.Length; k++)
        {
            scaled[k] = Divide(weights[_columns[k]], _sizes[_columns[k]]);
            largest = Math.Max(largest, Math.Abs(scaled[k]));
        }

        if (largest == 0 || !double.IsFinite(largest))
        {
            return largest == 0;
        }

        // The squares of the largest numbers would overflow without this.
        TensorPrimitives.Divide(scaled, largest, scaled);
        var outside = 0.0;
        for (var start = 0; start < _null.Length; start += scaled.Length)
        {
            var share = NumericInput.Dot(_null.AsSpan(start, scaled.Length), scaled);
            outside += share * share;
        }

        return Math.Sqrt(outside) <= WeightTolerance * TensorPrimitives.Norm<double>(scaled);
    }

    private static double Divide(double value, (double Largest, double Length) size) => value / size.Largest / size.Length;

    private static (double Largest, double Length) Size(DesignMatrix design, int column)
    {
        var largest = 0.0;
        for (var i = 0; i < design.RowCount; i++)
        {
            largest = Math.Max(largest, Math.Abs(design[i, column]));
        }

        var sum = 0.0;
        for (var i = 0; i < design.RowCount && largest > 0; i++)
        {
            var share = design[i, column] / largest;
            sum += share * share;
        }

        return (largest, Math.Sqrt(sum));
    }
}
