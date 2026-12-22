// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modelling;

namespace Axiotypic.Numerics.Regression;

// B = [Z L, X]. Store only one group's entries per block per row, followed by the population columns.
// The group factor L is repeated for each level and can have zero pivots at the fitted boundary.
internal sealed partial class MixedDesign
{
    private readonly record struct Entry(VaryingBlock Block, int Row, int Column, int Slot);

    private readonly Entry[] _entries;
    private readonly List<int[]> _activeLevels = [];
    private readonly int[][] _indices;
    private readonly double[][] _rows;
    private readonly int _localWidth;
    private readonly RegressionSpec _spec;

    private MixedSparsePattern? _jointPattern;
    private MixedSparsePattern? _groupPattern;

    internal MixedModelFactorization Factorization { get; }
    internal int Dimension { get; }
    internal int ParameterCount => _entries.Length;

    internal MixedDesign(RegressionSpec spec, MixedModelFactorization factorization = MixedModelFactorization.Automatic)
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

        Factorization = factorization == MixedModelFactorization.Automatic
            ? Dimension >= 128 && Dimension > spec.Design.ColumnCount ? MixedModelFactorization.Sparse : MixedModelFactorization.Dense
            : factorization;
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

    // Each entry in row j of L multiplies local column j in Z L. For count
    // models the population coefficients follow the factors in the optimizer.
    internal double ColumnMagnitude(int parameter)
    {
        var (design, column) = parameter < ParameterCount
            ? (_entries[parameter].Block.Design, _entries[parameter].Row)
            : (_spec.Design, parameter - ParameterCount);
        var largest = 0.0;
        for (var i = 0; i < _rows.Length; i++)
        {
            largest = Math.Max(largest, Math.Abs(design[i, column]));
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
    internal MixedSystem Factor(bool joint, ReadOnlySpan<double> weights = default)
    {
        if (Factorization == MixedModelFactorization.Sparse)
        {
            return SparseFactor(joint, weights);
        }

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

        return new DenseMixedSystem(CholeskyFactorization.Create<double>(new ReadOnlyTensorSpan<double>(matrix, [order, order])));
    }

    private SparseMixedSystem SparseFactor(bool joint, ReadOnlySpan<double> weights)
    {
        var pattern = joint
            ? _jointPattern ??= new(Dimension, _spec.Design.ColumnCount, _indices, _localWidth)
            : _groupPattern ??= new(Dimension, 0, _indices, _localWidth);
        var matrix = new double[pattern.Count];
        for (var j = 0; j < Dimension; j++)
        {
            matrix[pattern.Start(j)] = 1;
        }

        var width = joint ? _rows[0].Length : _localWidth;
        for (var i = 0; i < _rows.Length; i++)
        {
            var weight = weights.IsEmpty ? 1 : weights[i];
            var indices = _indices[i];
            var row = _rows[i];
            for (var j = 0; j < width; j++)
            {
                var value = weight * row[j];
                for (var k = 0; k <= j; k++)
                {
                    matrix[pattern.Entry(indices[j], indices[k])] += value * row[k];
                }
            }
        }

        return new SparseMixedSystem(pattern, matrix);
    }

    internal ReadOnlySpan<int> GroupCoordinates(int i) => _indices[i].AsSpan(0, _localWidth);

    internal void SolveRow(MixedSystem system, int i, Span<double> result)
    {
        var width = system.Order == Dimension ? _localWidth : _rows[i].Length;
        system.SolveRow(_indices[i].AsSpan(0, width), _rows[i].AsSpan(0, width), result);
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
                // Test the largest contribution to the linear predictor, independent of column units.
                singular |= entry.Row == entry.Column && point[t] * ColumnMagnitude(t) < 1e-4;
                factor[entry.Row * q + entry.Column] = point[t++];
            }

            var covariance = new double[factor.Length];
            var levels = _activeLevels[effects.Count];
            var modes = new double[checked(q * block.Groups.Count)];
            for (var j = 0; j < q; j++)
            {
                var row = factor.AsSpan(j * q, q);
                for (var g = 0; g < levels.Length; g++)
                {
                    var mode = TensorPrimitives.Dot(row, u.Slice(start + g * q, q));
                    if (!double.IsFinite(mode))
                    {
                        throw new OverflowException("A group mode is not representable in the original units.");
                    }

                    modes[levels[g] * q + j] = mode;
                }
            }

            // The modes already have response units. Apply sigma to L before squaring
            // so a large relative factor need not overflow at a small residual scale.
            TensorPrimitives.Multiply<double>(factor, Math.Sqrt(dispersion), factor);
            for (var j = 0; j < q; j++)
            {
                var row = factor.AsSpan(j * q, q);
                for (var k = 0; k <= j; k++)
                {
                    var value = TensorPrimitives.Dot<double>(row, factor.AsSpan(k * q, q));
                    if (!double.IsFinite(value))
                    {
                        throw new OverflowException("Group covariance is not representable in the original units.");
                    }

                    covariance[j * q + k] = covariance[k * q + j] = value;
                }
            }

            effects.Add(new(block, covariance, modes, singular));
            start += levels.Length * q;
        }

        return effects.AsReadOnly();
    }
}
