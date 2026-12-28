// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class InterpolationBenchmarks
{
    private double[] _x = [];
    private double[] _y = [];
    private double[] _points = [];
    private double[] _shuffled = [];
    private double[] _midpoints = [];
    private double[] _distant = [];
    private double[] _closed = [];
    private double[] _results = [];
    private Interpolation _linear = null!;
    private Interpolation _spline = null!;
    private Interpolation _pchip = null!;
    private SavitzkyGolay _smooth = null!;
    private SavitzkyGolay _derivative = null!;
    private Interpolation _alternating = null!;
    private Interpolation _periodic = null!;
    private Interpolation _rising = null!;
    private double[] _signal = [];
    private readonly int _windowLength = 31;

    [Params(128, 4096)]
    public int Length { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(946);
        _x = new double[Length];
        _y = new double[Length];
        _points = new double[Length];
        _shuffled = new double[Length];
        _results = new double[Length];
        _signal = new double[Length];
        for (var i = 0; i < Length; i++)
        {
            _x[i] = i + 0.25 * rng.NextDouble();
            _y[i] = Math.Sin(_x[i] / 8);
            _signal[i] = Math.Sin(i / 8.0) + 0.05 * Math.Cos(i * 1.3);
            _points[i] = i + 0.5;
            _shuffled[i] = 1 + (Length - 2) * rng.NextDouble();
        }

        _points[^1] = _x[^1];
        _linear = FitLinear();
        _spline = FitSpline();
        _pchip = FitPchip();
        _alternating = Interpolation.Linear([.. Enumerable.Range(0, Length + 1).Select(i => (double)i)],
            [.. Enumerable.Range(0, Length + 1).Select(i => i % 2 == 0 ? 1.0 : -1)]);
        _midpoints = [.. Enumerable.Range(0, Length).Select(i => i + 0.5)];
        _closed = [.. _y[..^1], _y[0]];
        _periodic = FitPeriodicSpline();
        _distant = [.. _points.Select(x => x + 100 * Length)];
        _rising = Interpolation.Pchip(_x, [.. _x.Select(x => x / (x + Length))]);
        _smooth = CreateSavitzkyGolay();
        _derivative = SavitzkyGolay.Create(_windowLength, 3, derivative: 1, delta: 0.125);
    }

    [Benchmark]
    public Interpolation FitLinear() => Interpolation.Linear(_x, _y);

    [Benchmark]
    public Interpolation FitSpline() => Interpolation.CubicSpline(_x, _y);

    [Benchmark]
    public Interpolation FitPchip() => Interpolation.Pchip(_x, _y);

    [Benchmark]
    public Interpolation FitPeriodicSpline() =>
        Interpolation.CubicSpline(_x, _closed, SplineBoundaryCondition.Periodic);

    [Benchmark]
    public Interpolation FitAkima() => Interpolation.Akima(_x, _y);

    [Benchmark]
    public void EvaluateLinear() => _linear.Evaluate(_points, _results);

    [Benchmark]
    public void EvaluateSpline() => _spline.Evaluate(_points, _results);

    [Benchmark]
    public void EvaluatePchip() => _pchip.Evaluate(_points, _results);

    [Benchmark]
    public void EvaluateSplineRandom() => _spline.Evaluate(_shuffled, _results);

    [Benchmark]
    public void EvaluateLinearZeros() => _alternating.Evaluate(_midpoints, _results);

    [Benchmark]
    public void DifferentiateSpline() => _spline.Derivative(_points, _results);

    [Benchmark]
    public double IntegrateSpline() => _spline.Integral(_spline.Start, _spline.End);

    [Benchmark]
    public void EvaluatePeriodicSpline() => _periodic.Evaluate(_distant, _results, Extrapolation.Periodic);

    [Benchmark]
    public Range<double>[] SolvePchip() => _rising.Solve(0.3);

    [Benchmark]
    public void SimpleMovingAverage() => MovingAverage.Simple(_signal, _windowLength, _results);

    [Benchmark]
    public void ExponentialMovingAverage() => MovingAverage.Exponential(_signal, 0.125, _results);

    [Benchmark]
    public SavitzkyGolay CreateSavitzkyGolay() => SavitzkyGolay.Create(_windowLength, 3);

    [Benchmark]
    public double[] FitAndSmooth() => SavitzkyGolay.Filter(_signal, _windowLength, 3);

    [Benchmark]
    public void Smooth() => _smooth.Filter(_signal, _results);

    [Benchmark]
    public void Differentiate() => _derivative.Filter(_signal, _results);

    [Benchmark]
    public void SmoothMirror() => _smooth.Filter(_signal, _results, SavitzkyGolayMode.Mirror);
}
