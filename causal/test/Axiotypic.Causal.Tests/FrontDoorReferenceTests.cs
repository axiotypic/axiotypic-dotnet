// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Causal;

/// <summary>Compares each condition and its witness with the paths, then checks the search and the effect.</summary>
public sealed class FrontDoorReferenceTests
{
    private sealed record Identification(Dictionary<string, string[]> Graphs, string[][] Ordered);

    private static readonly Identification s_identification = JsonSerializer.Deserialize<Identification>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "identification.json")),
        JsonSerializerOptions.Web)!;

    [Fact]
    public void EveryObservedSetMatchesThePathsOnTheReferenceGraphs()
    {
        var checks = 0;
        var passed = 0;
        List<string> withoutAdjustment = [];
        Assert.Equal(41, ReferenceGraphs.File.Graphs.Count);
        foreach (var reference in ReferenceGraphs.File.Graphs)
        {
            var graph = reference.Graph;
            var paths = new PathOracle(graph);
            foreach (var (t, y) in Reachable(graph, paths))
            {
                var result = CheckSets(graph, paths, t, y, s_identification.Graphs[reference.Name]);
                checks += result.Checked;
                passed += result.Passed;
                if (result.Passed > 0 && !result.Question.HasAdjustmentSet())
                {
                    var question = result.Question;
                    Assert.Equal("X", Assert.Single(question.FindFrontDoorSet().Variables).Id);
                    withoutAdjustment.Add($"{reference.Name} {question.Treatment.Id} {question.Outcome.Id}");
                }
            }
        }

        Assert.Equal(695, checks);
        Assert.Equal(65, passed);
        Assert.Equal(["controlsModel2 Z Y", "controlsModel5 Z M", "controlsModel5 Z Y"], withoutAdjustment);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void SearchAgreesWithEverySubsetOnFiveOrderedVariablesWithAHiddenCommonCause()
    {
        var pairs = 0;
        var identified = 0;
        Assert.Equal(1_024, s_identification.Ordered.Length);
        foreach (var (number, graph) in GraphRecord.FiveNodeGraphs())
        {
            foreach (var (t, y) in Reachable(graph, new PathOracle(graph)))
            {
                var confounded = new GraphRecord([.. graph.Variables, new("U", Latent: true)],
                    [.. graph.Arrows, new("U", graph.Variables[t].Name), new("U", graph.Variables[y].Name)]);
                var result = CheckSets(confounded, new PathOracle(confounded), t, y, s_identification.Ordered[number]);
                pairs++;
                if (result.Passed > 0)
                {
                    identified++;
                }
            }
        }

        Assert.Equal(6_313, pairs);
        Assert.Equal(1_027, identified);
    }

    private static IEnumerable<(int T, int Y)> Reachable(GraphRecord graph, PathOracle paths) =>
        from t in GraphRecord.Members(graph.Observed)
        from y in GraphRecord.Members(graph.Observed & paths.DescendantsAndSelf(t) & ~(1 << t))
        select (t, y);

    private static (int Checked, int Passed, TotalEffectQuestion Question) CheckSets(
        GraphRecord graph, PathOracle paths, int t, int y, string[] identified)
    {
        var dag = DagReferenceTests.Build(graph);
        var question = dag.TotalEffect(dag.Variables[t], dag.Variables[y]);
        var eligible = graph.Observed & ~(1 << t) & ~(1 << y);
        var checks = 0;
        List<int> passing = [];
        IReadOnlyList<LinearOracle>? models = null;
        foreach (var set in GraphRecord.Subsets(eligible).Skip(1))
        {
            var failures = paths.FrontDoorFailures(t, y, set);
            var check = question.CheckFrontDoor(GraphRecord.Members(set).Select(i => dag.Variables[i]));
            var findings = check.Report.Diagnostics;
            CheckPaths(FrontDoorCode.UninterceptedCausalPath, failures.Bypasses);
            CheckPaths(FrontDoorCode.TreatmentBackDoor, failures.FromTreatment);
            CheckPaths(FrontDoorCode.OutcomeBackDoor, failures.ToOutcome);
            var expected = failures.Bypasses.Length + failures.FromTreatment.Length + failures.ToOutcome.Length == 0;
            Assert.Equal(expected, check.Report.Passed);
            Assert.Equal(expected, check.Formula is not null);
            if (expected)
            {
                passing.Add(set);
                models ??= LinearOracle.Choices(graph);
                if (!models.All(model => model.GivesFrontDoorEffect(t, y, set)))
                {
                    Assert.Fail($"Wrong linear effect for {t} to {y} through {graph.Describe(set)} in {graph}.");
                }
            }

            checks++;

            void CheckPaths(FrontDoorCode code, int[][] witnesses)
            {
                var finding = findings.SingleOrDefault(item => item.Code == code);
                if (finding is null ? witnesses.Length != 0
                    : !witnesses.Any(path => path.SequenceEqual(finding.Path.Select(v => graph.IndexOf(v.Id)))))
                {
                    Assert.Fail($"{code} for {t} to {y} through {graph.Describe(set)} in {graph}.");
                }
            }
        }

        var choice = question.FindFrontDoorSet();
        Assert.Equal(passing.Count > 0, choice.Formula is not null);
        if (choice.Formula is not null)
        {
            Assert.Contains(graph.SetOf(choice.Formula.Variables.Select(v => v.Id)), passing);
            Assert.Contains($"{question.Treatment.Id} {question.Outcome.Id}", identified);
        }
        else
        {
            Assert.Equal(FrontDoorCode.NoFrontDoorSet, Assert.Single(choice.Report.Diagnostics).Code);
        }

        return (checks, passing.Count, question);
    }
}
