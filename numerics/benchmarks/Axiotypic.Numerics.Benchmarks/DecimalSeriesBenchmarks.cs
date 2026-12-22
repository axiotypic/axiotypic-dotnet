// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Numerics.FSharp;
using Axiotypic.Numerics.Serialization;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;

namespace Axiotypic.Numerics.Benchmarks;

[MemoryDiagnoser]
[GenericTypeArguments(typeof(double))]
[GenericTypeArguments(typeof(decimal))]
public class DecimalSeriesBenchmarks<T> where T : struct, INumber<T>
{
    private const int Count = 1024;
    private readonly Consumer _consumer = new();
    private readonly Series<T> _values = Series.Create(Count, T.CreateChecked(42.5m));
    private DataFrame _frame = null!;
    private byte[] _json = null!;

    [GlobalSetup]
    public void Setup()
    {
        _frame = [_values];
        _json = Serialize();
    }

    [Benchmark]
    public void Typed()
    {
        foreach (ref readonly var value in _values.AsReadOnlySpan())
        {
            _consumer.Consume(in value);
        }
    }

    [Benchmark]
    public void Erased()
    {
        for (var i = 0; i < Count; i++)
        {
            var cell = _values.GetValue(i);
            _consumer.Consume(in cell);
        }
    }

    [Benchmark]
    public void Rows()
    {
        foreach (var row in _frame.Rows)
        {
            var cell = row[0];
            _consumer.Consume(in cell);
        }
    }

    [Benchmark]
    public byte[] Serialize() =>
        JsonSerializer.SerializeToUtf8Bytes(_frame, NumericsJsonSerializationContext.Default.DataFrame);

    [Benchmark]
    public DataFrame Deserialize() =>
        JsonSerializer.Deserialize(_json, NumericsJsonSerializationContext.Default.DataFrame)!;
}

[MemoryDiagnoser]
public class DecimalMeanBenchmarks
{
    private readonly decimal[] _values = Enumerable.Repeat(1.0000000000000001m, 1024).ToArray();

    [Benchmark(Baseline = true)]
    public decimal Raw() => SpanPrimitives.Mean<decimal>(_values.AsSpan());

    [Benchmark]
    public decimal WithMeasure() => Measured.meanDecimal(_values);
}
