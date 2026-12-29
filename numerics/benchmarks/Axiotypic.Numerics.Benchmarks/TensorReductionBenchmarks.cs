// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
[CategoriesColumn]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
public class TensorReductionBenchmarks
{
    private const int Batches = 4;
    private const int Channels = 32;
    private readonly double[] _output = new double[Batches * Channels];
    private int[] _counts = [];
    private int[] _interleavedCounts = [];
    private double[] _values = [];
    private double[] _interleavedValues = [];

    [Params(16, 1024)]
    public int Length { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var size = Batches * Channels * Length;
        _counts = new int[size];
        _interleavedCounts = new int[size];
        _values = new double[size];
        _interleavedValues = new double[size];
        var rng = new Pcg64Dxsm(239);
        for (var i = 0; i < size; i++)
        {
            var batch = i / (Channels * Length);
            var channel = i / Length % Channels;
            var j = ((batch * Length + i % Length) * Channels) + channel;
            _counts[i] = _interleavedCounts[j] = (i % 101) - 50;
            _values[i] = _interleavedValues[j] = rng.NextDouble() - 0.5;
        }
    }

    // A scalar baseline with the same exact widening as the SIMD Int32 mean.
    [Benchmark(Baseline = true), BenchmarkCategory("Int32Mean")]
    public void ScalarMean()
    {
        for (var i = 0; i < _output.Length; i++)
        {
            long sum = 0;
            foreach (var item in _counts.AsSpan(i * Length, Length))
            {
                sum += item;
            }

            _output[i] = (double)sum / Length;
        }
    }

    [Benchmark, BenchmarkCategory("Int32Mean")]
    public void ContiguousMean() =>
        TensorStatistics.Mean(_counts.AsReadOnlyTensorSpan([Batches, Channels, Length]), 2, _output);

    [Benchmark, BenchmarkCategory("Int32Mean")]
    public void StridedMean() =>
        TensorStatistics.Mean(_interleavedCounts.AsReadOnlyTensorSpan([Batches, Length, Channels]), 1, _output);

    [Benchmark(Baseline = true), BenchmarkCategory("Variance")]
    public void SpanVariance()
    {
        for (var i = 0; i < _output.Length; i++)
        {
            _output[i] = Stats.Variance(_values.AsSpan(i * Length, Length));
        }
    }

    [Benchmark, BenchmarkCategory("Variance")]
    public void ContiguousVariance() =>
        TensorStatistics.Variance(_values.AsReadOnlyTensorSpan([Batches, Channels, Length]), 2, _output);

    [Benchmark, BenchmarkCategory("Variance")]
    public void StridedVariance() =>
        TensorStatistics.Variance(_interleavedValues.AsReadOnlyTensorSpan([Batches, Length, Channels]), 1, _output);
}
