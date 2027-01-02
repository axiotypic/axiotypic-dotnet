// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Causal;

public sealed class DagBuilderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void BothBuildMethodsReportEveryFaultAndNameTheOffendingDeclarations()
    {
        var builder = new DagBuilder();
        var empty = builder.AddObservedVariable("");
        var early = builder.AddObservedVariable("a", time: 1);
        var late = builder.AddLatentVariable("A", time: 2);
        var duplicate = builder.AddLatentVariable("a");
        var foreign = new DagBuilder().AddObservedVariable("a");
        builder.AddArrow(early, early);
        builder.AddArrow(foreign, late);
        builder.AddArrow(early, late);
        builder.AddArrow(early, late);
        builder.AddArrow(late, early);

        Assert.False(builder.TryBuild(out var graph, out var faults));
        Assert.Null(graph);
        Check(faults);
        Check(Assert.Throws<DagBuildException>(builder.Build).Faults);

        static void Fault(DagFault fault, DagFaultCode code, params DagVariable[] variables)
        {
            Assert.Equal(code, fault.Code);
            Assert.Equal(variables, fault.Variables);
        }

        void Check(IReadOnlyList<DagFault> errors)
        {
            Assert.Collection(errors,
                fault => Fault(fault, DagFaultCode.EmptyId, empty),
                fault => Fault(fault, DagFaultCode.DuplicateId, duplicate),
                fault => Fault(fault, DagFaultCode.SelfLoop, early, early),
                fault => Fault(fault, DagFaultCode.ForeignHandle, foreign, late),
                fault => Fault(fault, DagFaultCode.DuplicateArrow, early, late),
                fault => Fault(fault, DagFaultCode.TimeOrder, late, early),
                fault => Fault(fault, DagFaultCode.Cycle, early, late, early));
        }
    }

    [Fact]
    public void RepeatedFaultsKeepTheirDetailsWithoutGrowingTheExceptionMessage()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("a\nb");
        var b = builder.AddLatentVariable("b");
        builder.AddArrow(a, a);
        var single = Assert.Throws<DagBuildException>(builder.Build);
        builder.AddArrow(b, b);
        var repeated = Assert.Throws<DagBuildException>(builder.Build);

        Assert.Contains(nameof(DagFaultCode.SelfLoop), single.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(a.Id, single.Message, StringComparison.Ordinal);
        Assert.Equal(single.Message, repeated.Message);
        Assert.Collection(repeated.Faults,
            fault => Assert.Equal([a, a], fault.Variables),
            fault => Assert.Equal([b, b], fault.Variables));
    }

    [Fact]
    public void TheTextOfAFaultGivesItsCodeAndNamesItsVariables()
    {
        var builder = new DagBuilder();
        var empty = builder.AddObservedVariable("");
        builder.AddObservedVariable(" ");
        var a = builder.AddObservedVariable("a", time: 1);
        var b = builder.AddLatentVariable("b", time: 2);
        var broken = builder.AddObservedVariable("c\nd");
        builder.AddLatentVariable("a");
        builder.AddObservedVariable("c\nd");
        builder.AddLatentVariable("\t");
        builder.AddArrow(empty, empty);
        builder.AddArrow(new DagBuilder().AddObservedVariable("other"), a);
        builder.AddArrow(a, broken);
        builder.AddArrow(a, broken);
        builder.AddArrow(a, b);
        builder.AddArrow(b, a);

        Assert.False(builder.TryBuild(out _, out var faults));
        Assert.Equal(
            [
                "EmptyId: \"\"",
                "EmptyId: \" \"",
                "DuplicateId: a (latent)",
                "DuplicateId: c\\nd",
                "EmptyId: \"\\t\" (latent)",
                "SelfLoop: \"\" -> \"\"",
                "ForeignHandle: other -> a",
                "DuplicateArrow: a -> c\\nd",
                "TimeOrder: b (latent) -> a",
                "Cycle: a -> b (latent) -> a",
            ],
            faults.Select(fault => fault.ToString()));
        Assert.Equal(Enum.GetValues<DagFaultCode>(), faults.Select(fault => fault.Code).Distinct().Order());
    }

    [Fact]
    public void AReportedCycleUsesOnlyDeclaredArrowsAndClosesAtItsStart()
    {
        var builder = new DagBuilder();
        var nodes = "ABCDEFGH".Select(letter => builder.AddObservedVariable($"{letter}")).ToArray();
        (int From, int To)[] edges = [(0, 1), (1, 2), (2, 3), (2, 4), (4, 1), (5, 6), (6, 5), (4, 7)];
        foreach (var (from, to) in edges)
        {
            builder.AddArrow(nodes[from], nodes[to]);
        }

        var fault = Assert.Single(Assert.Throws<DagBuildException>(builder.Build).Faults);
        Assert.Equal(DagFaultCode.Cycle, fault.Code);
        var cycle = fault.Variables;
        Assert.True(cycle.Count >= 3);
        Assert.Same(cycle[0], cycle[^1]);
        Assert.Distinct(cycle.Skip(1));
        for (var i = 1; i < cycle.Count; i++)
        {
            Assert.Contains(edges, edge => nodes[edge.From] == cycle[i - 1] && nodes[edge.To] == cycle[i]);
        }
    }

    [Fact]
    public void DiscardRestoresTheLastSnapshotAndDoesNotReviveDiscardedHandles()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("A");
        var b = builder.AddLatentVariable("B");
        builder.AddArrow(a, b);
        Assert.True(builder.TryBuild(out var original, out var faults));
        Assert.Empty(faults);

        var stale = builder.AddObservedVariable("C");
        builder.AddArrow(b, a);
        Assert.False(builder.TryBuild(out _, out _));
        builder.DiscardChanges();
        var c = builder.AddObservedVariable("C");
        builder.AddArrow(b, c);
        var extended = builder.Build();
        Assert.Equal([a, b], original.Variables);
        Assert.Empty(original.Children(b));
        Assert.Throws<ArgumentException>(() => original.Parents(c));
        Assert.Throws<ArgumentException>(() => extended.Parents(stale));
        Assert.Equal([b, c], extended.Descendants(a));
        builder.AddArrow(a, stale);
        Assert.False(builder.TryBuild(out _, out faults));
        Assert.Equal(DagFaultCode.ForeignHandle, Assert.Single(faults).Code);
        builder.DiscardChanges();
        Assert.Equal([b, c], builder.Build().Descendants(a));
    }

    [Fact]
    public void AFailedFirstBuildCanBeDiscardedAndNullArgumentsAddNothing()
    {
        var builder = new DagBuilder();
        builder.AddObservedVariable(" ");
        Assert.False(builder.TryBuild(out _, out var faults));
        Assert.Equal(DagFaultCode.EmptyId, Assert.Single(faults).Code);
        builder.DiscardChanges();
        Assert.Empty(builder.Build().Variables);
        var a = builder.AddObservedVariable("A");
        Assert.Throws<ArgumentNullException>(() => builder.AddLatentVariable(null!));
        Assert.Throws<ArgumentNullException>(() => builder.AddArrow(a, null!));
        Assert.Throws<ArgumentNullException>(() => builder.AddArrow(null!, a));
        Assert.Same(a, Assert.Single(builder.Build().Variables));
    }

    [Fact]
    public void AnArrowMayJoinEqualTimesOrOmitEitherTimeButCannotGoBackwards()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("A", time: 2);
        var b = builder.AddLatentVariable("a", time: 2);
        var c = builder.AddObservedVariable("C");
        var d = builder.AddObservedVariable("D", time: 1);
        var isolated = builder.AddObservedVariable("isolated");
        builder.AddArrow(a, b);
        builder.AddArrow(b, c);
        builder.AddArrow(c, d);
        var dag = builder.Build();

        Assert.Equal("A", a.Id);
        Assert.Equal("a", b.Id);
        Assert.True(b.IsLatent);
        Assert.Equal(2, b.Time);
        Assert.Null(c.Time);
        Assert.Contains(isolated, dag.TopologicalOrder);
        Assert.Empty(dag.Parents(isolated));
        Assert.Empty(dag.Children(isolated));
        Assert.True(dag.IsDSeparated(isolated, a, []));
        builder.AddArrow(a, d);
        builder.AddArrow(b, d);
        Assert.False(builder.TryBuild(out _, out var errors));
        Assert.Equal([DagFaultCode.TimeOrder, DagFaultCode.TimeOrder], errors.Select(error => error.Code));
    }

    [Fact]
    public void ALongChainUsesNoRecursiveGraphWalk()
    {
        const int count = 30_000;
        var builder = new DagBuilder();
        var first = builder.AddObservedVariable("start");
        var last = first;
        for (var i = 1; i < count; i++)
        {
            var next = builder.AddObservedVariable(i.ToString(CultureInfo.InvariantCulture));
            builder.AddArrow(last, next);
            last = next;
        }

        var graph = builder.Build();
        Assert.Equal(count - 1, graph.Ancestors(last).Count);
        Assert.True(graph.CanReach(first, last));
        Assert.Equal(count, Assert.Single(graph.SimplePaths(last, first, 1, Token)).Count);
        Assert.False(graph.IsDSeparated(first, last, [], out var trail));
        Assert.Equal(count, trail.Variables.Count);
        Assert.True(graph.IsDSeparated(first, last, [graph.Variables[1]]));
        builder.AddArrow(last, first);
        Assert.False(builder.TryBuild(out _, out var faults));
        Assert.Equal(count + 1, Assert.Single(faults).Variables.Count);
    }
}
