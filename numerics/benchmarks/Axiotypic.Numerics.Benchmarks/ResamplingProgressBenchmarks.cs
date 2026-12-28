// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>Measures the cost of counting completed draws, including a fresh monitor per call.</summary>
[MemoryDiagnoser]
public class ResamplingProgressBenchmarks
{
    private const int Draws = 1_999;
    private readonly double[] _x = new double[32];
    private readonly double[] _y = new double[32];

    [Params(1, 4)]
    public int Workers { get; set; }

    [Params(false, true)]
    public bool TrackProgress { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var data = new Pcg64Dxsm(438);
        data.Fill(_x);
        data.Fill(_y);
    }

    [Benchmark]
    public double[] Means() => TrackProgress
        ? Bootstrap.Mean(_x, new ResamplingProgress(), Draws, 729, Workers)
        : Bootstrap.Mean(_x, Draws, 729, Workers);

    [Benchmark]
    public PermutationTestResult Independent() => TrackProgress
        ? PermutationTest.TwoSample(_x, _y, Difference, new ResamplingProgress(), Draws, 729, Workers)
        : PermutationTest.TwoSample(_x, _y, Difference, Draws, 729, Workers);

    private static double Difference(ReadOnlySpan<double> x, ReadOnlySpan<double> y) =>
        Stats.Mean(x) - Stats.Mean(y);
}
