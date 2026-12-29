// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.SignalProcessing;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class SignalBenchmarks
{
    private double[] _x = [];
    private double[] _y = [];
    private double[] _destination = [];

    [Params(ConvolutionMethod.Direct, ConvolutionMethod.Fft, ConvolutionMethod.Auto)]
    public ConvolutionMethod Algorithm { get; set; }

    [Params(64, 512, 768, 896, 1024, 4096, 8192)]
    public int Length { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _x = new double[Length];
        _y = new double[Length];
        _destination = new double[2 * Length - 1];
        for (var i = 0; i < Length; i++)
        {
            _x[i] = Math.Cos(0.17 * i) + Math.Sin(0.04 * i);
            _y[i] = Math.Sin(0.12 * i) - Math.Cos(0.25 * i);
        }

        // Spot-check the extremes and center with independent scalar sums.
        Convolve();
        var middle = 0.0;
        for (var i = 0; i < Length; i++)
        {
            middle += _x[i] * _y[Length - 1 - i];
        }

        BenchmarkCheck.Near(_x[0] * _y[0], _destination[0], 1e-9);
        BenchmarkCheck.Near(middle, _destination[Length - 1], 1e-9);
        BenchmarkCheck.Near(_x[^1] * _y[^1], _destination[^1], 1e-9);
        CorrelateShortKernel();
        BenchmarkCheck.Near(_x[0] * _y[16], _destination[0], 1e-9);
        BenchmarkCheck.Near(_x[^1] * _y[0], _destination[Length + 15], 1e-9);
    }

    [Benchmark]
    public void Convolve() => Signal.Convolve(_x, _y, _destination, method: Algorithm);

    [Benchmark]
    public void CorrelateShortKernel() => Signal.Correlate(_x, _y.AsSpan(0, 17), _destination, method: Algorithm);
}
