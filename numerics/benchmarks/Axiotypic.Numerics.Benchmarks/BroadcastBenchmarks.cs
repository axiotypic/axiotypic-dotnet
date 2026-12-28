// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.AutomaticDifferentiation;
using Axiotypic.Numerics.RandomNumbers;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Numerics.Benchmarks;

/// <summary>
/// The elementwise product of a matrix and a row or column that repeats, including the derivatives of both.
/// </summary>
[MemoryDiagnoser]
[GenericTypeArguments(typeof(float))]
[GenericTypeArguments(typeof(double))]
public class BroadcastBenchmarks<T> where T : struct, IFloatingPointIeee754<T>
{
    private const int Rows = 128;
    private DifferentiationPlan<T> _row = null!;
    private DifferentiationPlan<T> _column = null!;
    private T[] _inputs = [];
    private T[] _parameters = [];
    private T[] _seed = [];
    private T[] _workspace = [];

    [Params(2, 4, 8, 32)]
    public int Columns { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _row = Compile(1, Columns);
        _column = Compile(Rows, 1);
        _inputs = new T[Rows * Columns];
        _parameters = new T[Math.Max(Rows, Columns)];
        _seed = new T[_inputs.Length];
        _workspace = new T[Math.Max(_row.WorkspaceLength, _column.WorkspaceLength)];
        var source = new Philox(394);
        foreach (var values in new[] { _inputs, _parameters, _seed })
        {
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = T.CreateChecked(source.NextDouble() - 0.5);
            }
        }
    }

    [Benchmark]
    public T RepeatRow() => Run(_row);

    [Benchmark]
    public T RepeatColumn() => Run(_column);

    private DifferentiationPlan<T> Compile(int rows, int columns)
    {
        var graph = new DifferentiationGraph();
        return graph.Compile<T>(graph.Multiply(graph.Input(Rows, Columns), graph.Parameter(rows, columns)));
    }

    private T Run(DifferentiationPlan<T> plan) =>
        plan.Forward(_inputs, _parameters.AsSpan(0, plan.ParameterLength), _workspace).Backward(_seed).Parameters[0];
}
