// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class SumCompensationBenchmarks
{
    private double[] _values = [];

    [Params(10, 50, 500)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _values = Enumerable.Range(1, Count).Select(i => 1.0 / i).ToArray();
    }

    [Benchmark(Baseline = true)]
    public double None() => Sequence.SumChecked(_values, SummationCompensation.None);

    [Benchmark]
    public double KahanBabushkaNeumaier() =>
        Sequence.SumChecked(_values, SummationCompensation.KahanBabushkaNeumaier);
}
