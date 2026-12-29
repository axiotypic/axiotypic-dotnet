// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Regression;

internal sealed partial class MixedDesign
{
    // With N = L'Z'Z L, factor K = I + N for the group coordinates alone. The population
    // columns can cancel most of a joint system when the group variance is large. K has no
    // such cancellation. Always use the sparse pattern, whatever factorization the fit used.
    internal SparseMixedSystem GroupSystem() => SparseFactor(default);

    // K^-1 N applied to a vector. For small factors this keeps the digits that I - K^-1 loses.
    internal double[] ProjectGroups(SparseMixedSystem system, ReadOnlySpan<double> vector)
    {
        var result = new double[Dimension];
        for (var i = 0; i < _rows.Length; i++)
        {
            AddRow(i, Multiply(i, vector), result);
        }

        system.Solve(result, result);
        return result;
    }

    // The entries of K^-1 N on the stored pattern that belong to one level of one block.
    // An observation in a level holds all its coordinates, so these entries need only
    // the selected inverse.
    internal double[] GroupProjection(SparseMixedSystem system)
    {
        var result = new double[_groupPattern!.Count];
        var solved = new double[Dimension];
        for (var i = 0; i < _rows.Length; i++)
        {
            SolveRow(system, i, solved);
            var slot = 0;
            foreach (var block in _spec.Varying)
            {
                var end = slot + block.Design.ColumnCount;
                for (var j = slot; j < end; j++)
                {
                    for (var k = slot; k <= j; k++)
                    {
                        var (r, c) = (_indices[i][j], _indices[i][k]);
                        result[_groupPattern.Entry(r, c)] += 0.5 * (solved[r] * _rows[i][k] + solved[c] * _rows[i][j]);
                    }
                }

                slot = end;
            }
        }

        return result;
    }

    // Move L to L (I + t E / 2), where E is the symmetric unit direction of one covariance
    // component. The derivative of K at t = 0 is (E N + N E) / 2 and has the pattern of K.
    internal double[] GroupDerivative(int parameter)
    {
        var entry = _entries[parameter];
        var column = entry.Slot;
        var row = column - entry.Column + entry.Row;
        var result = new double[_groupPattern!.Count];
        var turned = new double[_localWidth];
        for (var i = 0; i < _rows.Length; i++)
        {
            var values = _rows[i];
            turned[row] = values[column];
            turned[column] = values[row];
            for (var j = 0; j < _localWidth; j++)
            {
                for (var k = 0; k <= j; k++)
                {
                    result[_groupPattern.Entry(_indices[i][j], _indices[i][k])] +=
                        0.5 * (turned[j] * values[k] + values[j] * turned[k]);
                }
            }
        }

        return result;
    }

    // Change V = s² (I + Z L S L'Z') from S = I by sum_t change_t E_t in S and by the last change along V
    // itself. Divide the new S by the change of s², and replace L by L C with C C' = S. A diagonal block
    // stays diagonal. A variance can grow freely, but shorten a change that would more than halve one.
    internal double[] MoveFactors(ReadOnlySpan<double> factors, ReadOnlySpan<double> change)
    {
        var blocks = new List<(int First, int End, int Order, double[] Change)>();
        var fall = -change[^1];
        var first = 0;
        foreach (var block in _spec.Varying)
        {
            var q = block.Design.ColumnCount;
            var matrix = new double[q * q];
            var end = first;
            for (; end < ParameterCount && _entries[end].Block == block; end++)
            {
                var (_, row, column, _) = _entries[end];
                matrix[row * q + column] = matrix[column * q + row] = change[end] + (row == column ? change[^1] : 0);
            }

            fall = Math.Max(fall, -SymmetricEigenDecomposition.ComputeEigenvalues<double>(new ReadOnlyTensorSpan<double>(matrix, [q, q]))[0]);
            blocks.Add((first, end, q, matrix));
            first = end;
        }

        var length = fall > 0.5 ? 0.5 / fall : 1;
        var scale = 1 + length * change[^1];
        var result = new double[ParameterCount];
        foreach (var (start, end, q, matrix) in blocks)
        {
            PinnedPrimitives.Multiply<double>(matrix, length / scale, matrix);
            for (var j = 0; j < q; j++)
            {
                matrix[j * q + j] += 1 / scale;
            }

            var lower = CholeskyFactorization.Create<double>(new ReadOnlyTensorSpan<double>(matrix, [q, q])).CopyL();
            for (var t = start; t < end; t++)
            {
                // Row r of L holds its entries up to column r, in order, unless the block is diagonal.
                var (_, row, column, _) = _entries[t];
                for (var u = t; u < end && _entries[u].Row == row; u++)
                {
                    result[t] += factors[u] * lower[_entries[u].Column * q + column];
                }
            }
        }

        return result;
    }

    // Turn the local columns of each block to the principal axes of its covariance S = L L', where the factor is diagonal.
    // This overwrites the parameters with those of the same model in the new columns. RestoreFactors and Effects no longer
    // apply. The result has a unit for a change of each parameter, or zero to hold it. With one unit, an entry of the factor
    // contributes about as much to the linear predictor as the standard deviation of its column. An axis without variance
    // has no column of its own, but the other columns can turn toward it.
    internal double[] Diagonalize(Span<double> point)
    {
        var units = new double[ParameterCount];
        foreach (var (first, order) in FactorBlocks)
        {
            if (order > 1)
            {
                var factor = new double[order * order];
                for (var j = 0; j < order; j++)
                {
                    point.Slice(first + Packed(j, 0), j + 1).CopyTo(factor.AsSpan(j * order));
                }

                var decomposition = SvdFactorization.Create(new ReadOnlyTensorSpan<double>(factor, [order, order]));
                var axes = decomposition.CopyU();
                var columns = Enumerable.Range(0, order).Select(j => _entries[first + Packed(j, 0)].Values).ToArray();
                for (var j = 0; j < order; j++)
                {
                    var turned = new double[_rows.Length];
                    for (var k = 0; k < order; k++)
                    {
                        PinnedPrimitives.MultiplyAdd<double>(columns[k], axes[k * order + j], turned, turned);
                    }

                    for (var k = 0; k <= j; k++)
                    {
                        var t = first + Packed(j, k);
                        _entries[t] = _entries[t] with { Values = turned };
                        point[t] = j == k ? decomposition.SingularValues[j] : 0;
                    }
                }
            }

            for (var k = 0; k < order; k++)
            {
                var diagonal = first + Packed(k, k);
                var contribution = point[diagonal] * ColumnMagnitude(diagonal);
                for (var j = k; j < order && contribution >= SingularFactor; j++)
                {
                    var t = first + Packed(j, k);
                    units[t] = contribution / ColumnMagnitude(t);
                }
            }
        }

        return units;
    }

    internal int GroupEntry(int row, int column) => _groupPattern!.Entry(row, column);
}
