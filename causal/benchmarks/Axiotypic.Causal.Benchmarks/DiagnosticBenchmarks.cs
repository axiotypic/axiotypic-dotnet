// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Causal.Benchmarks;

/// <summary>Reads the arrows of one finding, whose path passes through every variable of the graph.</summary>
[MemoryDiagnoser]
public class DiagnosticBenchmarks
{
    private AdjustmentDiagnostic _directed = null!;
    private AdjustmentDiagnostic _trail = null!;
    private FrontDoorDiagnostic _frontDoor = null!;

    [Params(10, 1_000)]
    public int Variables { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        // A directed path to a mediator, which the diagnostic finds when it is asked for.
        var chain = Chain(turn: 0);
        var question = chain.TotalEffect(chain.Variables[0], chain.Variables[^1]);
        _directed = question.CheckAdjustment(chain.Variables[Variables / 2]).Report.Diagnostics[0];
        _frontDoor = question.CheckFrontDoor().Report.Diagnostics[0];

        // A back door that goes against the arrows to the middle variable and then along them.
        var fork = Chain(turn: Variables / 2);
        _trail = fork.TotalEffect(fork.Variables[0], fork.Variables[^1]).CheckAdjustment().Report.Diagnostics
            .Single(finding => finding.Code == AdjustmentCode.OpenBackDoor);
    }

    [Benchmark]
    public object DirectedArrows() => _directed.Arrows;

    [Benchmark]
    public object TrailArrows() => _trail.Arrows;

    [Benchmark]
    public object FrontDoorArrows() => _frontDoor.Arrows;

    [Benchmark]
    public int DirectedLoop()
    {
        var latent = 0;
        for (var i = 0; i < _directed.Arrows.Count; i++)
        {
            latent += _directed.Arrows[i].From.IsLatent ? 1 : 0;
        }

        return latent;
    }

    // The arrows before the turn point backward, toward the first variable.
    private Dag Chain(int turn)
    {
        var builder = new DagBuilder();
        DagVariable[] variables = [.. Enumerable.Range(0, Variables)
            .Select(i => builder.Observed(i.ToString(CultureInfo.InvariantCulture)))];
        for (var i = 1; i < Variables; i++)
        {
            _ = i <= turn ? builder.Arrow(variables[i], variables[i - 1]) : builder.Arrow(variables[i - 1], variables[i]);
        }

        return builder.Build();
    }
}
