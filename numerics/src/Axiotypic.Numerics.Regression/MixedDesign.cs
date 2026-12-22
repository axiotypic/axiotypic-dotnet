// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modelling;

namespace Axiotypic.Numerics.Regression;

// B = [Z L, X]. Store only one group's entries per block per row, followed by the population columns.
// The group factor L is repeated for each level and can have zero pivots at the fitted boundary.
internal sealed class MixedDesign
{
    private readonly record struct Entry(VaryingBlock Block, int Row, int Column, int Slot);

    private readonly Entry[] _entries;
    private readonly List<int[]> _activeLevels = [];
    private readonly int[][] _indices;
    private readonly double[][] _rows;
    private readonly int _localWidth;
    private readonly RegressionSpec _spec;

    internal int Dimension { get; }
    internal int ParameterCount => _entries.Length;

    internal MixedDesign(RegressionSpec spec)
    {
        _spec = spec;
        var entries = new List<Entry>();
        var n = spec.Design.RowCount;
        _localWidth = spec.Varying.Sum(b => b.Design.ColumnCount);
        var width = checked(_localWidth + spec.Design.ColumnCount);
        _indices = new int[n][];
        _rows = new double[n][];
        for (var i = 0; i < n; i++)
        {
            _indices[i] = new int[width];
            _rows[i] = new double[width];
        }

        var slot = 0;
        foreach (var block in spec.Varying)
        {
            // An unused level contributes a unit pivot and a zero mode. Eliminate it before
            // allocating a dense system, then scatter back to the full fitted axis on output.
            var levels = block.Groups.Codes.ToArray().Distinct().Order().ToArray();
            if (levels.Length < 2)
            {
                throw new ArgumentException("Each varying block needs at least two observed groups.", nameof(spec));
            }

            if (spec.Response is GaussianResponse && levels.Length == n && block.Design.Schema.Terms[0].Kind == TermKind.Intercept)
            {
                throw new ArgumentException("A Gaussian group intercept needs replication to separate it from residual noise.", nameof(spec));
            }

            _activeLevels.Add(levels);
            var index = new int[block.Groups.Count];
            for (var g = 0; g < levels.Length; g++)
            {
                index[levels[g]] = g;
            }

            var q = block.Design.ColumnCount;
            for (var j = 0; j < q; j++)
            {
                var first = block.Covariance == Covariance.Diagonal ? j : 0;
                for (var k = first; k <= j; k++)
                {
                    entries.Add(new(block, j, k, slot + k));
                }

                for (var i = 0; i < n; i++)
                {
                    _indices[i][slot + j] = checked(Dimension + q * index[block.Groups.Codes[i]] + j);
                }
            }

            slot += q;
            Dimension = checked(Dimension + levels.Length * q);
        }

        _entries = entries.ToArray();
        for (var i = 0; i < n; i++)
        {
            spec.Design.RowSpan(i).CopyTo(_rows[i].AsSpan(_localWidth));
            for (var j = 0; j < spec.Design.ColumnCount; j++)
            {
                _indices[i][_localWidth + j] = checked(Dimension + j);
            }
        }
    }

    internal void Initialise(Span<double> point, Span<double> lower)
    {
        for (var t = 0; t < ParameterCount; t++)
        {
            if (_entries[t].Row == _entries[t].Column)
            {
                point[t] = 0.5;
                lower[t] = 0;
            }
        }
    }

    // The largest change in Z L per unit change in this factor coordinate.
    internal double ColumnMagnitude(int parameter)
    {
        var entry = _entries[parameter];
        var largest = 0.0;
        for (var i = 0; i < _rows.Length; i++)
        {
            largest = Math.Max(largest, Math.Abs(entry.Block.Design[i, entry.Row]));
        }

        return largest;
    }

