// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Bayesian.Sampling;

internal enum RankStatus { Diagonal, Applied, NoVariation, BelowCutoff, Capacity, NumericalFailure }

internal readonly record struct RankFit(LowRankMetric? Metric, int BasisSize, RankStatus Status);

// Seyboldt, Carlson and Carpenter, section 2.4.3 and Algorithms 1–2, https://arxiv.org/pdf/2603.18845.
// Use the same window as the diagonal estimator. Bound both the observation buffer and the reduced solve.
internal sealed class FisherWindow
{
    internal const int MaxDraws = 200;
    internal const int MaxDimensions = 4096;
    internal const int MaxBasis = 12;
    internal const double Ridge = 1e-5;
    private const double Cutoff = 2;
    private readonly int _dimensions;
    private readonly double[] _pairs;
    private int _count;

    internal FisherWindow(int dimensions)
    {
        _dimensions = dimensions;
        _pairs = dimensions <= MaxDimensions ? new double[2 * MaxDraws * dimensions] : [];
    }

    internal int BufferBytes => _pairs.Length * sizeof(double);

    internal void Add(ReadOnlySpan<double> position, ReadOnlySpan<double> score)
    {
        if (++_count <= MaxDraws && _pairs.Length != 0)
        {
            position.CopyTo(Row(2 * (_count - 1)));
            score.CopyTo(Row(2 * (_count - 1) + 1));
        }
    }

    private Span<double> Row(int index) => _pairs.AsSpan(index * _dimensions, _dimensions);

