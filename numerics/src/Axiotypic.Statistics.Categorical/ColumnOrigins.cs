// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Numbers to subtract from the columns of a design without a change of its model.</summary>
/// <remarks>
/// <para>
/// The values of a column such as a time stamp are close together for their size, so the column nearly repeats an intercept.
/// Rounding can then move the fitted values by many standard errors. With an intercept, a number can be subtracted from the
/// column. The fitted values stay the same, and only the coefficients change.
/// </para>
/// <para>
/// The same holds for the product of that column and an indicator of a group, if the number is subtracted only within the
/// group. In general, call the signs of a column its pattern. A number times the pattern can be subtracted if the design has
/// flat columns, whose values other than zero have one size, that add up to the pattern.
/// </para>
/// </remarks>
internal sealed class ColumnOrigins
{
    // The number for each column, or zero for one that stays as it is.
    private readonly double[] _origins;

    // One row for each column that moves: the weights with which the flat columns add up to its pattern.
    private readonly double[]?[] _patterns;

    private ColumnOrigins(double[] origins, double[]?[] patterns) => (_origins, _patterns) = (origins, patterns);

    /// <summary>Chooses the numbers for some independent columns of a design.</summary>
    internal static ColumnOrigins Find(DesignMatrix design, int[] columns)
    {
        var origins = new double[columns.Length];
        var patterns = new double[]?[columns.Length];
        var flat = new List<int>();
        var sizes = new double[columns.Length];
        for (var j = 0; j < columns.Length; j++)
        {
            var smallest = double.PositiveInfinity;
            for (var row = 0; row < design.RowCount; row++)
            {
                var size = Math.Abs(design[row, columns[j]]);
                sizes[j] = Math.Max(sizes[j], size);
                smallest = size > 0 ? Math.Min(smallest, size) : smallest;
            }

            // Numbers within a factor of two of each other have an exact difference, by Sterbenz's lemma.
            if (smallest == sizes[j])
                flat.Add(j);
            else if (sizes[j] - smallest <= sizes[j] / 2)
                origins[j] = smallest;
        }

        if (flat.Count == 0)
            Array.Clear(origins);
        if (!origins.AsSpan().ContainsAnyExcept(0))
            return new ColumnOrigins(origins, patterns);

        var (rows, count) = (design.RowCount, flat.Count);
        var signs = new double[checked(rows * count)];
        for (var i = 0; i < signs.Length; i++)
            signs[i] = Math.Sign(design[i / count, columns[flat[i % count]]]);
        var factors = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(signs, [rows, count]));
        var pattern = new double[rows];
        for (var j = 0; j < columns.Length; j++)
        {
            if (origins[j] == 0)
                continue;

            // Take whole numbers as the weights. Then the check of each row is exact.
            for (var row = 0; row < rows; row++)
                pattern[row] = Math.Sign(design[row, columns[j]]);
            var weights = factors.Solve(pattern);
            TensorPrimitives.Round(weights, weights);
            var matches = true;
            for (var row = 0; row < rows && matches; row++)
                matches = TensorPrimitives.Dot(signs.AsSpan(row * count, count), weights) == pattern[row];
            if (!matches)
            {
                origins[j] = 0;
                continue;
            }

            var moved = patterns[j] = new double[columns.Length];
            for (var k = 0; k < count; k++)
                moved[flat[k]] = weights[k] / sizes[flat[k]];
        }

        return new ColumnOrigins(origins, patterns);
    }

    /// <summary>Gets a value of one of the columns after the subtraction.</summary>
    internal double Subtract(int column, double value) => value - Math.CopySign(value == 0 ? 0 : _origins[column], value);

    /// <summary>Changes the weights of a linear function from the coefficients of the original columns to those of the moved
    /// columns.</summary>
    internal void Move(ReadOnlySpan<double> weights, Span<double> moved)
    {
        // A coefficient b of a moved column adds −b times its number to the coefficients of the flat columns.
        for (var j = 0; j < moved.Length; j++)
            moved[j] = _patterns[j] is { } pattern ? weights[j] - (_origins[j] * TensorPrimitives.Dot(weights, pattern)) : weights[j];
    }
}
