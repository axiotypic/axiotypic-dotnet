// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>
/// Compares the answers of DAGitty in <c>ReferenceValues/graphs.json</c> with the two oracles, and with what the sources
/// of the graphs say.
/// </summary>
public sealed class ReferenceGraphTests
{
    /// <summary>Gets the name of each graph in the file.</summary>
    public static TheoryData<string> Names => [.. ReferenceGraphs.File.Graphs.Select(graph => graph.Name)];

    /// <summary>Gets the name of each graph for which the file has separation.</summary>
    public static TheoryData<string> SeparationNames =>
        [.. ReferenceGraphs.File.Graphs.Where(graph => graph.Separation is not null).Select(graph => graph.Name)];

    /// <summary>Gets the name of each graph from the catalog of good and bad controls.</summary>
    public static TheoryData<string> Controls =>
        [.. ReferenceGraphs.File.Graphs.Where(graph => graph.Control is not null).Select(graph => graph.Name)];

    [Fact]
    public void TheFileNamesItsCommandAndVersions()
    {
        Assert.Equal("Rscript graphs.R", ReferenceGraphs.File.Command);
        Assert.Equal(["R", "dagitty"], ReferenceGraphs.File.Versions.Keys);
        Assert.All(ReferenceGraphs.File.Versions.Values, version => Assert.NotEmpty(version));
        Assert.All(ReferenceGraphs.File.Graphs, graph => Assert.NotEmpty(graph.Source));
    }

