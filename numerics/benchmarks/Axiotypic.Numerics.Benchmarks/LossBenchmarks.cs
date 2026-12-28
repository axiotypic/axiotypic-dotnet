// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>One forward loss and its derivatives in reusable buffers.</summary>
[MemoryDiagnoser]
[GenericTypeArguments(typeof(float))]
[GenericTypeArguments(typeof(double))]
public class LossBenchmarks<T> where T : struct, IFloatingPointIeee754<T>
{
    private const int Classes = 10;
    private T[] _scores = [];
    private T[] _targets = [];
    private T[] _logits = [];
    private T[] _padded = [];
    private T[] _output = [];
    private int[] _labels = [];
    private int[] _binary = [];

    [Params(32, 512)]
    public int Rows { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _scores = new T[Rows];
        _targets = new T[Rows];
        _binary = new int[Rows];
        _labels = new int[Rows];
        _logits = new T[Rows * Classes];
        _padded = new T[Rows * (Classes + 3)];
        _output = new T[_logits.Length];
        BenchmarkCheck.Near(0, Squared(), 0);
        BenchmarkCheck.Near(Math.Log(2), Binary(), 0);
        BenchmarkCheck.Near(Math.Log(Classes), Multiclass(), 1e-14);

        var rng = new Philox(318);
        for (var i = 0; i < Rows; i++)
        {
            _scores[i] = T.CreateChecked(8 * rng.NextDouble() - 4);
            _targets[i] = T.CreateChecked(rng.NextDouble());
            _binary[i] = i % 2;
            _labels[i] = i % Classes;
            for (var j = 0; j < Classes; j++)
            {
                var logit = T.CreateChecked(8 * rng.NextDouble() - 4);
                _logits[i * Classes + j] = logit;
                _padded[i * (Classes + 3) + j] = logit;
            }
        }

        var expected = Multiclass();
        var gradient = _output.ToArray();
        if (!double.IsFinite(expected) || !gradient.All(T.IsFinite) ||
            Padded() != expected || !gradient.AsSpan().SequenceEqual(_output))
        {
            throw new InvalidOperationException("Padded and contiguous results must be finite and agree.");
        }
    }

    [Benchmark] public double Squared() => Losses.HalfSquaredError<T>(_scores, _targets, _output.AsSpan(0, Rows));

    [Benchmark]
    public double Binary() => Losses.BinaryCrossEntropyFromLogits<T>(_scores, _binary, _output.AsSpan(0, Rows));

    [Benchmark]
    public double Multiclass() => Losses.CrossEntropyFromLogits(new ReadOnlyTensorSpan<T>(_logits, [Rows, Classes]),
        _labels, new TensorSpan<T>(_output, [Rows, Classes]));

    [Benchmark]
    public double Padded() => Losses.CrossEntropyFromLogits(
        new ReadOnlyTensorSpan<T>(_padded, [Rows, Classes], [Classes + 3, 1]),
        _labels, new TensorSpan<T>(_output, [Rows, Classes]));
}
