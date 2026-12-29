// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class SeriesAllocationBenchmarks
{
    private Series<double> _source = null!;

    [Params(128, 1_024, 8_192, 16_384, 131_072)]
    public int Length { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _source = Series.Create(Length, 1.5);
    }

    [Benchmark]
    public Series<double> CreateUninitialized() => Series.CreateUninitialized<double>(Length);

    [Benchmark]
    public Series<double> CreateWithScalar() => Series.Create(Length, 1.5);

    [Benchmark]
    public Series<double> MultiplyByScalar() => _source.Multiply(2.0);

    [Benchmark]
    public Series<bool> GreaterThanScalar() => _source.GreaterThan(1.0);
}