    internal RankFit Finish(ReadOnlySpan<double> diagonal, int rank = LowRankMetric.MaxRank)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rank);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rank, LowRankMetric.MaxRank);
        var draws = _count;
        _count = 0;
        if (rank == 0)
        {
            return default;
        }

        if (_pairs.Length == 0 || draws > MaxDraws)
        {
            return new(null, 0, RankStatus.Capacity);
        }

        if (draws < 2)
        {
            return new(null, 0, RankStatus.NoVariation);
        }

        var size = 0;
        try
        {
            Standardize(diagonal, draws);
            var limit = Math.Min(_dimensions, MaxBasis);
            var basis = new double[limit * _dimensions];
            // Two passes of modified Gram-Schmidt on alternating draws and scores. Only the basis is
            // truncated. Both projected covariances still use every observation from the window.
            for (var i = 0; i < 2 * draws && size < limit; i++)
            {
                if (Extend(basis, size, Row(i)))
                {
                    size++;
                }
            }

            if (size == 0)
            {
                return new(null, 0, RankStatus.NoVariation);
            }

            var positions = Covariance(basis, size, draws, 0);
            var scores = Covariance(basis, size, draws, 1);
            var solution = Solve(positions, scores, size);
            return Truncate(diagonal, basis, size, solution, rank);
        }
        catch (Exception error) when (error is ArithmeticException or InvalidOperationException)
        {
            // The diagonal was independently validated. Never install a partial correction.
            return new(null, size, RankStatus.NumericalFailure);
        }
    }

    private void Standardize(ReadOnlySpan<double> diagonal, int draws)
    {
        for (var j = 0; j < _dimensions; j++)
        {
            var scale = Math.Sqrt(diagonal[j]);
            for (var kind = 0; kind < 2; kind++)
            {
                var origin = Row(kind)[j];
                var mean = 0.0;
                for (var i = 0; i < draws; i++)
                {
                    var value = Row(2 * i + kind)[j] - origin;
                    mean += (value - mean) / (i + 1);
                }

                for (var i = 0; i < draws; i++)
                {
                    ref var entry = ref Row(2 * i + kind)[j];
                    var centered = entry - origin - mean;
                    entry = kind == 0 ? centered / scale : centered * scale;
                    // Leave room for products of two scatter matrices in the reduced problem.
                    if (!double.IsFinite(entry) || Math.Abs(entry) > 1e60)
                    {
                        throw new ArithmeticException("Cannot safely scale the Fisher window.");
                    }
                }
            }
        }
    }

    private static double Dot(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
    {
        var sum = 0.0;
        for (var j = 0; j < a.Length; j++)
        {
            sum += a[j] * b[j];
        }

        return sum;
    }

    private bool Extend(double[] basis, int size, ReadOnlySpan<double> row)
    {
        var next = basis.AsSpan(size * _dimensions, _dimensions);
        row.CopyTo(next);
        var original = Dot(row, row);
        for (var pass = 0; pass < 2; pass++)
        {
            for (var k = 0; k < size; k++)
            {
                var axis = basis.AsSpan(k * _dimensions, _dimensions);
                var dot = Dot(next, axis);
                for (var j = 0; j < _dimensions; j++)
                {
                    next[j] -= dot * axis[j];
                }
            }
        }

        var squares = Dot(next, next);
        if (squares <= 1e-20 * original)
        {
            return false;
        }

        var length = Math.Sqrt(squares);
        for (var j = 0; j < _dimensions; j++)
        {
            next[j] /= length;
        }

        return true;
    }

    private double[] Covariance(double[] basis, int size, int draws, int kind)
    {
        var covariance = new double[size * size];
        Span<double> projected = stackalloc double[MaxBasis];
        for (var i = 0; i < draws; i++)
        {
            var row = Row(2 * i + kind);
            for (var j = 0; j < size; j++)
            {
                projected[j] = Dot(row, basis.AsSpan(j * _dimensions, _dimensions));
                for (var k = 0; k <= j; k++)
                {
                    covariance[j * size + k] += projected[j] * projected[k];
                }
            }
        }

        for (var j = 0; j < size; j++)
        {
            for (var k = 0; k <= j; k++)
            {
                var value = covariance[j * size + k] / (draws - 1) + (j == k ? Ridge : 0);
                covariance[j * size + k] = covariance[k * size + j] = value;
            }
        }

        return covariance;
    }

    // In standardized coordinates solve H G H = X, where X and G are position and score covariances.
    // H = G^(-1/2) (G^(1/2) X G^(1/2))^(1/2) G^(-1/2).
    private static SymmetricEigenDecomposition Solve(double[] positions, double[] scores, int size)
    {
        var score = Eigen(scores, size);
        var root = Root(score, inverse: false);
        var inverse = Root(score, inverse: true);
        var middle = Eigen(Congruence(root, positions, size), size);
        return Eigen(Congruence(inverse, Root(middle, inverse: false), size), size);
    }

    private static SymmetricEigenDecomposition Eigen(double[] values, int size)
    {
        var result = SymmetricEigenDecomposition.Create(new ReadOnlyTensorSpan<double>(values, [size, size]));
        foreach (var value in result.Eigenvalues)
        {
            if (!(value > 0 && double.IsFinite(value)))
            {
                throw new ArithmeticException("The reduced metric lost positive definiteness.");
            }
        }

        return result;
    }

    private static double[] Root(SymmetricEigenDecomposition eigen, bool inverse)
    {
        var size = eigen.Order;
        var vectors = eigen.GetEigenvectors();
        var result = new double[size * size];
        for (var i = 0; i < size; i++)
        {
            var root = Math.Sqrt(eigen.Eigenvalues[i]);
            var weight = inverse ? 1 / root : root;
            for (var j = 0; j < size; j++)
            {
                for (var k = 0; k <= j; k++)
                {
                    result[j * size + k] += weight * vectors[j, i] * vectors[k, i];
                    result[k * size + j] = result[j * size + k];
                }
            }
        }

        return result;
    }

    private static double[] Congruence(double[] a, double[] b, int size)
    {
        var result = new double[size * size];
        Span<double> row = stackalloc double[MaxBasis];
        for (var i = 0; i < size; i++)
        {
            for (var j = 0; j < size; j++)
            {
                row[j] = Dot(a.AsSpan(i * size, size), b.AsSpan(j * size, size));
            }

            for (var j = 0; j <= i; j++)
            {
                var value = Dot(row[..size], a.AsSpan(j * size, size));
                if (!double.IsFinite(value))
                {
                    throw new ArithmeticException("Nonfinite reduced product.");
                }

                result[j * size + i] = result[i * size + j] = value;
            }
        }

        return result;
    }

    private RankFit Truncate(ReadOnlySpan<double> diagonal, double[] basis, int size,
        SymmetricEigenDecomposition eigen, int rank)
    {
        var vectors = eigen.GetEigenvectors();
        var axes = new double[rank * _dimensions];
        Span<double> values = stackalloc double[LowRankMetric.MaxRank];
        var count = 0;
        var low = 0;
        var high = size - 1;
        while (count < rank && low <= high)
        {
            // Descending distance from one on a log scale. Prefer the smaller eigenvalue on ties.
            var index = eigen.Eigenvalues[low] * eigen.Eigenvalues[high] <= 1 ? low++ : high--;
            var value = eigen.Eigenvalues[index];
            if (value > 1 / Cutoff && value < Cutoff)
            {
                break;
            }

            if (value < 1e-4 || value > 1e4)
            {
                return new(null, size, RankStatus.NumericalFailure);
            }

            values[count] = value;
            for (var i = 0; i < size; i++)
            {
                for (var j = 0; j < _dimensions; j++)
                {
                    axes[count * _dimensions + j] += vectors[i, index] * basis[i * _dimensions + j];
                }
            }

            count++;
        }

        if (count == 0)
        {
            return new(null, size, RankStatus.BelowCutoff);
        }

        var metric = new LowRankMetric(diagonal, axes.AsSpan(0, count * _dimensions), values[..count]);
        // Reuse the scratch axes to validate the diagonal before installing the correction.
        metric.CopyDiagonal(axes.AsSpan(0, _dimensions));
        return new(metric, size, RankStatus.Applied);
    }
}
