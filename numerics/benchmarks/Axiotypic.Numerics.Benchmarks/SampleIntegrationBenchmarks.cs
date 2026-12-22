// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class SampleIntegrationBenchmarks
{
    private double[] _x = [];
    private double[] _y = [];
    private double[] _destination = [];
    private double _dx;

    [Params(129, 4097)]
    public int Samples { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _dx = Math.PI / (Samples - 1);
        _x = new double[Samples];
        _y = new double[Samples];
        _destination = new double[Samples];
        for (var i = 0; i < Samples; i++)
        {
            _x[i] = i * _dx;
            _y[i] = Math.Sin(_x[i]);
        }

        if (Math.Abs(Trapezoid() - 2) > 2e-4 || Math.Abs(Simpson() - 2) > 1e-8 ||
            Math.Abs(CumulativeTrapezoid() - 2) > 2e-4 || Math.Abs(CumulativeSimpson() - 2) > 1e-8)
        {
            throw new InvalidOperationException("The sampled integrals must approximate two.");
        }
    }

    [Benchmark]
    public double Trapezoid() => Integrate.Trapezoid(_y, _dx);

    [Benchmark]
    public double Simpson() => Integrate.Simpson(_y, _dx);

    [Benchmark]
    public double CumulativeTrapezoid()
    {
        Integrate.CumulativeTrapezoid(_y, _x, _destination);
        return _destination[^1];
    }

    [Benchmark]
    public double CumulativeSimpson()
    {
        Integrate.CumulativeSimpson(_y, _x, _destination);
        return _destination[^1];
    }
}
