// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;
using Axiotypic.Statistics.FSharp;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class DecimalMeanBenchmarks
{
    private readonly decimal[] _values = Enumerable.Repeat(1.0000000000000001m, 1024).ToArray();

    [Benchmark(Baseline = true)]
    public decimal Raw() => Stats.Mean<decimal>(_values.AsSpan());

    [Benchmark]
    public decimal WithMeasure() => Measured.meanDecimal(_values);
}
