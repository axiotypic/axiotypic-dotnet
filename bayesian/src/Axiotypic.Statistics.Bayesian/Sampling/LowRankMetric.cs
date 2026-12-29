// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

// Only the trial in bayesian/benchmarks/NutsComparison/Rank.md uses this. W = S (I + U (Λ - I) Uᵀ) S is inverse mass. S is diagonal and U has orthonormal
// columns. Store each column contiguously. The ordinary diagonal path represents rank zero exactly.
internal sealed class LowRankMetric
{
    internal const int MaxRank = 4;
    private readonly double[] _scale;
    private readonly double[] _axes;
    private readonly double[] _values;
    private readonly double[] _momentum;

    internal LowRankMetric(ReadOnlySpan<double> diagonal, ReadOnlySpan<double> axes, ReadOnlySpan<double> values)
    {
        if (diagonal.IsEmpty || values.IsEmpty || values.Length > Math.Min(diagonal.Length, MaxRank)
            || axes.Length != checked(diagonal.Length * values.Length))
        {
            throw new ArgumentException("Invalid low-rank metric dimensions.");
        }

        _axes = axes.ToArray();
        _values = values.ToArray();
        _momentum = new double[Rank];
        _scale = new double[diagonal.Length];
        for (var j = 0; j < diagonal.Length; j++)
        {
            _scale[j] = Math.Sqrt(diagonal[j]);
            if (!double.IsFinite(_scale[j]) || _scale[j] <= 0)
            {
                throw new InvalidOperationException("The diagonal scale must be finite and positive.");
            }
        }

        for (var k = 0; k < Rank; k++)
        {
            if (!double.IsFinite(values[k]) || values[k] <= 0)
            {
                throw new InvalidOperationException("The metric eigenvalues must be finite and positive.");
            }

            _momentum[k] = 1 / Math.Sqrt(values[k]) - 1;
            for (var l = 0; l <= k; l++)
            {
                var dot = 0.0;
                for (var j = 0; j < diagonal.Length; j++)
                {
                    dot += Axis(k)[j] * Axis(l)[j];
                }

                if (!double.IsFinite(dot) || Math.Abs(dot - (k == l ? 1 : 0)) > 1e-9)
                {
                    throw new InvalidOperationException("The metric directions must be orthonormal.");
                }
            }
        }
    }

    internal int Rank => _values.Length;
    internal int Dimensions => _scale.Length;
    internal int StorageBytes => sizeof(double) * (_scale.Length + _axes.Length + 2 * Rank);
    internal ReadOnlySpan<double> Eigenvalues => _values;

    private ReadOnlySpan<double> Axis(int k) => _axes.AsSpan(k * Dimensions, Dimensions);

    internal bool SameAs(LowRankMetric? other) => other is not null && _scale.AsSpan().SequenceEqual(other._scale)
        && _axes.AsSpan().SequenceEqual(other._axes) && _values.AsSpan().SequenceEqual(other._values);

    // Keep the actual diagonal available to the in-process comparison even when W is not diagonal.
    internal void CopyDiagonal(Span<double> diagonal)
    {
        for (var j = 0; j < Dimensions; j++)
        {
            var factor = 1.0;
            for (var k = 0; k < Rank; k++)
            {
                var u = Axis(k)[j];
                factor += (_values[k] - 1) * u * u;
            }

            diagonal[j] = _scale[j] * (factor * _scale[j]);
            if (!double.IsFinite(diagonal[j]) || diagonal[j] <= 0)
            {
                throw new InvalidOperationException("The corrected inverse mass is outside the finite positive range.");
            }
        }
    }

    internal void Velocity(ReadOnlySpan<double> momentum, Span<double> velocity)
    {
        for (var j = 0; j < Dimensions; j++)
        {
            velocity[j] = _scale[j] * momentum[j];
        }

        Transform(velocity, refresh: false);
        for (var j = 0; j < Dimensions; j++)
        {
            velocity[j] *= _scale[j];
        }
    }

    // Transform a standard normal by the inverse square root on the subspace, then divide by S.
    internal void Momentum(Span<double> normal)
    {
        Transform(normal, refresh: true);
        for (var j = 0; j < Dimensions; j++)
        {
            normal[j] /= _scale[j];
        }
    }

    private void Transform(Span<double> vector, bool refresh)
    {
        Span<double> correction = stackalloc double[MaxRank];
        for (var k = 0; k < Rank; k++)
        {
            var axis = Axis(k);
            var dot = 0.0;
            for (var j = 0; j < axis.Length; j++)
            {
                dot += axis[j] * vector[j];
            }

            correction[k] = dot * (refresh ? _momentum[k] : _values[k] - 1);
        }

        for (var k = 0; k < Rank; k++)
        {
            var axis = Axis(k);
            for (var j = 0; j < axis.Length; j++)
            {
                vector[j] += axis[j] * correction[k];
            }
        }
    }

    // pᵀ W p / 2. Use the same projections as the drift without a dimension-sized temporary.
    internal double Kinetic(ReadOnlySpan<double> momentum)
    {
        var energy = 0.0;
        for (var j = 0; j < Dimensions; j++)
        {
            var value = _scale[j] * momentum[j];
            energy += (0.5 * value) * value;
        }

        for (var k = 0; k < Rank; k++)
        {
            var axis = Axis(k);
            var dot = 0.0;
            for (var j = 0; j < axis.Length; j++)
            {
                dot += axis[j] * (_scale[j] * momentum[j]);
            }

            energy += (0.5 * dot) * ((_values[k] - 1) * dot);
        }

        return energy;
    }
}
