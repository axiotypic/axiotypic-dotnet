// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.DifferentialEquations;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class OdeBenchmarks
{
    private const int Steps = 256;
    private const double End = 8;
    private const double Step = End / Steps;
    private readonly double[] _initial = [1, 0];
    private readonly double[] _large = new double[128];
    private readonly double[] _times = new double[Steps];
    private readonly double[] _samples = new double[2 * Steps];
    private OdeOptions _options = null!;
    private OdeOptions _denseOptions = null!;
    private OdeOptions _eventOptions = null!;
    private OdeSolution _solution = null!;

    [Params(OdeMethod.Euler, OdeMethod.Midpoint, OdeMethod.RK4, OdeMethod.RK23, OdeMethod.RK45)]
    public OdeMethod Method { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _options = new OdeOptions
        {
            Method = Method,
            InitialStep = Method is OdeMethod.RK23 or OdeMethod.RK45 ? 0 : Step,
            RelativeTolerance = 1e-7,
            AbsoluteTolerance = 1e-10,
            DenseOutput = false,
        };
        _denseOptions = _options with { DenseOutput = true };
        _eventOptions = _options with { Events = [new OdeEvent(static (_, y) => y[0])] };
        for (var i = 0; i < _large.Length; i += 2)
        {
            _large[i] = 1;
        }

        for (var i = 0; i < Steps; i++)
        {
            _times[i] = (i + 0.5) * Step;
        }

        // Fixed and adaptive solvers perform different amounts of work.
        // Check the expected accuracy for each before measuring elapsed time.
        var (decayTolerance, oscillatorTolerance) = Method switch
        {
            OdeMethod.Euler => (6e-4, 0.14),
            OdeMethod.Midpoint => (4e-6, 0.0015),
            OdeMethod.RK4 => (4e-11, 2e-7),
            _ => (5e-8, 2e-6),
        };
        var decay = ScalarDecay();
        CheckSuccess(decay);
        CheckClose(Math.Exp(-4), decay.FinalValue, decayTolerance);

        _solution = DenseOscillator();
        var crossings = ZeroCrossings();
        foreach (var solution in new[] { Oscillator(), OscillatorBank(), _solution, crossings })
        {
            CheckSuccess(solution);
            CheckOscillators(End, solution.FinalState, oscillatorTolerance);
        }

        SampleDense();
        for (var i = 0; i < Steps; i++)
        {
            CheckOscillators(_times[i], _samples.AsSpan(2 * i, 2), oscillatorTolerance);
        }

        if (crossings.Events.Count != 3)
        {
            throw new InvalidOperationException("Expected three crossings of the position axis.");
        }

        for (var i = 0; i < crossings.Events.Count; i++)
        {
            CheckClose((i + 0.5) * Math.PI, crossings.Events[i].Time, Math.Min(oscillatorTolerance, 0.003));
        }
    }

    [Benchmark]
    public OdeSolution ScalarDecay() => Ode.Solve(static (_, y) => -0.5 * y, 0, 1, End, _options);

    [Benchmark]
    public OdeSolution Oscillator() => Ode.Solve(Rates, 0, _initial, End, _options);

    [Benchmark]
    public OdeSolution OscillatorBank() => Ode.Solve(Rates, 0, _large, End, _options);

    [Benchmark]
    public OdeSolution DenseOscillator() => Ode.Solve(Rates, 0, _initial, End, _denseOptions);

    [Benchmark]
    public OdeSolution ZeroCrossings() => Ode.Solve(Rates, 0, _initial, End, _eventOptions);

    [Benchmark]
    public void SampleDense() => _solution.Evaluate(_times, _samples);

    private static void Rates(double time, ReadOnlySpan<double> y, Span<double> dy)
    {
        for (var i = 0; i < y.Length; i += 2)
        {
            dy[i] = y[i + 1];
            dy[i + 1] = -y[i];
        }
    }

    private static void CheckSuccess(OdeSolution solution)
    {
        if (solution.Status != OdeStatus.Converged || solution.FinalTime != End)
        {
            throw new InvalidOperationException("The solve did not reach the requested endpoint.");
        }
    }

    private static void CheckOscillators(double time, ReadOnlySpan<double> state, double tolerance)
    {
        var (sin, cos) = Math.SinCos(time);
        for (var i = 0; i < state.Length; i += 2)
        {
            CheckClose(cos, state[i], tolerance);
            CheckClose(-sin, state[i + 1], tolerance);
        }
    }

    private static void CheckClose(double expected, double actual, double tolerance)
    {
        if (!(Math.Abs(expected - actual) <= tolerance))
        {
            throw new InvalidOperationException("The result differs from the analytical solution.");
        }
    }
}
