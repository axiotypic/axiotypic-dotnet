// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian.Sampling;

internal enum MassAdaptationMode
{
    Position,
    WindowedFisher,
    DiscountedFisher,
    SmoothFisher,
}

// The comparison chooses exp(-2/t) to give roughly 200 effective observations after 375 updates.
// See bayesian/benchmarks/NutsComparison/Schedule.md. The two sums are shared by every coordinate.
internal readonly record struct MomentWeights(double Decay, double Total, double SumSquares)
{
    internal double EffectiveCount => Total * Total / SumSquares;
    internal double VarianceDivisor => Total - SumSquares / Total;

    internal MomentWeights Discount(int observation)
    {
        var decay = Math.Exp(-2.0 / observation);
        return new(decay, decay * Total + 1, decay * decay * SumSquares + 1);
    }
}

// Stan's expanding warm-up windows and diagonal regularization. From 151 to 199 iterations Stan ends a window
// after 25 transitions and leaves the rest, sometimes a single one, to a second. Here one window covers them all.
// https://mc-stan.org/docs/reference-manual/mcmc.html
// https://github.com/stan-dev/stan/blob/develop/src/stan/mcmc/var_adaptation.hpp
internal sealed class MassAdaptation
{
    private readonly int _initial;
    private readonly int _last;
    private readonly bool _discount;
    private readonly bool _smooth;
    private readonly Moments _positions;
    private readonly Moments? _gradients;
    private MomentWeights _weights;
    private int _end;
    private int _windowCount;

    internal MassAdaptation(int coordinateCount, int iterations, MassAdaptationMode mode = MassAdaptationMode.Position)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 20);
        _initial = iterations < 150 ? 3 * iterations / 20 : 75;
        _last = iterations - (iterations < 150 ? iterations / 10 : 50);
        _end = iterations < 150 ? _last : WindowEnd(_initial, 25);
        _discount = mode is MassAdaptationMode.DiscountedFisher or MassAdaptationMode.SmoothFisher;
        _smooth = mode == MassAdaptationMode.SmoothFisher;
        _positions = new(coordinateCount, _discount);
        _gradients = mode == MassAdaptationMode.Position ? null : new(coordinateCount, _discount);
    }

    internal int Updates { get; private set; }
    internal bool RestartStep { get; private set; }

    // Absorb the remainder if it cannot accommodate the next doubled window.
    private int WindowEnd(int start, long length)
        => start + 3 * length > _last ? _last : start + (int)length;

    internal double[]? Observe(int iteration, ReadOnlySpan<double> position, ReadOnlySpan<double> gradient)
    {
        RestartStep = false;
        if (iteration <= _initial || iteration > _last)
        {
            return null;
        }

        _windowCount++;
        _weights = _discount ? _weights.Discount(iteration - _initial) : new(1, _windowCount, _windowCount);
        _positions.Add(position, _weights);
        _gradients?.Add(gradient, _weights);

        // Start smooth updates only once the first full window has supplied a scale.
        RestartStep = iteration == _end;
        if (!RestartStep && (!_smooth || Updates == 0))
        {
            return null;
        }

        var inverseMass = new double[_positions.SumSquares.Length];
        var count = _discount ? _weights.EffectiveCount : _windowCount;
        var divisor = _weights.VarianceDivisor;
        var weight = count / (count + 5.0);
        for (var j = 0; j < inverseMass.Length; j++)
        {
            // With kinetic energy pᵀ W p / 2, W estimates position variance directly.
            var squares = _positions.SumSquares[j];
            var estimate = _gradients is { } gradients
                ? FisherEstimate(squares, gradients.SumSquares[j], divisor)
                : squares / divisor;
            inverseMass[j] = weight * estimate + 0.005 / (count + 5.0);
            if (!double.IsFinite(inverseMass[j]) || inverseMass[j] <= 0)
            {
                throw new InvalidOperationException($"Invalid adapted inverse mass at coordinate {j}.");
            }
        }

        Updates++;
        if (RestartStep)
        {
            _end = WindowEnd(iteration, 2L * _windowCount);
            _windowCount = 0;
            if (!_discount)
            {
                _positions.Reset();
                _gradients?.Reset();
            }
        }

        return inverseMass;
    }

    // Seyboldt, Carlson and Carpenter, equation 6, https://arxiv.org/abs/2603.18845.
    // The two sample divisors cancel. Take roots first so the squared ratio need not be representable.
    internal static double FisherEstimate(double positionSquares, double gradientSquares, double varianceDivisor)
    {
        if (!double.IsFinite(positionSquares) || !double.IsFinite(gradientSquares)
            || positionSquares < 0 || gradientSquares < 0)
        {
            return double.NaN; // The caller reports the coordinate before installing the metric.
        }

        // A constant position or score gives no scale information. Use the control for this coordinate.
        return positionSquares == 0 || gradientSquares == 0
            ? positionSquares / varianceDivisor
            : Math.Sqrt(positionSquares) / Math.Sqrt(gradientSquares);
    }

    internal readonly struct Moments(int dimensions, bool center)
    {
        private readonly double[]? _origin = center ? new double[dimensions] : null;
        private readonly double[] _mean = new double[dimensions];
        internal double[] SumSquares { get; } = new double[dimensions];
        internal double Mean(int coordinate) => (_origin?[coordinate] ?? 0) + _mean[coordinate];

        // Welford (1962), https://doi.org/10.1080/00401706.1962.10490022.
        internal void Add(ReadOnlySpan<double> values, MomentWeights weights)
        {
            // Discounted histories can span many windows. Accumulate deviations from the first value.
            if (_origin is not null && weights.Total == 1)
            {
                values.CopyTo(_origin);
            }

            for (var j = 0; j < _mean.Length; j++)
            {
                var value = _origin is null ? values[j] : values[j] - _origin[j];
                var delta = value - _mean[j];
                _mean[j] += delta / weights.Total;
                SumSquares[j] = Math.FusedMultiplyAdd(delta, value - _mean[j], weights.Decay * SumSquares[j]);
            }
        }

        internal void Reset()
        {
            Array.Clear(_mean);
            Array.Clear(SumSquares);
        }
    }
}
