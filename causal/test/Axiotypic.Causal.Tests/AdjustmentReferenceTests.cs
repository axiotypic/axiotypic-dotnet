// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Causal;

/// <summary>Checks the public adjustment queries against independent calculations.</summary>
public sealed class AdjustmentReferenceTests
{
    [Theory]
    [MemberData(nameof(ReferenceGraphTests.Names), MemberType = typeof(ReferenceGraphTests))]
    public void EveryObservedSetAndEveryMinimalSetMatchesDagitty(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;
        var dag = DagReferenceTests.Build(graph);
        foreach (var entry in reference.Adjustment)
        {
            var t = graph.IndexOf(entry.Treatment);
            var y = graph.IndexOf(entry.Outcome);
            var question = dag.TotalEffect(dag.Variables[t], dag.Variables[y]);
            var valid = GraphRecord.Subsets(graph.Observed & ~(1 << t) & ~(1 << y))
                .Where(set => question.CheckAdjustment(Members(dag, set)).Formula is not null);
            Assert.Equal(entry.Valid.Select(graph.SetOf).Order(), valid);
            CheckSearch(graph, question, [.. entry.Minimal.Select(graph.SetOf).Order()]);
        }
    }

    [Theory]
    [MemberData(nameof(ReferenceGraphTests.Controls), MemberType = typeof(ReferenceGraphTests))]
    public void TheBiasVerdictMatchesTheCatalogOfGoodAndBadControls(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var control = reference.Control!;
        var dag = DagReferenceTests.Build(reference.Graph);
        Variable Find(string id) => dag.Variables[reference.Graph.IndexOf(id)];
        var question = dag.TotalEffect(Find(control.Treatment), Find(control.Outcome));
        var without = question.CheckAdjustment().Report.Passed;
        var withControl = question.CheckAdjustment(Find(control.Variable)).Report.Passed;

        // Model 10 is biased even before adjustment. The bad control amplifies its bias.
        Assert.Equal((control.Verdict is "neutral" or "bad") && name != "controlsModel10", without);
        Assert.Equal(control.Verdict is "neutral" or "good", withControl);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AllFiveNodeGraphsAgreeWithThePathsAndEnumerationBySize()
    {
        VariableRecord[] nodes = [.. "ABCDE".Select(c => new VariableRecord($"{c}", Latent: false))];
        ArrowRecord[] arrows = [.. new GraphRecord(nodes, []).Pairs
            .Select(pair => new ArrowRecord(nodes[pair.First].Name, nodes[pair.Second].Name))];
        var checks = 0;
        foreach (var kept in GraphRecord.Subsets((1 << arrows.Length) - 1))
        {
            var graph = new GraphRecord(nodes, [.. GraphRecord.Members(kept).Select(i => arrows[i])]);
            var paths = new PathOracle(graph);
            var dag = DagReferenceTests.Build(graph);
            foreach (var (first, second) in graph.Pairs)
            {
                Check(first, second);
                Check(second, first);
            }

            void Check(int t, int y)
            {
                var question = dag.TotalEffect(dag.Variables[t], dag.Variables[y]);
                List<int> minimal = [];
                var eligible = graph.All & ~(1 << t) & ~(1 << y);
                foreach (var set in GraphRecord.Subsets(eligible).OrderBy(set => BitOperations.PopCount((uint)set)))
                {
                    var expected = paths.IsValidAdjustment(t, y, set);
                    var check = question.CheckAdjustment(Members(dag, set));
                    if (expected != check.Report.Passed || expected != (check.Formula is not null))
                    {
                        Assert.Fail($"Graph {kept}, {t} to {y} given {graph.Describe(set)} in {graph}.");
                    }

                    CheckWitnesses(paths, graph, t, y, set, check.Report);

                    if (expected && !minimal.Any(smaller => (smaller & set) == smaller))
                    {
                        minimal.Add(set);
                    }

                    checks++;
                }

                var causal = (paths.DescendantsAndSelf(t) & (1 << y)) != 0;
                CheckSearch(graph, question, [.. minimal.Order()], expectOptimal: causal);
            }
        }

        Assert.Equal(163_840, checks);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void EveryAcceptedSetGivesTheExactLinearEffectOnAThousandSeededGraphs()
    {
        const int seed = 582;
        var random = new Random(seed);
        for (var sample = 0; sample < 1_000; sample++)
        {
#pragma warning disable CA5394 // A fixed seed makes the test graphs reproducible.
            VariableRecord[] nodes = [.. "ABCDEF".Select(c => new VariableRecord($"{c}", Latent: random.Next(4) == 0))];
            var probability = random.NextDouble() * 0.6 + 0.1;
            ArrowRecord[] arrows = [.. new GraphRecord(nodes, []).Pairs
                .Where(_ => random.NextDouble() < probability)
                .Select(pair => new ArrowRecord(nodes[pair.First].Name, nodes[pair.Second].Name))];
            random.Shuffle(nodes);
            random.Shuffle(arrows);
#pragma warning restore CA5394
            var graph = new GraphRecord(nodes, arrows);
            var dag = DagReferenceTests.Build(graph);
            var models = LinearOracle.Choices(graph);
            var observed = graph.Observed;
            foreach (var t in GraphRecord.Members(observed))
            {
                foreach (var y in GraphRecord.Members(observed & ~(1 << t)))
                {
                    var question = dag.TotalEffect(dag.Variables[t], dag.Variables[y]);
                    foreach (var set in GraphRecord.Subsets(observed & ~(1 << t) & ~(1 << y)))
                    {
                        if (question.CheckAdjustment(Members(dag, set)).Report.Passed
                            && !models.All(model => model.GivesTotalEffect(t, y, set)))
                        {
                            Assert.Fail(
                                $"Seed {seed}, sample {sample}, {t} to {y} given {graph.Describe(set)} in {graph}.");
                        }
                    }
                }
            }
        }
    }

    private static IEnumerable<Variable> Members(Dag dag, int set) =>
        GraphRecord.Members(set).Select(i => dag.Variables[i]);

    private static void CheckWitnesses(PathOracle oracle, GraphRecord graph, int t, int y, int set, AdjustmentReport report)
    {
        var all = oracle.Paths(t, y);
        var paths = all.Where(path => !oracle.IsDirected(path) && oracle.IsOpen(path, set)).ToArray();
        foreach (var code in new[] { AdjustmentCode.OpenBackDoor, AdjustmentCode.OpenedCollider })
        {
            var finding = report.Diagnostics.SingleOrDefault(item => item.Code == code);
            var matching = paths.Where(path => HasCollider(path) == (code == AdjustmentCode.OpenedCollider));
            if (finding is null ? matching.Any()
                : !matching.Any(path => path.SequenceEqual(finding.Path.Select(v => graph.IndexOf(v.Id)))))
            {
                Assert.Fail($"{code}, {t} to {y} given {graph.Describe(set)} in {graph}.");
            }
        }

        // A descendant merits an advisory only if it is neither forbidden nor an opener on any path.
        var expected = set & oracle.DescendantsAndSelf(t);
        foreach (var node in all.Where(oracle.IsDirected).SelectMany(path => path.Skip(1)))
        {
            expected &= ~oracle.DescendantsAndSelf(node);
        }

        foreach (var node in paths.SelectMany(Colliders))
        {
            expected &= ~oracle.DescendantsAndSelf(node);
        }

        var actual = report.Diagnostics.Where(item => item.Code == AdjustmentCode.TreatmentDescendant)
            .Select(item => Assert.Single(item.Variables).Id);
        Assert.Equal(expected, graph.SetOf(actual));

        bool HasCollider(int[] path) => Colliders(path).Any();

        IEnumerable<int> Colliders(int[] path) => Enumerable.Range(1, path.Length - 2)
            .Where(i => oracle.HasArrow(path[i - 1], path[i]) && oracle.HasArrow(path[i + 1], path[i]))
            .Select(i => path[i]);
    }

    private static void CheckSearch(GraphRecord graph, TotalEffectQuestion question, int[] minimal,
        bool? expectOptimal = null)
    {
        var choices = question.MinimalAdjustmentSets(int.MaxValue);
        Assert.True(choices.IsComplete);
        Assert.Equal(minimal.Length > 0, choices.HasAdjustmentSet);
        Assert.Equal(choices.HasAdjustmentSet, question.HasAdjustmentSet());
        Assert.Equal(minimal, choices.Sets.Select(CheckFormula).Order());
        var one = question.FindAdjustmentSet();
        Assert.Equal(choices.HasAdjustmentSet, one.Formula is not null);
        if (one.Formula is not null)
        {
            Assert.Contains(CheckFormula(one.Formula), minimal);
        }

        var optimal = question.OptimalAdjustmentSet().Formula;
        if (expectOptimal.HasValue)
        {
            Assert.Equal(expectOptimal.Value, optimal is not null);
        }

        if (optimal is not null)
        {
            _ = CheckFormula(optimal);
        }

        int CheckFormula(AdjustmentFormula formula)
        {
            Assert.Same(question, formula.Question);
            Assert.True(question.CheckAdjustment(formula.Variables).Report.Passed);
            return graph.SetOf(formula.Variables.Select(v => v.Id));
        }
    }
}
