// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.SignalProcessing;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class AutocovarianceBenchmarks
{
    private const int Length = 8192;
    private readonly double[] _x = new double[Length];
    private readonly double[] _destination = new double[Length];

    [Params(ConvolutionMethod.Direct, ConvolutionMethod.Fft, ConvolutionMethod.Auto)]
    public ConvolutionMethod Algorithm { get; set; }

    [Params(8, 128, 384, 512, 1024, Length - 1)]
    public int MaxLag { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        for (var i = 0; i < Length; i++)
        {
            _x[i] = (i & 1) == 0 ? 0.25 : -0.25;
        }

        Autocovariance();
        for (var lag = 0; lag <= MaxLag; lag++)
        {
            var expected = ((lag & 1) == 0 ? 1 : -1) * 0.0625 * (Length - lag) / Length;
            if (!(Math.Abs(_destination[lag] - expected) < 1e-12))
            {
                throw new InvalidOperationException("Incorrect lag product or divisor.");
            }
        }
    }

    [Benchmark]
    public void Autocovariance() => Signal.Autocovariance(_x, _destination, MaxLag, method: Algorithm);
}
