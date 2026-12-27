// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;

namespace Axiotypic.Bayesian.Sampling;

internal enum MassAdaptationMode
{
    Position,
    WindowedFisher,
    DiscountedFisher,
    SmoothFisher,
    LowRankFisher,
}

// Only the benchmark replay requests setup timings and allocation counts.
internal readonly record struct MetricSetup(int Draws, int BasisSize, int Rank, RankStatus Status,
    int BufferBytes, int MetricBytes, long AllocatedBytes, double Microseconds, double[] Diagonal, double[] Eigenvalues);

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
    private readonly double[] _mean;
    private readonly double[] _sumSquares;
    private readonly FisherMoments[]? _fisher;
    private readonly FisherWindow? _window;
    private readonly Action<MetricSetup>? _report;
    private readonly bool _discount;
    private readonly bool _smooth;
    private MomentWeights _weights;
    private int _end;
    private int _count;

    internal MassAdaptation(int coordinateCount, int iterations, MassAdaptationMode mode = MassAdaptationMode.Position,
        Action<MetricSetup>? report = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 20);
        _initial = iterations < 150 ? 3 * iterations / 20 : 75;
        _last = iterations - (iterations < 150 ? iterations / 10 : 50);
        _end = iterations < 150 ? _last : WindowEnd(_initial, 25);
        _report = report;
        _window = mode == MassAdaptationMode.LowRankFisher ? new FisherWindow(coordinateCount) : null;
        _discount = mode is MassAdaptationMode.DiscountedFisher or MassAdaptationMode.SmoothFisher;
        _smooth = mode == MassAdaptationMode.SmoothFisher;
        var useFisher = mode != MassAdaptationMode.Position;
        _mean = useFisher ? [] : new double[coordinateCount];
        _sumSquares = useFisher ? [] : new double[coordinateCount];
        _fisher = useFisher ? new FisherMoments[coordinateCount] : null;
    }

    internal LowRankMetric? Correction { get; private set; }
    internal bool RestartStep { get; private set; }
    internal int Updates { get; private set; }

    // Absorb the remainder if it cannot accommodate the next doubled window.
    private int WindowEnd(int start, long length)
        => start + 3 * length > _last ? _last : start + (int)length;

    internal double[]? Observe(int iteration, LeapfrogState selected) =>
        Observe(iteration, selected.Position, _fisher is null ? default : selected.Gradient);

    internal double[]? Observe(int iteration, ReadOnlySpan<double> position, ReadOnlySpan<double> gradient = default)
    {
        RestartStep = false;
        if (iteration <= _initial || iteration > _last)
        {
            return null;
        }

        _count++;
        if (_fisher is not null)
        {
            _window?.Add(position, gradient);
            _weights = _discount ? _weights.Discount(iteration - _initial) : new(1, _count, _count);
            for (var j = 0; j < _fisher.Length; j++)
            {
                _fisher[j].Add(position[j], gradient[j], _weights);
            }
        }
        else
        {
            // Welford (1962), https://doi.org/10.1080/00401706.1962.10490022.
            for (var j = 0; j < _mean.Length; j++)
            {
                var delta = position[j] - _mean[j];
                _mean[j] += delta / _count;
                _sumSquares[j] = Math.FusedMultiplyAdd(delta, position[j] - _mean[j], _sumSquares[j]);
            }
        }

        RestartStep = iteration == _end;
        if (!RestartStep && (!_smooth || Updates == 0))
        {
            return null;
        }

        var before = _report is null ? 0 : GC.GetAllocatedBytesForCurrentThread();
        var clock = _report is null ? 0 : Stopwatch.GetTimestamp();
        var inverseMass = new double[_fisher?.Length ?? _mean.Length];
        var count = _discount ? _weights.EffectiveCount : _count;
        var weight = count / (count + 5.0);
        for (var j = 0; j < inverseMass.Length; j++)
        {
            // With kinetic energy pᵀ W p / 2, W has units of position variance.
            var estimate = _fisher is null ? _sumSquares[j] / (_count - 1)
                : _fisher[j].EstimateWithDivisor(_weights.VarianceDivisor);
            inverseMass[j] = weight * estimate + 0.005 / (count + 5.0);
            if (!double.IsFinite(inverseMass[j]) || inverseMass[j] <= 0)
            {
                throw new InvalidOperationException($"Invalid adapted inverse mass at coordinate {j}.");
            }
        }

        var fit = _window?.Finish(inverseMass) ?? default;
        Correction = fit.Metric;
        _report?.Invoke(new(_count, fit.BasisSize, Correction?.Rank ?? 0, fit.Status, _window?.BufferBytes ?? 0,
            Correction?.StorageBytes ?? 0, GC.GetAllocatedBytesForCurrentThread() - before,
            Stopwatch.GetElapsedTime(clock).TotalMicroseconds, inverseMass,
            Correction is null ? [] : Correction.Eigenvalues.ToArray()));

        Updates++;
        if (!RestartStep)
        {
            return inverseMass;
        }

        _end = WindowEnd(iteration, 2L * _count);
        _count = 0;
        Array.Clear(_mean);
        Array.Clear(_sumSquares);
        if (_fisher is not null && !_discount)
        {
            Array.Clear(_fisher);
        }

        return inverseMass;
    }
}
