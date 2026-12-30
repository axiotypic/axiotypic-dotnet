// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Regression;

// Right-looking sparse LL' in compressed columns. The symbolic analysis is
// shared across trials. Numeric entries and selected inverses belong to one trial.
internal sealed class SparseMixedSystem : MixedSystem
{
    private readonly MixedSparsePattern _pattern;
    private readonly double[] _lower;
    private double[]? _inverse;

    internal SparseMixedSystem(MixedSparsePattern pattern, double[] matrix)
    {
        _pattern = pattern;
        _lower = matrix;
        var logs = 0.0;
        var rounding = 0.0;
        var buffer = new int[Order];
        for (var j = 0; j < Order; j++)
        {
            var first = pattern.Start(j);
            var end = pattern.End(j);
            var diagonal = Math.Sqrt(matrix[first]);
            if (!(diagonal > 0) || !double.IsFinite(diagonal))
            {
                throw new NumericsArgumentException("The mixed-model system must be finite and positive definite.");
            }

            matrix[first] = diagonal;
            // Many identical group pivots can accumulate enough error to obscure
            // the objective decrease in the last line search.
            var increment = Math.Log(diagonal) - rounding;
            var total = logs + increment;
            rounding = (total - logs) - increment;
            logs = total;
            for (var i = first + 1; i < end; i++)
            {
                matrix[i] /= diagonal;
            }

            for (var i = first + 1; i < end; i++)
            {
                var positions = pattern.Locate(i, end, buffer);
                for (var k = 0; k < positions.Length; k++)
                {
                    ref var target = ref matrix[positions[k]];
                    target = Math.FusedMultiplyAdd(-matrix[i], matrix[i + k], target);
                }
            }
        }

        HalfLogDeterminant = logs;
    }

    internal override int Order => _pattern.Order;
    internal override double HalfLogDeterminant { get; }

    internal override void Solve(ReadOnlySpan<double> right, Span<double> result)
    {
        right.CopyTo(result);
        for (var j = 0; j < Order; j++)
        {
            var column = _pattern.Original(j);
            var first = _pattern.Start(j);
            result[column] /= _lower[first];
            for (var i = first + 1; i < _pattern.End(j); i++)
            {
                result[_pattern.Original(_pattern.Row(i))] -= _lower[i] * result[column];
            }
        }

        for (var j = Order - 1; j >= 0; j--)
        {
            var column = _pattern.Original(j);
            var first = _pattern.Start(j);
            for (var i = first + 1; i < _pattern.End(j); i++)
            {
                result[column] -= _lower[i] * result[_pattern.Original(_pattern.Row(i))];
            }

            result[column] /= _lower[first];
            if (!double.IsFinite(result[column]))
            {
                throw new OverflowException();
            }
        }
    }

    internal override void SolveRow(ReadOnlySpan<int> indices, ReadOnlySpan<double> row, Span<double> result)
    {
        _inverse ??= SelectedInverse();
        foreach (var index in indices)
        {
            var sum = 0.0;
            for (var k = 0; k < indices.Length; k++)
            {
                sum += _inverse[_pattern.Entry(index, indices[k])] * row[k];
            }

            result[index] = sum;
        }
    }

    internal override double Inverse(int i, int j) => (_inverse ??= SelectedInverse())[_pattern.Entry(i, j)];

