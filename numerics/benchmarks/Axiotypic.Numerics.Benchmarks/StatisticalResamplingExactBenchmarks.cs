// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class StatisticalResamplingExactBenchmarks
{
    private readonly double[] _x = new double[256];
    private readonly double[] _y = new double[256];
    private readonly Pcg64Dxsm _rng = new(729);

    [GlobalSetup]
    public void Setup()
    {
        var data = new Pcg64Dxsm(438);
        data.Fill(_x);
        data.Fill(_y);
    }

    [Benchmark]
    [Arguments(32)]
    [Arguments(256)]
    public JackknifeResult JackknifeMean(int observations) =>
        Jackknife.Estimate(_x.AsSpan(0, observations), SpanPrimitives.Mean);

    [Benchmark]
    public PermutationTestResult Independent() =>
        PermutationTest.TwoSample(_x.AsSpan(0, 6), _y.AsSpan(0, 6), Difference, 924, _rng);

    [Benchmark]
    public PermutationTestResult Paired() =>
        PermutationTest.Paired(_x.AsSpan(0, 10), _y.AsSpan(0, 10), Difference, 1024, _rng);

    [Benchmark]
    public PermutationTestResult Pairings() =>
        PermutationTest.Pairings(_x.AsSpan(0, 6), _y.AsSpan(0, 6), SpanPrimitives.PearsonCorrelation, 720, _rng);

    private static double Difference(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        SpanPrimitives.Mean(x) - SpanPrimitives.Mean(y);
}
