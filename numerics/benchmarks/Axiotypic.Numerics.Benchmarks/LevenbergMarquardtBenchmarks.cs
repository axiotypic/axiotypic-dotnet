// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class LevenbergMarquardtBenchmarks
{
    private readonly double[] _start = [1.1, 0.3, 0];
    private double[] _time = [];
    private double[] _observed = [];
    private ResidualJacobian _analytic = null!;
    private ResidualFunction _numerical = null!;

    [Params(32, 512)]
    public int Observations { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _time = new double[Observations];
        _observed = new double[Observations];
        for (var i = 0; i < Observations; i++)
        {
            var t = 5.0 * i / (Observations - 1);
            _time[i] = t;
            _observed[i] = 3.2 * Math.Exp(-0.8 * t) - 0.4 + 0.002 * Math.Sin(17 * t + 0.25);
        }

        _analytic = ExponentialDecay;
        _numerical = (point, residuals) => ExponentialDecay(point, residuals, []);
        if (!AnalyticJacobian().Converged || !CentralDifferences().Converged)
        {
            throw new InvalidOperationException("Both exponential decay fits must converge.");
        }
    }

    [Benchmark]
    public LevenbergMarquardtResult AnalyticJacobian() => LevenbergMarquardt.Minimize(_analytic, _start, Observations);

    [Benchmark]
    public LevenbergMarquardtResult CentralDifferences() => LevenbergMarquardt.Minimize(_numerical, _start, Observations);

    private void ExponentialDecay(ReadOnlySpan<double> point, Span<double> residuals, Span<double> jacobian)
    {
        for (var i = 0; i < _time.Length; i++)
        {
            var t = _time[i];
            var basis = Math.Exp(-point[1] * t);
            residuals[i] = point[0] * basis + point[2] - _observed[i];
            if (!jacobian.IsEmpty)
            {
                jacobian[3 * i] = basis;
                jacobian[3 * i + 1] = -point[0] * t * basis;
                jacobian[3 * i + 2] = 1;
            }
        }
    }
}
