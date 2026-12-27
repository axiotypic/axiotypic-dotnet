// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.Sampling;

// Stan's expanding warm-up windows and diagonal regularization. From 151 to 199 iterations Stan ends a window
// after 25 transitions and leaves the rest, sometimes a single one, to a second. Here one window covers them all.
// https://mc-stan.org/docs/reference-manual/mcmc.html
// https://github.com/stan-dev/stan/blob/develop/src/stan/mcmc/var_adaptation.hpp
internal sealed class MassAdaptation
{
    private readonly int _initial;
    private readonly int _last;
    private readonly Moments _positions;
    private readonly Moments? _gradients;
    private int _end;
    private int _count;

    internal MassAdaptation(int coordinateCount, int iterations, bool fisher = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 20);
        _initial = iterations < 150 ? 3 * iterations / 20 : 75;
        _last = iterations - (iterations < 150 ? iterations / 10 : 50);
        _end = iterations < 150 ? _last : WindowEnd(_initial, 25);
        _positions = new(coordinateCount);
        _gradients = fisher ? new(coordinateCount) : null;
    }

    internal int Updates { get; private set; }

    // Absorb the remainder if it cannot accommodate the next doubled window.
    private int WindowEnd(int start, long length)
        => start + 3 * length > _last ? _last : start + (int)length;

    internal double[]? Observe(int iteration, ReadOnlySpan<double> position, ReadOnlySpan<double> gradient)
    {
        if (iteration <= _initial || iteration > _last)
        {
            return null;
        }

        _count++;
        _positions.Add(position, _count);
        _gradients?.Add(gradient, _count);

        if (iteration != _end)
        {
            return null;
        }

        var inverseMass = new double[_positions.SumSquares.Length];
        var weight = _count / (_count + 5.0);
        for (var j = 0; j < inverseMass.Length; j++)
        {
            // With kinetic energy pᵀ W p / 2, W estimates position variance directly.
            var squares = _positions.SumSquares[j];
            var estimate = _gradients is { } gradients
                ? FisherEstimate(squares, gradients.SumSquares[j], _count)
                : squares / (_count - 1);
            inverseMass[j] = weight * estimate + 0.005 / (_count + 5.0);
            if (!double.IsFinite(inverseMass[j]) || inverseMass[j] <= 0)
            {
                throw new InvalidOperationException($"Invalid adapted inverse mass at coordinate {j}.");
            }
        }

        Updates++;
        _end = WindowEnd(iteration, 2L * _count);
        _count = 0;
        _positions.Reset();
        _gradients?.Reset();
        return inverseMass;
    }

    // Seyboldt, Carlson and Carpenter, equation 6, https://arxiv.org/abs/2603.18845.
    // The two sample divisors cancel. Take roots first so the squared ratio need not be representable.
    internal static double FisherEstimate(double positionSquares, double gradientSquares, int count)
    {
        if (!double.IsFinite(positionSquares) || !double.IsFinite(gradientSquares)
            || positionSquares < 0 || gradientSquares < 0)
        {
            return double.NaN; // The caller reports the coordinate before installing the metric.
        }

        // A constant position or score gives no scale information. Use the control for this coordinate.
        return positionSquares == 0 || gradientSquares == 0
            ? positionSquares / (count - 1)
            : Math.Sqrt(positionSquares) / Math.Sqrt(gradientSquares);
    }

    private readonly struct Moments(int dimensions)
    {
        private readonly double[] _mean = new double[dimensions];
        internal double[] SumSquares { get; } = new double[dimensions];

        // Welford (1962), https://doi.org/10.1080/00401706.1962.10490022.
        internal void Add(ReadOnlySpan<double> values, int count)
        {
            for (var j = 0; j < _mean.Length; j++)
            {
                var delta = values[j] - _mean[j];
                _mean[j] += delta / count;
                SumSquares[j] = Math.FusedMultiplyAdd(delta, values[j] - _mean[j], SumSquares[j]);
            }
        }

        internal void Reset()
        {
            Array.Clear(_mean);
            Array.Clear(SumSquares);
        }
    }
}
