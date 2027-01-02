// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Causal.Benchmarks;

/// <summary>Checks both ends of a chain, with and without conditioning on its middle variable.</summary>
[MemoryDiagnoser]
public class SeparationBenchmarks
{
    private Dag _dag = null!;
    private DagVariable[] _middle = null!;

    [Params(10, 100, 1_000)]
    public int Variables { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var builder = new DagBuilder();
        var previous = builder.AddObservedVariable("0");
        for (var i = 1; i < Variables; i++)
        {
            var current = builder.AddObservedVariable(i.ToString(CultureInfo.InvariantCulture));
            builder.AddArrow(previous, current);
            previous = current;
        }

        _dag = builder.Build();
        _middle = [_dag.Variables[Variables / 2]];
    }

    [Benchmark]
    public bool Blocked() => _dag.IsDSeparated(_dag.Variables[0], _dag.Variables[^1], _middle);

    [Benchmark]
    public bool OpenWithoutTrail() => _dag.IsDSeparated(_dag.Variables[0], _dag.Variables[^1], []);

    [Benchmark]
    public OpenTrail? Open()
    {
        _dag.IsDSeparated(_dag.Variables[0], _dag.Variables[^1], [], out var trail);
        return trail;
    }
}