    [Fact]
    public void OnlyGraphsOfMoreThanSevenVariablesLeaveOutSeparation()
    {
        Assert.All(ReferenceGraphs.File.Graphs,
            graph => Assert.Equal(graph.Variables.Count <= 7, graph.Separation is not null));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void RelativesMatchTheArrowsAndPaths(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;
        var oracle = new PathOracle(graph);
        var variables = Enumerable.Range(0, graph.Variables.Count);

        Assert.Equal(graph.Variables.Select(variable => variable.Name), reference.Relatives.Select(entry => entry.Variable));

        foreach (var entry in reference.Relatives)
        {
            var self = graph.IndexOf(entry.Variable);
            var parents = graph.Arrows.Where(arrow => arrow.To == entry.Variable).Select(arrow => arrow.From);
            var children = graph.Arrows.Where(arrow => arrow.From == entry.Variable).Select(arrow => arrow.To);
            var ancestors = variables.Where(i => i != self && (oracle.DescendantsAndSelf(i) & (1 << self)) != 0);

            Assert.Equal(graph.SetOf(parents), graph.SetOf(entry.Parents));
            Assert.Equal(graph.SetOf(children), graph.SetOf(entry.Children));
            Assert.Equal(ancestors.Sum(i => 1 << i), graph.SetOf(entry.Ancestors));
            Assert.Equal(oracle.DescendantsAndSelf(self) & ~(1 << self), graph.SetOf(entry.Descendants));
        }
    }

    [Theory]
    [MemberData(nameof(SeparationNames))]
    public void SeparationMatchesThePaths(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;
        var oracle = new PathOracle(graph);

        Assert.Equal(
            graph.Pairs.Select(pair => Line(graph, pair.First, pair.Second, Separating(oracle, graph.All, pair))),
            reference.Separation!.Select(entry => Line(graph, entry.First, entry.Second, entry.SeparatedBy)));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void MinimalSeparatorsMatchThePaths(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;
        var oracle = new PathOracle(graph);

        Assert.Equal(
            ObservedPairs(graph).Select(pair =>
                Line(graph, pair.First, pair.Second, Minimal(Separating(oracle, graph.Observed, pair)))),
            reference.MinimalSeparators.Select(entry => Line(graph, entry.First, entry.Second, entry.Sets)));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ValidAdjustmentSetsMatchThePaths(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;
        var oracle = new PathOracle(graph);

        Assert.Equal(
            Questions(graph).Select(ends => Line(graph, ends.Treatment, ends.Outcome, Valid(oracle, graph, ends))),
            reference.Adjustment.Select(entry => Line(graph, entry.Treatment, entry.Outcome, entry.Valid)));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void MinimalAdjustmentSetsMatchThePaths(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;
        var oracle = new PathOracle(graph);

        Assert.Equal(
            Questions(graph).Select(ends =>
                Line(graph, ends.Treatment, ends.Outcome, Minimal(Valid(oracle, graph, ends)))),
            reference.Adjustment.Select(entry => Line(graph, entry.Treatment, entry.Outcome, entry.Minimal)));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ValidAdjustmentSetsGiveTheTotalEffect(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;

        foreach (var model in LinearOracle.Choices(graph))
        {
            foreach (var entry in reference.Adjustment)
            {
                var (treatment, outcome) = (graph.IndexOf(entry.Treatment), graph.IndexOf(entry.Outcome));

                Assert.All(entry.Valid,
                    set => Assert.True(model.GivesTotalEffect(treatment, outcome, graph.SetOf(set))));
            }
        }
    }

    [Fact]
    public void EitherMiddleVariableSeparatesTheEndsOfAChain()
    {
        var ends = ReferenceGraphs.Find("chain").MinimalSeparators
            .Single(entry => entry is { First: "A", Second: "D" });

        Assert.Equal([["B"], ["C"]], ends.Sets);
    }

    [Fact]
    public void ADescendantOfTheOutcomeIsTheOnlyValidSetWhereNoCausalPathExists()
    {
        var question = ReferenceGraphs.Find("noCausalPath").AdjustmentFor("T", "Y");

        Assert.Equal([["D"]], question.Valid);
        Assert.Equal([["D"]], question.Minimal);
    }

    [Fact]
    public void TheFileHasEveryModelOfTheCatalog()
    {
        Assert.Equal(
            [.. Enumerable.Range(1, 18).Select(model => $"controlsModel{model}"), "controlsModel7Variation",
                "controlsModel11Variation"],
            ReferenceGraphs.File.Graphs.Where(graph => graph.Control is not null).Select(graph => graph.Name)
                .OrderBy(name => name.EndsWith("Variation", StringComparison.Ordinal)));
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public void TheValidSetsMatchTheVerdictOfTheCatalog(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var control = reference.Control!;
        var valid = reference.AdjustmentFor(control.Treatment, control.Outcome).Valid;
        var isValidWithout = valid.Any(set => set.Count == 0);
        var isValidWith = valid.Any(set => set is [var only] && only == control.Variable);

        switch (control.Verdict)
        {
            case "good":
                Assert.False(isValidWithout);
                Assert.True(isValidWith);
                break;
            case "neutral":
                Assert.True(isValidWithout);
                Assert.True(isValidWith);
                break;
            case "bad":
                // Model 10 has bias without the control too, and the control makes it larger.
                Assert.Equal(name != "controlsModel10", isValidWithout);
                Assert.False(isValidWith);
                break;
            case "undecidable":
                Assert.False(isValidWithout);
                Assert.False(isValidWith);
                break;
            default:
                Assert.Fail($"The verdict '{control.Verdict}' has no meaning here.");
                break;
        }
    }

    private static IEnumerable<(int First, int Second)> ObservedPairs(GraphRecord graph)
    {
        return graph.Pairs.Where(pair => !graph.Variables[pair.First].Latent && !graph.Variables[pair.Second].Latent);
    }

    private static IEnumerable<(int Treatment, int Outcome)> Questions(GraphRecord graph)
    {
        return ObservedPairs(graph).SelectMany(pair => new[] { pair, (pair.Second, pair.First) });
    }

    private static int[] Separating(PathOracle oracle, int variables, (int First, int Second) pair)
    {
        return [.. GraphRecord.Subsets(variables & ~(1 << pair.First) & ~(1 << pair.Second))
            .Where(set => oracle.AreSeparated(pair.First, pair.Second, set))];
    }

    private static int[] Valid(PathOracle oracle, GraphRecord graph, (int Treatment, int Outcome) ends)
    {
        return [.. GraphRecord.Subsets(graph.Observed & ~(1 << ends.Treatment) & ~(1 << ends.Outcome))
            .Where(set => oracle.IsValidAdjustment(ends.Treatment, ends.Outcome, set))];
    }

    /// <summary>Keeps the sets that have no other one inside them.</summary>
    private static IEnumerable<int> Minimal(int[] sets)
    {
        return sets.Where(set => !sets.Any(other => other != set && (other & ~set) == 0));
    }

    private static string Line(GraphRecord graph, string first, string second, IEnumerable<IReadOnlyList<string>> sets)
    {
        return Line(graph, graph.IndexOf(first), graph.IndexOf(second), sets.Select(graph.SetOf));
    }

    /// <summary>Writes the sets for one pair in a fixed order, so that a failure shows the names.</summary>
    private static string Line(GraphRecord graph, int first, int second, IEnumerable<int> sets)
    {
        return $"{graph.Variables[first].Name}, {graph.Variables[second].Name}: "
            + string.Join(' ', sets.Order().Select(graph.Describe));
    }
}
