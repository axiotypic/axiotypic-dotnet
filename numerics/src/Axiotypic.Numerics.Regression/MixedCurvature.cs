// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Regression;

internal sealed partial class MixedDesign
{
    // With N = L'Z'Z L, factor K = I + N for the group coordinates alone. The population
    // columns can cancel most of a joint system when the group variance is large. K has no
    // such cancellation. Always use the sparse pattern, whatever factorization the fit used.
    internal SparseMixedSystem GroupSystem() => SparseFactor(joint: false, default);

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

    // Replace L by L C with C C' = I + sum_t change_t E_t. A diagonal block stays diagonal.
    internal double[] MoveFactors(ReadOnlySpan<double> factors, ReadOnlySpan<double> change)
    {
        var result = new double[ParameterCount];
        var first = 0;
        foreach (var block in _spec.Varying)
        {
            var q = block.Design.ColumnCount;
            var factor = new double[q * q];
            var moved = new double[q * q];
            var end = first;
            for (; end < ParameterCount && _entries[end].Block == block; end++)
            {
                var (_, row, column, _) = _entries[end];
                factor[row * q + column] = factors[end];
                moved[row * q + column] = moved[column * q + row] = change[end] + (row == column ? 1 : 0);
            }

            var lower = CholeskyFactorization.Create<double>(new ReadOnlyTensorSpan<double>(moved, [q, q])).GetL();
            for (; first < end; first++)
            {
                var (_, row, column, _) = _entries[first];
                for (var k = column; k <= row; k++)
                {
                    result[first] += factor[row * q + k] * lower[k * q + column];
                }
            }
        }

        return result;
    }

    internal int GroupEntry(int row, int column) => _groupPattern!.Entry(row, column);
}