    // Takahashi equations, see Zammit-Mangion and Rougier (2018),
    // https://doi.org/10.1016/j.csda.2018.02.001. For S = (LL')^-1,
    // L' S = L^-1. Solve for off-diagonals first, then the diagonal. Elimination
    // made each column's later neighbors a clique, so every S entry needed is stored. Each
    // stored entry stands for two, because S is symmetric.
    private double[] SelectedInverse()
    {
        var inverse = new double[_lower.Length];
        var buffer = new int[Order];
        for (var j = Order - 1; j >= 0; j--)
        {
            var first = _pattern.Start(j);
            var end = _pattern.End(j);
            var diagonal = _lower[first];
            for (var i = first + 1; i < end; i++)
            {
                var positions = _pattern.Locate(i, end, buffer);
                var sum = Math.FusedMultiplyAdd(-_lower[i], inverse[positions[0]], inverse[i]);
                for (var k = 1; k < positions.Length; k++)
                {
                    var value = inverse[positions[k]];
                    inverse[i + k] = Math.FusedMultiplyAdd(-_lower[i], value, inverse[i + k]);
                    sum = Math.FusedMultiplyAdd(-_lower[i + k], value, sum);
                }

                inverse[i] = sum;
            }

            var corner = 1 / diagonal;
            for (var i = first + 1; i < end; i++)
            {
                inverse[i] /= diagonal;
                corner = Math.FusedMultiplyAdd(-_lower[i], inverse[i], corner);
            }

            inverse[first] = corner / diagonal;
        }

        return inverse;
    }

    // The largest product of matching diagonal entries of the matrix and its inverse. It is one for
    // a diagonal matrix, and it multiplies the rounding error of the inverse for dependent columns.
    internal double DiagonalInflation()
    {
        _inverse ??= SelectedInverse();
        var diagonal = new double[Order];
        for (var j = 0; j < Order; j++)
        {
            for (var i = _pattern.Start(j); i < _pattern.End(j); i++)
            {
                diagonal[_pattern.Row(i)] += _lower[i] * _lower[i];
            }
        }

        var largest = 1.0;
        for (var j = 0; j < Order; j++)
        {
            largest = Math.Max(largest, diagonal[j] * _inverse[_pattern.Start(j)]);
        }

        return largest;
    }

    // The derivative of the selected inverse along a change of the matrix. Differentiate
    // each step of the factorization and of the recursion above. Both arrays use the
    // stored pattern, and the argument is overwritten by the derivative of the factor.
    internal double[] DifferentiateInverse(double[] change)
    {
        _inverse ??= SelectedInverse();
        var buffer = new int[Order];
        for (var j = 0; j < Order; j++)
        {
            var first = _pattern.Start(j);
            var end = _pattern.End(j);
            var diagonal = _lower[first];
            change[first] /= 2 * diagonal;
            for (var i = first + 1; i < end; i++)
            {
                change[i] = (change[i] - _lower[i] * change[first]) / diagonal;
            }

            for (var i = first + 1; i < end; i++)
            {
                var positions = _pattern.Locate(i, end, buffer);
                for (var k = 0; k < positions.Length; k++)
                {
                    change[positions[k]] -= change[i] * _lower[i + k] + _lower[i] * change[i + k];
                }
            }
        }

        var result = new double[_lower.Length];
        for (var j = Order - 1; j >= 0; j--)
        {
            var first = _pattern.Start(j);
            var end = _pattern.End(j);
            var diagonal = _lower[first];
            for (var i = first + 1; i < end; i++)
            {
                result[i] = -change[first] * _inverse[i];
            }

            for (var i = first + 1; i < end; i++)
            {
                var positions = _pattern.Locate(i, end, buffer);
                var sum = result[i] - (change[i] * _inverse[positions[0]] + _lower[i] * result[positions[0]]);
                for (var k = 1; k < positions.Length; k++)
                {
                    var index = positions[k];
                    result[i + k] -= change[i] * _inverse[index] + _lower[i] * result[index];
                    sum -= change[i + k] * _inverse[index] + _lower[i + k] * result[index];
                }

                result[i] = sum;
            }

            var corner = -change[first] * _inverse[first] - change[first] / diagonal / diagonal;
            for (var i = first + 1; i < end; i++)
            {
                result[i] /= diagonal;
                corner -= change[i] * _inverse[i] + _lower[i] * result[i];
            }

            result[first] = corner / diagonal;
        }

        return result;
    }
}
