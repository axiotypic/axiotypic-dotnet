// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>Steady-state cost of validating and applying one precomputed gradient.</summary>
[MemoryDiagnoser]
[GenericTypeArguments(typeof(float))]
[GenericTypeArguments(typeof(double))]
public class StochasticOptimizerBenchmarks<T> where T : struct, IFloatingPointIeee754<T>
{
    private T[] _gradient = [];
    private OptimizerState<T> _sgd = null!;
    private OptimizerState<T> _momentum = null!;
    private OptimizerState<T> _adam = null!;
    private OptimizerState<T> _clipped = null!;

    [Params(128, 16384)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var start = new T[Count];
        _gradient = new T[Count];
        var rng = new Pcg64Dxsm(175);
        for (var i = 0; i < Count; i++)
        {
            _gradient[i] = T.CreateChecked(rng.NextDouble() - 0.5);
        }

        _sgd = Optimizers.Sgd(0.001).Start<T>(start);
        _momentum = Optimizers.Sgd(0.001, momentum: 0.9).Start<T>(start);
        _adam = Optimizers.Adam().Start<T>(start);
        _clipped = _adam.Copy();
        var norm = _clipped.Step(_gradient, maxGradientNorm: 1);
        if (!double.IsFinite(norm) || norm <= 1)
        {
            throw new InvalidOperationException("The gradient norm must be finite and exceed the clipping threshold.");
        }

        var g = double.CreateChecked(_gradient[0]) / norm;
        var expected = -0.001 * g / (Math.Abs(g) + 1e-8);
        BenchmarkCheck.Near(expected, double.CreateChecked(_clipped.Parameters[0]), 1e-10);
    }

    [Benchmark] public double Sgd() => _sgd.Step(_gradient);
    [Benchmark] public double Momentum() => _momentum.Step(_gradient);
    [Benchmark] public double Adam() => _adam.Step(_gradient);
    [Benchmark] public double ClippedAdam() => _clipped.Step(_gradient, maxGradientNorm: 1);
}
