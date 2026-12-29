// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class SeriesValueBenchmarks
{
    private readonly int _integer = 42;
    private readonly double _number = 42.5;

    [Benchmark]
    public SeriesValue FromInt32() => SeriesValue.FromValue(_integer);

    [Benchmark]
    public SeriesValue FromDouble() => SeriesValue.FromValue(_number);
}
