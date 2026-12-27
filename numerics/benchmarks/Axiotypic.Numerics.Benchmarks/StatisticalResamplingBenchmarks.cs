// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class StatisticalResamplingBenchmarks
{
    private const int Iterations = 999;
    private double[] _x = [];
    private double[] _y = [];
    private IRandomSource _rng = null!;

    [Params(32, 256)]
    public int Observations { get; set; }

    [Params(nameof(Pcg64Dxsm), nameof(Philox))]
    public string Generator { get; set; } = nameof(Pcg64Dxsm);

    [GlobalSetup]
    public void Setup()
    {
        var data = new Pcg64Dxsm(438);
        _x = new double[Observations];
        _y = new double[Observations];
        data.Fill(_x);
        data.Fill(_y);
        _rng = Generator == nameof(Philox) ? new Philox(729) : new Pcg64Dxsm(729);
    }

    [Benchmark]
    public double[] BootstrapMeans() => Bootstrap.Mean(_x, Iterations, _rng);

    [Benchmark]
    public double[] BootstrapReplicates() => Bootstrap.Replicates(_x, SpanPrimitives.Mean, Iterations, _rng);

    [Benchmark]
    public BootstrapResult Percentile() => Bootstrap.ConfidenceInterval(_x, SpanPrimitives.Mean, Iterations, _rng);

    [Benchmark]
    public BootstrapResult Basic() => Bootstrap.ConfidenceInterval(
        _x, SpanPrimitives.Mean, Iterations, _rng, method: BootstrapIntervalMethod.Basic);

    [Benchmark]
    public BootstrapResult BiasCorrectedAndAccelerated() => Bootstrap.ConfidenceInterval(
        _x, SpanPrimitives.Mean, Iterations, _rng, method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated);

    [Benchmark]
    public PermutationTestResult Independent() => PermutationTest.TwoSample(_x, _y, Difference, Iterations, _rng);

    [Benchmark]
    public PermutationTestResult Paired() => PermutationTest.Paired(_x, _y, Difference, Iterations, _rng);

    [Benchmark]
    public PermutationTestResult Pairings() =>
        PermutationTest.Pairings(_x, _y, SpanPrimitives.PearsonCorrelation, Iterations, _rng);

    private static double Difference(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        SpanPrimitives.Mean(x) - SpanPrimitives.Mean(y);
}
