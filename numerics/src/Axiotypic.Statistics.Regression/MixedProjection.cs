// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Regression;

internal sealed partial class MixedDesign
{
    // Use the distinct entries of the covariance itself as linear parameters.
    // Each derivative H repeats the same symmetric pattern for all observed levels.
    internal (int Row, int Column)[][] CovarianceComponents()
    {
        var components = new (int Row, int Column)[ParameterCount][];
        var start = 0;
        var t = 0;
        for (var block = 0; block < _activeLevels.Count; block++)
        {
            var width = _spec.Varying[block].Design.ColumnCount;
            var groups = _activeLevels[block].Length;
            while (t < ParameterCount && _entries[t].Block == _spec.Varying[block])
            {
                var entry = _entries[t];
                var diagonal = entry.Row == entry.Column;
                var pattern = new (int, int)[diagonal ? groups : 2 * groups];
                for (var g = 0; g < groups; g++)
                {
                    var offset = start + g * width;
                    pattern[g] = (offset + entry.Row, offset + entry.Column);
                    if (!diagonal)
                    {
                        pattern[groups + g] = (offset + entry.Column, offset + entry.Row);
                    }
                }

                components[t++] = pattern;
            }

            start += groups * width;
        }

        return components;
    }

    // Freeze the fitted factor L and use Z L as the group design. Varying
    // L S L' about S = I spans the same linear covariance components for
    // an interior fit, including diagonal blocks. This avoids near-collinear
    // directions for unstructured slopes with a large predictor offset.
    //
    // With K = I + L'Z'Z L and H the group coordinates of the orthonormal projected
    // population columns, the projected group cross-product is A = I - K^-1 - H H'. The
    // transposed GLS coefficients for these columns are H F' for the root F of the
    // population covariance. Return H without F, because the columns of F can be far
    // larger than a contrast of its rows.
    internal (double[] A, double[] H) ProjectGroups()
    {
        var factor = Factor();
        var p = _spec.Design.ColumnCount;
        var population = new PopulationColumns(_spec.Design, Dimension);
        population.Project(this, factor);
        var a = new double[checked(Dimension * Dimension)];
        var h = new double[checked(Dimension * p)];
        var column = new double[Dimension];
        for (var j = 0; j < Dimension; j++)
        {
            Array.Clear(column);
            column[j] = 1;
            factor.Solve(column, column);
            for (var k = 0; k < p; k++)
            {
                var projected = population.Projected(k);
                PinnedPrimitives.MultiplyAdd(projected[..Dimension], projected[j], column, column);
                h[j * p + k] = projected[j];
            }

            for (var k = 0; k <= j; k++)
            {
                var value = j == k ? 1 - column[k] : -column[k];
                a[j * Dimension + k] = a[k * Dimension + j] = value;
            }
        }

        return (a, h);
    }

    // The same matrices for a factor L that is singular. A zero column of L would leave no trace of its variance, but the
    // data still say how uncertain that variance is. Use Z T as the group design, where T T' = L L' + N N' is never
    // singular. The covariance stays V = I + Z L L'Z'. Varying T S T' spans the same linear components.
    //
    // A = T'Z'P Z T for P = V^-1 - V^-1 X (X'V^-1 X)^-1 X'V^-1. The residuals of a column of Z T, projected off the
    // population columns too, are the same column of P Z T. A column can be far larger than its residuals, so split
    // T = L J' + N C' for J = T^-1 L and C = T^-1 N, whose entries are at most one. For b = Z L v the group coordinates are
    // v - K^-1 v and the residuals are Z L K^-1 v. Neither they nor the columns of Z N lose digits to a large L.
    internal (double[] A, double[] H) ProjectSingularGroups(ReadOnlySpan<double> point)
    {
        var unit = UnitFactors();
        var (along, across) = SplitFactors(point, unit);
        Update(unit);
        var rows = _rows.Select(row => row.ToArray()).ToArray();
        Update(point);
        var factor = Factor();
        var p = _spec.Design.ColumnCount;
        var population = new PopulationColumns(_spec.Design, Dimension);
        population.Project(this, factor);
        var a = new double[checked(Dimension * Dimension)];
        var h = new double[checked(Dimension * p)];
        var coordinate = new double[Dimension];
        var effects = new double[Dimension];
        var column = new double[_rows.Length];
        var projected = new double[Dimension + _rows.Length];
        for (var j = 0; j < Dimension; j++)
        {
            Array.Clear(coordinate);
            Array.Clear(effects);
            coordinate[j] = 1;
            AddProduct(across, coordinate, effects, transpose: true);
            for (var i = 0; i < column.Length; i++)
            {
                column[i] = 0;
                for (var k = 0; k < _localWidth; k++)
                {
                    column[i] += rows[i][k] * effects[_indices[i][k]];
                }
            }

            Project(factor, column, default, projected);
            Array.Clear(effects);
            AddProduct(along, coordinate, effects, transpose: true);
            var modes = projected.AsSpan(0, Dimension);
            var residuals = projected.AsSpan(Dimension);
            PinnedPrimitives.Add(modes, effects, modes);
            factor.Solve(effects, effects);
            PinnedPrimitives.Subtract(modes, effects, modes);
            for (var i = 0; i < residuals.Length; i++)
            {
                residuals[i] += Multiply(i, effects);
            }

            for (var k = 0; k < p; k++)
            {
                var dot = PinnedPrimitives.Dot(population.Projected(k), projected);
                PinnedPrimitives.MultiplyAdd(population.Projected(k), -dot, projected, projected);
                h[j * p + k] = dot;
            }

            Array.Clear(effects);
            for (var i = 0; i < residuals.Length; i++)
            {
                for (var k = 0; k < _localWidth; k++)
                {
                    effects[_indices[i][k]] += rows[i][k] * residuals[i];
                }
            }

            AddProduct(along, modes, a.AsSpan(j * Dimension, Dimension));
            AddProduct(across, effects, a.AsSpan(j * Dimension, Dimension));
        }

        return (a, h);
    }

