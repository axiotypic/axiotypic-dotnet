// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Regression;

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
        var border = pattern.Start(pattern.Groups);
        var carry = new double[pattern.Count - border];
        var logs = 0.0;
        var rounding = 0.0;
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
            for (var k = first + 1; k < end; k++)
            {
                matrix[k] /= diagonal;
                for (var i = first + 1; i <= k; i++)
                {
                    var index = pattern.Position(pattern.Row(k), pattern.Row(i));
                    if (j < pattern.Groups && index >= border)
                    {
                        // Large group effects can almost cancel the population block.
                        // Compensate the group updates before taking its REML log determinant.
                        ref var error = ref carry[index - border];
                        var change = Math.FusedMultiplyAdd(-matrix[i], matrix[k], -error);
                        var next = matrix[index] + change;
                        error = (next - matrix[index]) - change;
                        matrix[index] = next;
                    }
                    else
                    {
                        matrix[index] = Math.FusedMultiplyAdd(-matrix[i], matrix[k], matrix[index]);
                    }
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
            // Population columns contribute to the dot product, but the gradient
            // only reads the active group entries that precede them.
            if (index >= _pattern.Groups)
            {
                break;
            }

            var sum = 0.0;
            for (var k = 0; k < indices.Length; k++)
            {
                sum += _inverse[_pattern.Entry(index, indices[k])] * row[k];
            }

            result[index] = sum;
        }
    }

    // Takahashi equations, see Zammit-Mangion & Rougier (2018), A sparse linear
    // algebra algorithm for fast computation of prediction variances. For S = (LL')^-1,
    // L' S = L^-1. Solve for off-diagonals first, then the diagonal. Elimination
    // made each column's later neighbors a clique, so every S entry needed is stored.
    private double[] SelectedInverse()
    {
        var inverse = new double[_lower.Length];
        for (var j = Order - 1; j >= 0; j--)
        {
            var first = _pattern.Start(j);
            var end = _pattern.End(j);
            for (var k = end - 1; k >= first; k--)
            {
                var sum = k == first ? 1 / _lower[first] : 0.0;
                for (var i = first + 1; i < end; i++)
                {
                    var index = _pattern.Position(_pattern.Row(i), _pattern.Row(k));
                    sum = Math.FusedMultiplyAdd(-_lower[i], inverse[index], sum);
                }

                inverse[k] = sum / _lower[first];
            }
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
        for (var j = 0; j < Order; j++)
        {
            var first = _pattern.Start(j);
            var end = _pattern.End(j);
            var diagonal = _lower[first];
            change[first] /= 2 * diagonal;
            for (var k = first + 1; k < end; k++)
            {
                change[k] = (change[k] - _lower[k] * change[first]) / diagonal;
                for (var i = first + 1; i <= k; i++)
                {
                    change[_pattern.Position(_pattern.Row(k), _pattern.Row(i))] -= change[i] * _lower[k] + _lower[i] * change[k];
                }
            }
        }

        var result = new double[_lower.Length];
        for (var j = Order - 1; j >= 0; j--)
        {
            var first = _pattern.Start(j);
            var end = _pattern.End(j);
            var diagonal = _lower[first];
            for (var k = end - 1; k >= first; k--)
            {
                var sum = -change[first] * _inverse[k];
                if (k == first)
                {
                    sum -= change[first] / diagonal / diagonal;
                }

                for (var i = first + 1; i < end; i++)
                {
                    var index = _pattern.Position(_pattern.Row(i), _pattern.Row(k));
                    sum -= change[i] * _inverse[index] + _lower[i] * result[index];
                }

                result[k] = sum / diagonal;
            }
        }

        return result;
    }
}
