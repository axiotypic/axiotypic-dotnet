// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>Compare the managed product with a scalar loop on the same storage.</summary>
[MemoryDiagnoser]
[GenericTypeArguments(typeof(float))]
[GenericTypeArguments(typeof(double))]
public class DenseProductBenchmarks<T> where T : struct, IFloatingPointIeee754<T>
{
    private T[] _left = [];
    private T[] _right = [];
    private T[] _output = [];
    private int _m;
    private int _k;
    private int _n;
    private int _pitch;
    private bool _transpose;

    [Params("Small", "Square", "Large", "Tall", "Padded", "Transposed")]
    public string Shape { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        (_m, _k, _n) = Shape switch
        {
            "Small" => (32, 32, 32),
            "Square" => (256, 256, 256),
            "Large" => (1024, 1024, 1024),
            "Tall" => (4096, 32, 64),
            "Padded" => (127, 65, 35),
            "Transposed" => (256, 64, 128),
            _ => throw new InvalidOperationException(),
        };
        _transpose = Shape == "Transposed";
        _pitch = _transpose ? _k : _n + (Shape == "Padded" ? 5 : 0);
        var rng = new Pcg64Dxsm(1900);
        _left = new T[_m * _k];
        _right = new T[(_transpose ? _n : _k) * _pitch];
        _output = new T[_m * _n];
        foreach (var data in new[] { _left, _right })
        {
            for (var i = 0; i < data.Length; i++)
            {
                data[i] = T.CreateChecked(2 * rng.NextDouble() - 1);
            }
        }

        Scalar();
        var expected = (T[])_output.Clone();
        Array.Fill(_output, T.NaN);
        Product();
        for (var i = 0; i < expected.Length; i++)
        {
            var tolerance = typeof(T) == typeof(float) ? 5e-5 : 1e-12;
            if (!T.IsFinite(_output[i]) || double.CreateChecked(T.Abs(_output[i] - expected[i])) > tolerance)
            {
                throw new InvalidOperationException("Product differs from the scalar reference.");
            }
        }
    }

    [Benchmark(Baseline = true)]
    public void Scalar()
    {
        var columnStride = _transpose ? _pitch : 1;
        var rowStride = _transpose ? 1 : _pitch;
        for (var i = 0; i < _m; i++)
        {
            for (var j = 0; j < _n; j++)
            {
                var sum = T.Zero;
                for (var k = 0; k < _k; k++)
                {
                    sum += _left[i * _k + k] * _right[k * rowStride + j * columnStride];
                }

                _output[i * _n + j] = sum;
            }
        }
    }

    [Benchmark]
    public void Product()
    {
        var a = new ReadOnlyTensorSpan<T>(_left, [_m, _k]);
        var b = new ReadOnlyTensorSpan<T>(_right, [_transpose ? _n : _k, _transpose ? _k : _n], [_pitch, 1]);
        var c = new TensorSpan<T>(_output, [_m, _n]);
        Matrix.Multiply(a, b, c, T.One, T.Zero, transposeRight: _transpose);
    }
}
