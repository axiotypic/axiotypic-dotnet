// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.SignalProcessing;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class FourierBenchmarks
{
    private FourierPlan _complex = null!;
    private RealFourierPlan _real = null!;
    private Complex[] _input = [];
    private Complex[] _output = [];
    private double[] _signal = [];
    private double[] _restored = [];
    private Complex[] _spectrum = [];

    [Params(64, 1009, 1024, 16384)]
    public int Length { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _complex = FourierPlan.Create(Length);
        _real = RealFourierPlan.Create(Length);
        _input = new Complex[Length];
        _output = new Complex[Length];
        _signal = new double[Length];
        _restored = new double[Length];
        _spectrum = new Complex[_real.SpectrumLength];
        for (var i = 0; i < Length; i++)
        {
            var (sin, cos) = double.SinCosPi(6.0 * i / Length);
            _input[i] = new(cos, sin);
            _signal[i] = cos;
        }

        ComplexForward();
        RealForward();
        RealInverse();
        if (!(Complex.Abs(_output[3] - Length) < 1e-10 * Length &&
              Complex.Abs(_spectrum[3] - 0.5 * Length) < 1e-10 * Length))
        {
            throw new InvalidOperationException("Unexpected gain at the sinusoid frequency.");
        }

        for (var i = 0; i < Length; i++)
        {
            if (!(Math.Abs(_signal[i] - _restored[i]) < 1e-10))
            {
                throw new InvalidOperationException("The real transform did not round-trip.");
            }
        }
    }

    [Benchmark]
    public FourierPlan CreateComplexPlan() => FourierPlan.Create(Length);

    [Benchmark]
    public void ComplexForward() => _complex.Forward(_input, _output);

    [Benchmark]
    public void RealForward() => _real.Forward(_signal, _spectrum);

    [Benchmark]
    public void RealInverse() => _real.Inverse(_spectrum, _restored);
}
