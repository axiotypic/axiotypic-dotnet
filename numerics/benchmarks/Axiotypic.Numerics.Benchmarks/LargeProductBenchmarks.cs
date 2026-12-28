// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>
/// Multiplies square matrices that are too large for most second-level caches. It has no scalar baseline, which would
/// take too long.
/// </summary>
[MemoryDiagnoser]
[GenericTypeArguments(typeof(float))]
[GenericTypeArguments(typeof(double))]
public class LargeProductBenchmarks<T> where T : struct, IFloatingPointIeee754<T>
{
    private T[] _left = [];
    private T[] _right = [];
    private T[] _output = [];
    private nint[] _shape = [];

    [Params(1024, 2048)]
    public int Order { get; set; }

    [Params(false, true)]
    public bool TransposeLeft { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var rng = new Pcg64Dxsm(1903);
        _left = new T[Order * Order];
        _right = new T[Order * Order];
        _output = new T[Order * Order];
        _shape = [Order, Order];
        foreach (var data in new[] { _left, _right })
        {
            for (var i = 0; i < data.Length; i++)
            {
                data[i] = T.CreateChecked(rng.NextDouble());
            }
        }

        // For x = (1, 2, 1, 2, ...), (AB)x must equal A(Bx). Every term is positive.
        Product();
        var x = new T[Order];
        var y = new T[Order];
        var expected = new T[Order];
        var actual = new T[Order];
        for (var i = 0; i < Order; i++)
        {
            x[i] = T.CreateChecked(1 + i % 2);
        }

        Matrix.MultiplyVector(new ReadOnlyTensorSpan<T>(_right, _shape), x, y);
        Matrix.MultiplyVector(new ReadOnlyTensorSpan<T>(_left, _shape), y, expected, T.One, T.Zero, TransposeLeft);
        Matrix.MultiplyVector(new ReadOnlyTensorSpan<T>(_output, _shape), x, actual);
        var tolerance = typeof(T) == typeof(float) ? 1e-3 : 1e-12;
        for (var i = 0; i < Order; i++)
        {
            if (!(Math.Abs(double.CreateChecked(actual[i] / expected[i]) - 1) <= tolerance))
            {
                throw new InvalidOperationException("The product differs from the reference.");
            }
        }
    }

    [Benchmark]
    public void Product()
    {
        Matrix.Multiply(new ReadOnlyTensorSpan<T>(_left, _shape), new ReadOnlyTensorSpan<T>(_right, _shape),
            new TensorSpan<T>(_output, _shape), T.One, T.Zero, TransposeLeft);
    }
}
