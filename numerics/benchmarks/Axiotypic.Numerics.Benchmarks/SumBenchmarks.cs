// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Statistics;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
[GenericTypeArguments(typeof(int))]
[GenericTypeArguments(typeof(long))]
[GenericTypeArguments(typeof(float))]
[GenericTypeArguments(typeof(double))]
public class SumBenchmarks<T> where T : struct, INumberBase<T>
{
    private T[] _array = [];
    private List<T> _collection = [];
    private IEnumerable<T> _enumerable = [];

    [Params(10, 50, 500)]
    public int Count { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _array = Enumerable.Range(1, Count).Select(T.CreateChecked).ToArray();
        _collection = [.. _array];
        _enumerable = Enumerate(_array);
    }

    [Benchmark(Baseline = true)]
    public T TensorSum() => TensorPrimitives.Sum<T>(_array);

    [Benchmark]
    public T SumArray() => Sequence.SumChecked(_array);

    [Benchmark]
    public T SumCollection() => Sequence.SumChecked(_collection);

    [Benchmark]
    public T SumEnumerable() => Sequence.SumChecked(_enumerable);

    // An array or list cast to IEnumerable<T> would still take the span path.
    private static IEnumerable<T> Enumerate(T[] values)
    {
        foreach (var value in values)
        {
            yield return value;
        }
    }
}
