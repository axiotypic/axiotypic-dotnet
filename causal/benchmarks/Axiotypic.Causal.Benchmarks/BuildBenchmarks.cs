// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Causal.Benchmarks;

/// <summary>Declares, builds and asks about a graph with about ten arrows into each variable.</summary>
[MemoryDiagnoser]
public class BuildBenchmarks
{
    private DagBuilder _declared = null!;
    private Dag _graph = null!;

    /// <summary>The largest number is the most that the DAGitty reader accepts.</summary>
    [Params(1_000, 100_000)]
    public int Arrows { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _declared = Declare();
        _graph = _declared.Build();
    }

    [Benchmark]
    public Dag DeclareAndBuild() => Declare().Build();

    [Benchmark]
    public Dag BuildAgain() => _declared.Build();

    [Benchmark]
    public TotalEffectQuestion Ask() => _graph.TotalEffect(_graph.Variables[0], _graph.Variables[^1]);

    private DagBuilder Declare()
    {
        var builder = new DagBuilder();
        DagVariable[] variables = [.. Enumerable.Range(0, Arrows / 10)
            .Select(i => builder.AddObservedVariable(i.ToString(CultureInfo.InvariantCulture)))];
        var left = Arrows;
        for (var distance = 1; left > 0; distance++)
        {
            for (var i = distance; i < variables.Length && left > 0; i++, left--)
            {
                builder.AddArrow(variables[i - distance], variables[i]);
            }
        }

        return builder;
    }
}