    // The factor N of a covariance for each block, so that Z N has orthogonal columns with a sum of squares of at most one in
    // any group.
    private double[] UnitFactors()
    {
        var result = new double[ParameterCount];
        foreach (var (first, order) in FactorBlocks)
        {
            var entry = _entries[first];
            var (q, r) = order == 1 ? (entry.Values, [1]) : PopulationColumns.Orthonormalize(entry.Block.Design);
            var largest = Math.Abs(TensorPrimitives.MaxMagnitude<double>(q));
            var sums = new double[entry.Block.Groups.Count];
            for (var i = 0; i < q.Length; i++)
            {
                var value = q[i] / largest;
                sums[entry.Block.Groups.Codes[i % _rows.Length]] += value * value;
            }

            var length = largest * Math.Sqrt(TensorPrimitives.Max<double>(sums));
            var column = new double[order];
            for (var k = 0; k < order; k++)
            {
                Array.Clear(column);
                column[k] = 1 / length;
                PopulationColumns.Solve(r, order, column);
                AddOuterProduct(result.AsSpan(first, Packed(order, 0)), column);
            }
        }

        return result;
    }

    // T^-1 L and T^-1 N for the lower triangular T with T T' = L L' + N N'.
    private (double[] Along, double[] Across) SplitFactors(ReadOnlySpan<double> point, double[] unit)
    {
        var along = point[..ParameterCount].ToArray();
        var across = unit.ToArray();
        foreach (var (first, order) in FactorBlocks)
        {
            var length = Packed(order, 0);
            var sum = point.Slice(first, length).ToArray();
            var column = new double[order];
            for (var k = 0; k < order; k++)
            {
                for (var j = 0; j < order; j++)
                {
                    column[j] = j < k ? 0 : unit[first + Packed(j, k)];
                }

                AddOuterProduct(sum, column);
            }

            SolveLower(sum, along.AsSpan(first, length), order);
            SolveLower(sum, across.AsSpan(first, length), order);
        }

        return (along, across);
    }

    // Replace a packed lower triangle F by T^-1 F.
    private static void SolveLower(double[] lower, Span<double> factor, int order)
    {
        for (var j = 0; j < order; j++)
        {
            for (var k = 0; k <= j; k++)
            {
                var sum = factor[Packed(j, k)];
                for (var m = k; m < j; m++)
                {
                    sum -= lower[Packed(j, m)] * factor[Packed(m, k)];
                }

                factor[Packed(j, k)] = sum / lower[Packed(j, j)];
            }
        }
    }

    // Add the product of a factor, which each level repeats, and a vector of group coordinates.
    private void AddProduct(double[] factors, ReadOnlySpan<double> vector, Span<double> destination, bool transpose = false)
    {
        var start = 0;
        var t = 0;
        for (var block = 0; block < _activeLevels.Count; block++)
        {
            var width = _spec.Varying[block].Design.ColumnCount;
            var end = start + _activeLevels[block].Length * width;
            for (; t < ParameterCount && _entries[t].Block == _spec.Varying[block]; t++)
            {
                var (row, column) = transpose ? (_entries[t].Column, _entries[t].Row) : (_entries[t].Row, _entries[t].Column);
                for (var offset = start; offset < end; offset += width)
                {
                    destination[offset + row] += factors[t] * vector[offset + column];
                }
            }

            start = end;
        }
    }
}
