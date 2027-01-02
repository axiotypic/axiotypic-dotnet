// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using BenchmarkDotNet.Attributes;

namespace Axiotypic.Causal.Benchmarks;

/// <summary>Reads and writes findings whose paths pass through every variable of the graph.</summary>
[MemoryDiagnoser]
public class DiagnosticBenchmarks
{
    private AdjustmentDiagnostic _directed = null!;
    private AdjustmentDiagnostic _trail = null!;
    private FrontDoorDiagnostic _frontDoor = null!;
    private TotalEffectQuestion _question = null!;
    private DagVariable _mediator = null!;
    private AdjustmentReport _report = null!;

    [Params(10, 1_000)]
    public int Variables { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        // A directed path to a mediator, which the diagnostic finds when it is asked for.
        var chain = Chain(turn: 0);
        _question = chain.TotalEffect(chain.Variables[0], chain.Variables[^1]);
        _mediator = chain.Variables[Variables / 2];
        _directed = _question.CheckAdjustment(_mediator).Report.Diagnostics[0];
        _frontDoor = _question.CheckFrontDoor().Report.Diagnostics[0];

        // Every mediator has a path of its own.
        _report = _question.CheckAdjustment(chain.Variables.Skip(1).SkipLast(1)).Report;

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

    [Benchmark]
    public int DirectedEnumeration()
    {
        var latent = 0;
        foreach (var arrow in _directed.Arrows)
        {
            latent += arrow.From.IsLatent ? 1 : 0;
        }

        return latent;
    }

    [Benchmark]
    public AdjustmentCode CheckAndReadCode() => _question.CheckAdjustment(_mediator).Report.Diagnostics[0].Code;

    [Benchmark]
    public object CheckAndReadArrowsOnce() => _question.CheckAdjustment(_mediator).Report.Diagnostics[0].Arrows;

    [Benchmark]
    public string WriteReport() => _report.ToString();

    // The arrows before the turn point backward, toward the first variable.
    private Dag Chain(int turn)
    {
        var builder = new DagBuilder();
        DagVariable[] variables = [.. Enumerable.Range(0, Variables)
            .Select(i => builder.AddObservedVariable(i.ToString(CultureInfo.InvariantCulture)))];
        for (var i = 1; i < Variables; i++)
        {
            var (from, to) = i <= turn ? (i, i - 1) : (i - 1, i);
            builder.AddArrow(variables[from], variables[to]);
        }

        return builder.Build();
    }
}
