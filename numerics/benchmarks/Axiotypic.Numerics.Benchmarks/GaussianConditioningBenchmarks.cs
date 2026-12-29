// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>One call runs every update of a sequence. Each starts from the covariance that the last returned.</summary>
[MemoryDiagnoser]
[MinColumn, MedianColumn, MaxColumn]
public class GaussianConditioningBenchmarks
{
    private ConditioningSequence _sequence = null!;

    [Params(1, 2, 4, 12)]
    public int States { get; set; }

    [Params(24, 60, 120, 240)]
    public int Periods { get; set; }

    [Params(false, true)]
    public bool Gaps { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _sequence = new ConditioningSequence(States, Periods, Gaps);
        _sequence.Check();
    }

    [Benchmark(Baseline = true)]
    public double Full() => _sequence.Run(covarianceOnly: false).LogDensity;

    [Benchmark]
    public double CovarianceOnly() => _sequence.Run(covarianceOnly: true).Covariance[0, 0];
}
