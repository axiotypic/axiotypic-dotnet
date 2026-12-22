// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
public class NaIntOperatorBenchmarks
{
    private readonly int[] _integers = Enumerable.Range(1, 1_024).ToArray();
    private NaInt<int>[] _wrapped = [];

    [GlobalSetup]
    public void Setup()
    {
        // Keep every operand present so each iteration performs all three operations.
        _wrapped = Array.ConvertAll(_integers, NaInt<int>.FromValue);
    }

    [Benchmark(Baseline = true)]
    public int Int32Arithmetic()
    {
        var total = 0;
        foreach (var value in _integers)
        {
            total += (value - 1) * 3;
        }

        return total;
    }

    [Benchmark]
    public NaInt<int> NaIntWithScalar()
    {
        NaInt<int> total = 0;
        foreach (var value in _wrapped)
        {
            total += (value - 1) * 3;
        }

        return total;
    }

    [Benchmark]
    public NaInt<int> NaIntWithNaInt()
    {
        NaInt<int> offset = 1;
        NaInt<int> factor = 3;
        NaInt<int> total = 0;
        foreach (var value in _wrapped)
        {
            total += (value - offset) * factor;
        }

        return total;
    }
}
