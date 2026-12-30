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

    var earlier = new List<TableAxis>();
    var stages = new List<LogLinearSpec>();
    foreach (var response in graph.TopologicalOrder)
    {
        var axis = axes[response.Id];
        var plan = earlier.Count == 0 ? firstPlan : SamplingPlan.FixedBy([.. earlier]);
        var term = Generator.Of([axis, .. graph.Parents(response).Select(v => axes[v.Id])]);
        earlier.Add(axis);
        stages.Add(LogLinearSpec.Create(table.Project([.. earlier]), GeneratorSet.Maximal(term), plan));
    }

    return RecursiveSpec.Create([.. stages]);
}

var builder = new DagBuilder();
var m = builder.Observed("M");
var d = builder.Observed("D");
var w = builder.Observed("W");
var t = builder.Observed("T");
var graph = builder.Arrow(m, w).Arrow(m, t).Arrow(d, t).Build();
var axes = graph.Variables.Select(v => TableAxis.Create<int>(v.Id, [0, 1])).ToArray();
var table = CountTable.Create(axes, [8, 2, 5, 6, 7, 3, 10, 12, 6, 4, 3, 11, 8, 5, 13, 18]);
var joint = StageFit.Combine(Stages(graph, table, SamplingPlan.FixedTotal));
if (joint.DegreesOfFreedom != 7 || Math.Abs(joint.JointProbabilities.ToArray().Sum() - 1) > 1e-10)
    throw new InvalidOperationException("Expected seven residual degrees of freedom and unit probability.");
Console.WriteLine(joint.Deviance);
