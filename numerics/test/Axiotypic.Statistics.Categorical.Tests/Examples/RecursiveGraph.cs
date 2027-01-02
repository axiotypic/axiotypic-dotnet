#:project ../../../src/Axiotypic.Statistics.Categorical/Axiotypic.Statistics.Categorical.csproj
#:project ../../../../causal/src/Axiotypic.Causal/Axiotypic.Causal.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Statistics.Categorical;
using Axiotypic.Statistics.Modeling.Tables;

static RecursiveSpec Stages(Dag graph, CountTable table, SamplingPlan firstPlan)
{
    var axes = table.Axes.ToDictionary(axis => axis.Name, StringComparer.Ordinal);
    if (graph.Variables.Count != axes.Count || graph.Variables.Any(v => v.IsLatent || !axes.ContainsKey(v.Id)))
        throw new ArgumentException("Supply one observed variable per axis.", nameof(graph));

    // All roots enter together. Their separate main effects specify independence in this first block.
    var earlier = graph.TopologicalOrder.Where(v => graph.Parents(v).Count == 0).Select(v => axes[v.Id]).ToList();
    var roots = GeneratorSet.Maximal([.. earlier.Select(axis => Generator.Of(axis))]);
    var stages = new List<LogLinearSpec> { LogLinearSpec.Create(table.Project([.. earlier]), roots, firstPlan) };
    foreach (var response in graph.TopologicalOrder)
    {
        var parents = graph.Parents(response);
        if (parents.Count == 0)
            continue;
        var axis = axes[response.Id];
        var plan = SamplingPlan.FixedBy([.. earlier]);
        var term = Generator.Of([axis, .. parents.Select(v => axes[v.Id])]);
        earlier.Add(axis);
        stages.Add(LogLinearSpec.Create(table.Project([.. earlier]), GeneratorSet.Maximal(term), plan));
    }

    return RecursiveSpec.Create([.. stages]);
}

var builder = new DagBuilder();
var m = builder.AddObservedVariable("M");
var d = builder.AddObservedVariable("D");
var w = builder.AddObservedVariable("W");
var t = builder.AddObservedVariable("T");
builder.AddArrow(m, w);
builder.AddArrow(m, t);
builder.AddArrow(d, t);
var graph = builder.Build();
builder.AddArrow(t, m);
if (builder.TryBuild(out _, out var faults) || !faults.Any(fault => fault.Code == DagFaultCode.Cycle))
    throw new InvalidOperationException("The graph must reject the cycle between M and T.");

var axes = graph.Variables.Select(v => TableAxis.Create<int>(v.Id, [0, 1])).ToArray();
var table = CountTable.Create(axes, [8, 2, 5, 6, 7, 3, 10, 12, 6, 4, 3, 11, 8, 5, 13, 18]);
var joint = StageFit.Combine(Stages(graph, table, SamplingPlan.FixedTotal));
if (joint.Rejection is not null || joint.DegreesOfFreedom != 7 ||
    !joint.Stages.Select(stage => stage.DegreesOfFreedom).SequenceEqual([1, 2, 4]) ||
    !(Math.Abs(joint.JointProbabilities.ToArray().Sum() - 1) <= 1e-12) ||
    !(Math.Abs(joint.Deviance - 12.29402363204) <= 1e-8))
    throw new InvalidOperationException("The three stages disagree with the direct joint calculation.");
Console.WriteLine(joint.Deviance);
