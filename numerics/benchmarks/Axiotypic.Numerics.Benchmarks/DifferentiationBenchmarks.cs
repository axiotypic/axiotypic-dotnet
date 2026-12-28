// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.AutomaticDifferentiation;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>One dense layer with a rectifier, including derivatives of inputs, weights and bias.</summary>
[MemoryDiagnoser]
[GenericTypeArguments(typeof(float))]
[GenericTypeArguments(typeof(double))]
public class DifferentiationBenchmarks<T> where T : struct, IFloatingPointIeee754<T>
{
    private const int Features = 16;
    private const int Units = 8;
    private const int Weights = Features * Units;
    private DifferentiationPlan<T> _plan = null!;
    private T[] _inputs = [];
    private T[] _parameters = [];
    private T[] _seed = [];
    private T[] _workspace = [];
    private T[] _output = [];
    private T[] _masked = [];
    private T[] _dx = [];
    private T[] _dp = [];

    [Params(4, 128, 512)]
    public int Rows { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(Rows, Features);
        var w = graph.Parameter(Features, Units);
        var b = graph.Parameter(1, Units);
        _plan = graph.Compile<T>(graph.Relu(graph.Add(graph.MatMul(x, w), b)));
        _workspace = new T[_plan.WorkspaceLength];
        _inputs = new T[_plan.InputLength];
        _parameters = new T[_plan.ParameterLength];
        _seed = new T[_plan.Output.Length];
        _output = new T[_seed.Length];
        _masked = new T[_seed.Length];
        _dx = new T[_inputs.Length];
        _dp = new T[_parameters.Length];
        var source = new Philox(394);
        foreach (var values in new[] { _inputs, _parameters, _seed })
        {
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = T.CreateChecked(source.NextDouble() - 0.5);
            }
        }

        Direct();
        var pass = _plan.Forward(_inputs, _parameters, _workspace);
        var derivatives = pass.Backward(_seed);
        if (!pass.Output.SequenceEqual(_output) || !derivatives.Inputs.SequenceEqual(_dx)
            || !derivatives.Parameters.SequenceEqual(_dp))
        {
            throw new InvalidOperationException("Direct and planned dense derivatives disagree.");
        }
    }

    [Benchmark(Baseline = true)]
    public T Direct()
    {
        var x = new ReadOnlyTensorSpan<T>(_inputs, [Rows, Features]);
        var w = new ReadOnlyTensorSpan<T>(_parameters.AsSpan(0, Weights), [Features, Units]);
        Matrix.Multiply(x, w, new TensorSpan<T>(_output, [Rows, Units]));
        var db = _dp.AsSpan(Weights);
        db.Clear();
        for (var i = 0; i < _output.Length; i++)
        {
            var j = i % Units;
            _output[i] = T.Max(T.Zero, _output[i] + _parameters[Weights + j]);
            _masked[i] = _output[i] > T.Zero ? _seed[i] : T.Zero;
            db[j] += _masked[i];
        }

        var dy = new ReadOnlyTensorSpan<T>(_masked, [Rows, Units]);
        Matrix.Multiply(dy, w, new TensorSpan<T>(_dx, [Rows, Features]), T.One, T.Zero, transposeRight: true);
        Matrix.Multiply(x, dy, new TensorSpan<T>(_dp.AsSpan(0, Weights), [Features, Units]),
            T.One, T.Zero, transposeLeft: true);
        return _dp[0];
    }

    [Benchmark]
    public T Planned()
    {
        var pass = _plan.Forward(_inputs, _parameters, _workspace);
        return pass.Backward(_seed).Parameters[0];
    }
}
