// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Testing;

namespace Axiotypic.Causal;

public sealed class DagTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AConditionedDescendantOpensTheTrailThroughALatentCollider()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var c = builder.AddLatentVariable("C");
        var d = builder.AddObservedVariable("D");
        builder.AddArrow(a, c);
        builder.AddArrow(b, c);
        builder.AddArrow(c, d);
        var graph = builder.Build();

        Assert.Equal([a, b, c, d], graph.TopologicalOrder);
        Assert.Equal([a, b], graph.Parents(c));
        Assert.Equal([d], graph.Children(c));
        Assert.Equal([c, a, b], graph.Ancestors(d));
        Assert.Equal([c, d], graph.Descendants(a));
        Assert.True(graph.CanReach(a, d));
        Assert.True(graph.IsDSeparated(a, b, [], out var absent));
        Assert.Null(absent);
        Assert.False(graph.IsDSeparated(a, b, [d, d], out var trail));
        Assert.Equal([a, c, b], trail.Variables);
        Assert.Equal([c], trail.Colliders);
        Assert.Equal([c, d], trail.OpeningRoute(c));
        Assert.Throws<ArgumentException>(() => trail.OpeningRoute(a));
        Assert.Equal(trail.Variables, Assert.Single(graph.SimplePaths(a, b, 1, Token)));
        Assert.False(graph.IsDSeparated(a, b, [c, d], out var direct));
        Assert.Equal([c], direct.OpeningRoute(c));
    }

    [Theory]
    [InlineData("A -> M M -> B", true, false)] // A chain.
    [InlineData("M -> A M -> B", true, false)] // A fork.
    [InlineData("A -> M B -> M", false, true)] // A collider.
    [InlineData("A -> C B -> C C -> M", false, true)] // A descendant of a collider.
    public void AMiddleVariableClosesAChainOrForkAndOpensACollider(string arrows, bool openAlone, bool openGivenM)
    {
        var graph = Dagitty.Read($"dag {{ {arrows} }}").Graph;
        var a = graph.GetVariable("A");
        var b = graph.GetVariable("B");
        var m = graph.GetVariable("M");

        Assert.Equal(!openAlone, graph.IsDSeparated(a, b));
        Check([], openAlone);
        Check([m], openGivenM);

        void Check(DagVariable[] given, bool open)
        {
            Assert.Equal(!open, graph.IsDSeparated(a, b, given));
            Assert.Equal(!open, graph.IsDSeparated(a, b, given, out var explained));
            Assert.Equal(open, graph.TryFindOpenTrail(a, b, given, out var trail));
            Assert.Equal(open, trail is not null);
            Assert.Equal(explained?.Variables, trail?.Variables);
            if (trail is not null)
            {
                Assert.Equal(a, trail.Variables[0]);
                Assert.Equal(b, trail.Variables[^1]);
                Assert.All(trail.Colliders, collider => Assert.Equal(m, trail.OpeningRoute(collider)[^1]));
            }
        }
    }

    [Fact]
    public void AnEmptyConditioningSetNeedsNoRoutesToConditionedVariables()
    {
        const int count = 4_096;
        var builder = new DagBuilder();
        var first = builder.AddObservedVariable("0");
        var last = first;
        for (var i = 1; i < count; i++)
        {
            var next = builder.AddObservedVariable(i.ToString(CultureInfo.InvariantCulture));
            builder.AddArrow(last, next);
            last = next;
        }

        var graph = builder.Build();
        Assert.False(graph.IsDSeparated(first, last));
        var before = AllocationCounter.Start();
        var separated = graph.IsDSeparated(first, last, Empty());
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.False(separated);
        // The two arrival flags per variable and a short queue fit in less than one reference per variable.
        Assert.InRange(allocated, 0, (count * IntPtr.Size) - 1);

        static IEnumerable<DagVariable> Empty()
        {
            yield break;
        }
    }

    [Fact]
    public void FindingATrailReadsTheConditioningSequenceOnce()
    {
        var graph = Dagitty.Read("dag { A -> C B -> C }").Graph;
        var a = graph.GetVariable("A");
        var b = graph.GetVariable("B");
        var c = graph.GetVariable("C");
        var reads = 0;

        Assert.True(graph.TryFindOpenTrail(a, b, Once(), out var trail));
        Assert.Equal([a, c, b], trail.Variables);
        Assert.Equal(1, reads);

        IEnumerable<DagVariable> Once()
        {
            Assert.Equal(1, ++reads);
            yield return c;
            yield return c;
        }
    }

    [Fact]
    public void TwoCollidersCanSharePartOfTheRouteToAConditionedDescendant()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var c = builder.AddObservedVariable("C");
        var d = builder.AddObservedVariable("D");
        var e = builder.AddObservedVariable("E");
        var f = builder.AddObservedVariable("F");
        var g = builder.AddObservedVariable("G");
        builder.AddArrow(a, b);
        builder.AddArrow(c, b);
        builder.AddArrow(c, d);
        builder.AddArrow(e, d);
        builder.AddArrow(b, f);
        builder.AddArrow(d, f);
        builder.AddArrow(f, g);
        var dag = builder.Build();

        Assert.False(dag.IsDSeparated(a, e, [g], out var trail));
        Assert.Equal([a, b, c, d, e], trail.Variables);
        Assert.Equal([b, d], trail.Colliders);
        Assert.Equal([b, f, g], trail.OpeningRoute(b));
        Assert.Equal([d, f, g], trail.OpeningRoute(d));
    }

    [Fact]
    public void PathsFollowBothDirectionsAndStopAtTheLimit()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var c = builder.AddObservedVariable("C");
        var d = builder.AddObservedVariable("D");
        builder.AddArrow(a, b);
        builder.AddArrow(c, b);
        builder.AddArrow(c, d);
        builder.AddArrow(b, d);
        var graph = builder.Build();

        Assert.Empty(graph.SimplePaths(a, d, 0, Token));
        Assert.Equal([a, b, c, d], Assert.Single(graph.SimplePaths(a, d, 1, Token)));
        Assert.Equal([[a, b, c, d], [a, b, d]], graph.SimplePaths(a, d, 3, Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.SimplePaths(a, d, -1, Token));
    }

    [Fact]
    public void ABranchCutOffByTheCurrentPathCanBecomeReachableAfterBacktracking()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var c = builder.AddObservedVariable("C");
        var dead = builder.AddObservedVariable("dead");
        var end = builder.AddObservedVariable("end");
        builder.AddArrow(a, dead);
        builder.AddArrow(a, b);
        builder.AddArrow(a, c);
        builder.AddArrow(c, b);
        builder.AddArrow(b, end);
        var graph = builder.Build();

        // From A, B the route via C would have to revisit B. From A alone it can still reach the end.
        Assert.Equal([[a, b, end], [a, c, b, end]], graph.SimplePaths(a, end, 3, Token));
    }

    [Fact]
    public void APathLimitDoesNotRequireExploringEveryPermutationOfADeadEnd()
    {
        var builder = new DagBuilder();
        var first = builder.AddObservedVariable("first");
        var second = builder.AddObservedVariable("second");
        var branch = "ABCDEFGHIJKLMNOP".Select(letter => builder.AddObservedVariable($"{letter}")).ToArray();
        for (var i = 0; i < branch.Length; i++)
        {
            builder.AddArrow(first, branch[i]);
            for (var j = 0; j < i; j++)
            {
                builder.AddArrow(branch[j], branch[i]);
            }
        }

        builder.AddArrow(first, second);
        var dag = builder.Build();
        Assert.Equal([first, second], Assert.Single(dag.SimplePaths(first, second, 1, Token)));
    }

    [Fact]
    public void QueriesRejectForeignHandlesAndOverlappingArguments()
    {
        var builder = new DagBuilder();
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var other = new DagBuilder().AddObservedVariable("A");
        builder.AddArrow(a, b);
        var dag = builder.Build();

        Assert.Throws<ArgumentException>(() => dag.Parents(other));
        Assert.Throws<ArgumentException>(() => dag.Children(other));
        Assert.Throws<ArgumentException>(() => dag.Ancestors(other));
        Assert.Throws<ArgumentException>(() => dag.Descendants(other));
        Assert.Throws<ArgumentException>(() => dag.CanReach(a, other));
        Assert.Throws<ArgumentException>(() => dag.CanReach(a, a));
        Assert.Throws<ArgumentException>(() => dag.SimplePaths(other, b, 1, Token));
        Assert.Throws<ArgumentException>(() => dag.SimplePaths(b, b, 0, Token));
        Assert.Throws<ArgumentException>("first", () => dag.IsDSeparated(other, b, []));
        Assert.Throws<ArgumentException>("second", () => dag.IsDSeparated(a, other, []));
        Assert.Throws<ArgumentException>(() => dag.IsDSeparated(a, a, []));
        Assert.Throws<ArgumentException>("given", () => dag.IsDSeparated(a, b, [other]));
        Assert.Throws<ArgumentException>("given", () => dag.IsDSeparated(a, b, [a]));
        Assert.Throws<ArgumentException>("given", () => dag.IsDSeparated(a, b, [b]));
        Assert.Throws<ArgumentNullException>("given", () => dag.IsDSeparated(a, b, null!));
        Assert.Throws<ArgumentNullException>("given", () => dag.IsDSeparated(a, b, [null!]));
        Assert.Throws<ArgumentNullException>("first", () => dag.IsDSeparated(null!, b));
        Assert.Throws<ArgumentNullException>("second", () => dag.IsDSeparated(a, null!));
        Assert.Throws<ArgumentException>("first", () => dag.IsDSeparated(other, b));
        Assert.Throws<ArgumentException>("second", () => dag.IsDSeparated(a, other));
        Assert.Throws<ArgumentException>("second", () => dag.IsDSeparated(a, a));
        Assert.Throws<ArgumentNullException>("first", () => dag.TryFindOpenTrail(null!, b, [], out _));
        Assert.Throws<ArgumentException>("first", () => dag.TryFindOpenTrail(other, b, [], out _));
        Assert.Throws<ArgumentException>("second", () => dag.TryFindOpenTrail(a, other, [], out _));
        Assert.Throws<ArgumentException>("second", () => dag.TryFindOpenTrail(a, a, [], out _));
        Assert.Throws<ArgumentException>("given", () => dag.TryFindOpenTrail(a, b, [other], out _));
        Assert.Throws<ArgumentException>("given", () => dag.TryFindOpenTrail(a, b, [a], out _));
        Assert.Throws<ArgumentException>("given", () => dag.TryFindOpenTrail(a, b, [b], out _));
        Assert.Throws<ArgumentNullException>("given", () => dag.TryFindOpenTrail(a, b, null!, out _));
        Assert.Throws<ArgumentNullException>("given", () => dag.TryFindOpenTrail(a, b, [null!], out _));
    }
}