    internal void Update(ReadOnlySpan<double> point)
    {
        for (var i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i];
            Array.Clear(row, 0, _localWidth);
            for (var t = 0; t < ParameterCount; t++)
            {
                var entry = _entries[t];
                row[entry.Slot] += point[t] * entry.Block.Design[i, entry.Row];
            }
        }
    }

    // Chain rule from the active columns of Z L to the free lower triangle of each block.
    internal void AccumulateGradient(int i, ReadOnlySpan<double> derivative, Span<double> gradient)
    {
        for (var t = 0; t < ParameterCount; t++)
        {
            var entry = _entries[t];
            gradient[t] += entry.Block.Design[i, entry.Row] * derivative[_indices[i][entry.Slot]];
        }
    }

    internal double Multiply(int i, ReadOnlySpan<double> vector)
    {
        var result = 0.0;
        var width = vector.Length == Dimension ? _localWidth : _rows[i].Length;
        for (var j = 0; j < width; j++)
        {
            result += _rows[i][j] * vector[_indices[i][j]];
        }

        return result;
    }

    internal void AddRow(int i, double scale, Span<double> destination)
    {
        var width = destination.Length == Dimension ? _localWidth : _rows[i].Length;
        for (var j = 0; j < width; j++)
        {
            destination[_indices[i][j]] += scale * _rows[i][j];
        }
    }

    // Factor I + A' W A for the random coordinates, or the joint system with unpenalised X.
    internal CholeskyFactorization Factor(bool joint, ReadOnlySpan<double> weights = default)
    {
        var order = joint ? checked(Dimension + _spec.Design.ColumnCount) : Dimension;
        var width = joint ? _rows[0].Length : _localWidth;
        var matrix = new double[checked(order * order)];
        for (var j = 0; j < Dimension; j++)
        {
            matrix[j * order + j] = 1;
        }

        for (var i = 0; i < _rows.Length; i++)
        {
            var weight = weights.IsEmpty ? 1 : weights[i];
            var row = _rows[i];
            var indices = _indices[i];
            for (var j = 0; j < width; j++)
            {
                var value = weight * row[j];
                for (var k = 0; k <= j; k++)
                {
                    matrix[indices[j] * order + indices[k]] += value * row[k];
                }
            }
        }

        for (var j = 0; j < order; j++)
        {
            for (var k = 0; k < j; k++)
            {
                matrix[k * order + j] = matrix[j * order + k];
            }
        }

        return CholeskyFactorization.Create<double>(new ReadOnlyTensorSpan<double>(matrix, [order, order]));
    }

    internal IReadOnlyList<FittedGroupEffects> Effects(ReadOnlySpan<double> point, ReadOnlySpan<double> u, double dispersion)
    {
        var effects = new List<FittedGroupEffects>();
        var t = 0;
        var start = 0;
        foreach (var block in _spec.Varying)
        {
            var q = block.Design.ColumnCount;
            var factor = new double[checked(q * q)];
            var singular = false;
            while (t < ParameterCount && _entries[t].Block == block)
            {
                var entry = _entries[t];
                singular |= entry.Row == entry.Column && point[t] < 1e-4;
                factor[entry.Row * q + entry.Column] = point[t++];
            }

            var covariance = new double[factor.Length];
            var levels = _activeLevels[effects.Count];
            var modes = new double[checked(q * block.Groups.Count)];
            for (var j = 0; j < q; j++)
            {
                var row = factor.AsSpan(j * q, q);
                for (var k = 0; k < q; k++)
                {
                    // In Gaussian fits u already has response units. Only the covariance needs dispersion.
                    covariance[j * q + k] = dispersion * TensorPrimitives.Dot<double>(row, factor.AsSpan(k * q, q));
                }

                for (var g = 0; g < levels.Length; g++)
                {
                    modes[levels[g] * q + j] = TensorPrimitives.Dot(row, u.Slice(start + g * q, q));
                }
            }

            effects.Add(new(block, covariance, modes, singular));
            start += levels.Length * q;
        }

        return effects.AsReadOnly();
    }
}
