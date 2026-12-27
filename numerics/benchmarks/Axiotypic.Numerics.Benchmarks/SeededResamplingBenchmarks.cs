// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>Compares a continuous Philox stream with a separate stream per replicate on one or more workers.</summary>
[MemoryDiagnoser]
public class SeededResamplingBenchmarks
{
    private const int Iterations = 1_999;
    private readonly Philox _rng = new(729);
    private double[] _x = [];
    private double[] _y = [];

    [Params(32, 256)]
    public int Observations { get; set; }

    /// <summary>Gets or sets the most workers, or 0 for the overload that takes a generator.</summary>
    [Params(0, 1, 4, -1)]
    public int Workers { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var data = new Pcg64Dxsm(438);
        _x = new double[Observations];
        _y = new double[Observations];
        data.Fill(_x);
        data.Fill(_y);
    }

    [Benchmark]
    public double[] Means() => Workers == 0
        ? Bootstrap.Mean(_x, Iterations, _rng)
        : Bootstrap.Mean(_x, Iterations, 729, Workers);

    [Benchmark]
    public BootstrapResult MedianInterval() => Workers == 0
        ? Bootstrap.ConfidenceInterval(_x, Median, Iterations, _rng)
        : Bootstrap.ConfidenceInterval(_x, Median, Iterations, 729, Workers);

    [Benchmark]
    public PermutationTestResult Independent() => Workers == 0
        ? PermutationTest.TwoSample(_x, _y, Difference, Iterations, _rng)
        : PermutationTest.TwoSample(_x, _y, Difference, Iterations, 729, Workers);

    [Benchmark]
    public PermutationTestResult Pairings() => Workers == 0
        ? PermutationTest.Pairings(_x, _y, SpanPrimitives.PearsonCorrelation, Iterations, _rng)
        : PermutationTest.Pairings(_x, _y, SpanPrimitives.PearsonCorrelation, Iterations, 729, Workers);

    private static double Median(ReadOnlySpan<double> sample) => SpanPrimitives.Median(sample);

    private static double Difference(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        SpanPrimitives.Mean(x) - SpanPrimitives.Mean(y);
}
