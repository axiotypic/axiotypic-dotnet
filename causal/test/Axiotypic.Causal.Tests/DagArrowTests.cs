// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;

namespace Axiotypic.Causal;

public sealed class DagArrowTests
{
    [Fact]
    public void ArrowsKeepDeclarationOrderAlthoughTheTextGroupsThem()
    {
        var builder = new DagBuilder();
        var a = builder.Observed("a");
        var c = builder.Observed("c");
        var e = builder.Observed("e");
        builder.Observed("alone");
        var graph = builder.Arrow(c, e).Arrow(a, e).Arrow(c, a).Build();

        Assert.Equal([(c, e), (a, e), (c, a)], Ends(graph));
        Assert.Equal("- a -> e\n- c -> e\n- c -> a\n- alone\n", graph.ToString());
        List<string> split = [];
        foreach (var (from, to) in graph.Arrows)
        {
            split.Add(from.Id + to.Id);
        }

        Assert.Equal(["ce", "ae", "ca"], split);
    }

    [Fact]
    public void AGraphWithoutArrowsHasAnEmptyList()
    {
        Assert.Empty(new DagBuilder().Build().Arrows);
        var builder = new DagBuilder();
        builder.Observed("alone");
        Assert.Empty(builder.Build().Arrows);
    }

    [Theory]
    [InlineData("dag { A B C D B -> C A -> C D <- B {A C} -> D }", "B -> C, A -> C, B -> D, A -> D, C -> D")]
    [InlineData("dag { A -> { B -> C } }", "B -> C, A -> B, A -> C")]
    public void AnImportedGraphHasItsArrowsInTheOrderThatTheReaderDeclaresThem(string text, string expected)
    {
        Assert.Equal(expected, string.Join(", ", Dagitty.Read(text).Graph.Arrows));
    }

    [Fact]
    public void ALaterSnapshotAddsArrowsAndLeavesOutDiscardedOnes()
    {
        var builder = new DagBuilder();
        var a = builder.Observed("a");
        var b = builder.Observed("b");
        var c = builder.Observed("c");
        var first = builder.Arrow(a, b).Build();

        builder.Arrow(b, a);
        Assert.False(builder.TryBuild(out _, out _));
        builder.DiscardChanges();
        var second = builder.Arrow(b, c).Build();

        Assert.Equal([(a, b)], Ends(first));
        Assert.Equal([(a, b), (b, c)], Ends(second));
        Assert.Equal(first.Arrows[0], second.Arrows[0]);
    }

    [Fact]
    public void ACallerCannotChangeTheList()
    {
        var builder = new DagBuilder();
        var a = builder.Observed("a");
        var b = builder.Observed("b");
        var graph = builder.Arrow(a, b).Build();

        Assert.IsNotType<DagArrow[]>(graph.Arrows);
        var list = Assert.IsType<IList<DagArrow>>(graph.Arrows, exactMatch: false);
        Assert.Throws<NotSupportedException>(() => list[0] = list[0]);
        Assert.Throws<NotSupportedException>(list.Clear);
    }

    [Fact]
    public void ArrowsAreEqualIfTheyJoinTheSameHandlesInTheSameDirection()
    {
        // A finding makes its own arrows, so these are different objects.
        var graph = Dagitty.Read("dag { Z -> X Z -> Y X -> Y }").Graph;
        var finding = Assert.Single(graph.TotalEffect(graph.GetVariable("X"), graph.GetVariable("Y")).CheckAdjustment().Report.Diagnostics);
        Assert.Equal(graph.Arrows.Take(2), finding.Arrows);
        Assert.Equal(graph.Arrows[0].GetHashCode(), finding.Arrows[0].GetHashCode());
        Assert.True(graph.Arrows[0] == finding.Arrows[0]);

        // No graph can have an arrow and its reverse, and the constructor is internal, so make the reverse by reflection.
        var (from, to) = graph.Arrows[0];
        var constructor = typeof(DagArrow).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, [typeof(DagVariable), typeof(DagVariable)])!;
        Assert.Equal(graph.Arrows[0], constructor.Invoke([from, to]));
        Assert.NotEqual(graph.Arrows[0], constructor.Invoke([to, from]));

        var other = Dagitty.Read("dag { Z -> X Z -> Y X -> Y }").Graph;
        Assert.NotEqual(graph.Arrows[0], other.Arrows[0]);
        Assert.Equal(graph.Arrows[0].ToString(), other.Arrows[0].ToString());
    }

    [Fact]
    public void TheTextEscapesControlCharactersAndMarksLatentVariables()
    {
        var builder = new DagBuilder();
        var broken = builder.Latent("a\nb");
        var plain = builder.Observed("c");
        var graph = builder.Arrow(broken, plain).Build();

        Assert.Equal("a\\nb (latent) -> c", graph.Arrows[0].ToString());
        Assert.Equal($"- {graph.Arrows[0]}\n", graph.ToString());
    }

    private static IEnumerable<(DagVariable From, DagVariable To)> Ends(Dag graph) =>
        graph.Arrows.Select(arrow => (arrow.From, arrow.To));
}
