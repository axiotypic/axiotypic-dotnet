// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Causal;

public sealed class DagittyReferenceTests
{
    [Fact]
    public void TheReaderMatchesDagittyInsideTheSubsetAndLocatesEachExcludedConstruct()
    {
        var reference = Load<Reference>("dagitty.json");
        Assert.NotEmpty(reference.Cases);
        foreach (var item in reference.Cases)
        {
            if (item.Line != 0)
            {
                var fault = DagittyParseTests.FailEveryWay(item.Text);
                Assert.Equal((item.Line, item.Column), (fault.Line, fault.Column));
                continue;
            }

            var result = DagittyParseTests.ReadEveryWay(item.Text);
            Check(result);
            Check(DagittyParseTests.ReadEveryWay(result.Write()));

            void Check(Dagitty document)
            {
                var graph = document.Graph;
                SameNames(item.Variables, graph.Variables);
                SameNames(item.Latent, graph.Variables.Where(v => v.IsLatent));
                SameNames(item.Treatments, document.Treatments);
                SameNames(item.Outcomes, document.Outcomes);
                SameNames(item.Adjusted, document.Adjusted);
                Assert.Equal(item.Positions.Count, document.Positions.Count);
                foreach (var position in item.Positions)
                {
                    var variable = graph.GetVariable(position.Id);
                    Assert.Equal((position.X, position.Y), document.Positions[variable]);
                }

                Assert.All(item.Arrows, edge => Assert.Equal("->", edge.Mark));
                Assert.Equal(Arrows(item.Arrows.Select(a => new ArrowRecord(a.From, a.To))), Arrows(graph));
            }
        }

        static void SameNames(IEnumerable<string> expected, IEnumerable<DagVariable> actual) =>
            Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Select(v => v.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryReferenceGraphHasTheTextCheckedByDagittyAndComesBackInDeclarationOrder()
    {
        var texts = Load<Dictionary<string, string>>("dagitty-written.json");
        Assert.NotEmpty(texts);
        Assert.Equal(ReferenceGraphs.File.Graphs.Select(g => g.Name), texts.Keys);
        foreach (var item in ReferenceGraphs.File.Graphs)
        {
            var graph = DagReferenceTests.Build(item.Graph);
            var text = Dagitty.Write(graph);
            Assert.Equal(texts[item.Name], text);
            CheckRoundTrip(graph, text);
        }
    }

    [Fact]
    public void AThousandRandomGraphsKeepTheirIdsOrderLatentVariablesAndArrows()
    {
        const int Seed = 1398;
#pragma warning disable CA5394 // Test data needs a repeatable sequence.
        var random = new Random(Seed);
        string[] ids = ["A", "a", "a b", "a;b", "a\"b", "意見", "é", "e\u0301", "x\\\"y", "a -> b", "}", "🙂"];
        for (var trial = 0; trial < 1_000; trial++)
        {
            random.Shuffle(ids);
            var builder = new DagBuilder();
            var variables = ids.Take(random.Next(ids.Length + 1))
                .Select(id => random.Next(3) == 0 ? builder.AddLatentVariable(id) : builder.AddObservedVariable(id)).ToArray();
            random.Shuffle(variables);
            var density = random.NextDouble();
            for (var i = 0; i < variables.Length; i++)
            {
                for (var j = 0; j < i; j++)
                {
                    if (random.NextDouble() < density)
                    {
                        builder.AddArrow(variables[j], variables[i]);
                    }
                }
            }

            var graph = builder.Build();
            var error = Record.Exception(() => CheckRoundTrip(graph, Dagitty.Write(graph)));
            Assert.True(error is null, $"Seed {Seed}, trial {trial}. {error}");
        }
#pragma warning restore CA5394
    }

    private static void CheckRoundTrip(Dag graph, string text)
    {
        var result = Dagitty.Read(text);
        Assert.Empty(result.Notes);
        Assert.Equal(graph.Variables.Select(v => (v.Id, v.IsLatent)), result.Graph.Variables.Select(v => (v.Id, v.IsLatent)));
        Assert.Equal(Arrows(graph), Arrows(result.Graph));
        Assert.Equal(text, result.Write());
    }

    private static IEnumerable<ArrowRecord> Arrows(Dag graph) =>
        Arrows(graph.Variables.SelectMany(v => graph.Children(v).Select(w => new ArrowRecord(v.Id, w.Id))));

    private static IEnumerable<ArrowRecord> Arrows(IEnumerable<ArrowRecord> arrows) =>
        arrows.OrderBy(a => a.From, StringComparer.Ordinal).ThenBy(a => a.To, StringComparer.Ordinal);

    private static T Load<T>(string name) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", name)),
            JsonSerializerOptions.Web)!;

    private sealed record Reference(IReadOnlyList<Case> Cases);

    private sealed record Case(string Text, int Line, int Column, IReadOnlyList<string> Variables,
        IReadOnlyList<string> Latent, IReadOnlyList<string> Treatments, IReadOnlyList<string> Outcomes,
        IReadOnlyList<string> Adjusted, IReadOnlyList<Point> Positions, IReadOnlyList<Edge> Arrows);

    private sealed record Point(string Id, double X, double Y);

    private sealed record Edge(string From, string Mark, string To);
}
