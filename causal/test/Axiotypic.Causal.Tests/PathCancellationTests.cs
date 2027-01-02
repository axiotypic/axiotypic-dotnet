// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Testing;

namespace Axiotypic.Causal;

public sealed class PathCancellationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(int.MaxValue)]
    public void ATokenThatIsNeverCanceledChangesNothing(int limit)
    {
        var (graph, first, second, expected) = TwoPathsAndADeadEnd();
        Func<DagVariable, DagVariable, int, IEnumerable<IReadOnlyList<DagVariable>>> original = graph.EnumerateSimplePaths;
        Assert.Equal(expected.Take(limit), original(first, second, limit));
        Assert.Equal(expected.Take(limit), graph.EnumerateSimplePaths(first, second, limit, Token));
        Assert.Equal(expected.Take(limit), graph.EnumerateSimplePaths(first, second, limit, CancellationToken.None));
    }

    [Fact]
    public void TheCallChecksItsArgumentsAtOnceEvenIfTheTokenIsCanceled()
    {
        var (graph, first, second, _) = TwoPathsAndADeadEnd();
        var foreign = new DagBuilder().Observed("A");
        var canceled = new CancellationToken(canceled: true);

        Assert.Throws<ArgumentNullException>("first", () => graph.EnumerateSimplePaths(null!, second, 1, canceled));
        Assert.Throws<ArgumentNullException>("second", () => graph.EnumerateSimplePaths(first, null!, 1, canceled));
        Assert.Throws<ArgumentException>("first", () => graph.EnumerateSimplePaths(foreign, second, 1, canceled));
        Assert.Throws<ArgumentException>("second", () => graph.EnumerateSimplePaths(first, foreign, 1, canceled));
        Assert.Throws<ArgumentException>("second", () => graph.EnumerateSimplePaths(first, first, 0, canceled));
        Assert.Throws<ArgumentOutOfRangeException>("limit", () => graph.EnumerateSimplePaths(first, second, -1, canceled));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ACanceledTokenThrowsWhenTheEnumerationStarts(int limit)
    {
        var (graph, first, second, _) = TwoPathsAndADeadEnd();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var steps = 0;
        var before = graph.EnumerateSimplePaths(first, second, limit, _ => steps++, source.Token);
        source.Cancel();
        var after = graph.EnumerateSimplePaths(first, second, limit, _ => steps++, source.Token);

        foreach (var paths in new[] { before, after })
        {
            var error = Assert.Throws<OperationCanceledException>(() => paths.ToArray());
            Assert.Equal(source.Token, error.CancellationToken);
        }

        Assert.Equal(0, steps);
    }

    [Theory]
    [InlineData(1)] // The limit is reached, so only the request itself can throw.
    [InlineData(3)]
    public void CancellationBetweenRequestsStopsTheNextOneAndKeepsTheEarlierPath(int limit)
    {
        var (graph, first, second, expected) = TwoPathsAndADeadEnd();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var paths = graph.EnumerateSimplePaths(first, second, limit, source.Token).GetEnumerator();
        Assert.True(paths.MoveNext());
        var path = paths.Current;
        source.Cancel();

        var error = Assert.Throws<OperationCanceledException>(() => paths.MoveNext());
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(expected[0], path);
    }

    [Fact]
    public void CancellationDuringTheSearchStopsItBeforeTheNextStepWhereverItHappens()
    {
        var (graph, first, second, expected) = TwoPathsAndADeadEnd();

        // Record the step that finds each path. The search also works before the first, between the two and after the last.
        var total = 0;
        List<int> found = [];
        foreach (var _ in graph.EnumerateSimplePaths(first, second, int.MaxValue, _ => total++, Token))
        {
            found.Add(total);
        }

        Assert.Equal(expected.Length, found.Count);
        Assert.True(found[0] > 1 && found[1] > found[0] + 1 && total > found[1]);

        for (var stop = 1; stop <= total; stop++)
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var steps = 0;
            List<IReadOnlyList<DagVariable>> paths = [];
            var error = Assert.Throws<OperationCanceledException>(() =>
            {
                foreach (var path in graph.EnumerateSimplePaths(first, second, int.MaxValue, Expanding, source.Token))
                {
                    paths.Add(path);
                }
            });

            Assert.Equal(source.Token, error.CancellationToken);
            Assert.Equal(stop, steps);
            Assert.Equal(expected.Take(found.Count(step => step <= stop)), paths);

            void Expanding(DagVariable current)
            {
                if (++steps == stop)
                {
                    source.Cancel();
                }
            }
        }

        Assert.Equal(expected, graph.EnumerateSimplePaths(first, second, int.MaxValue, Token));
    }

    [Fact]
    public void ARequestThatNeedsNoSearchAllocatesNothingForTheGraph()
    {
        // The search needs at least one byte for each variable, so a smaller count shows that it did not prepare.
        const int count = 20_000;
        var builder = new DagBuilder();
        for (var i = 0; i < count; i++)
        {
            builder.Observed($"V{i}");
        }

        var graph = builder.Build();
        var (first, second) = (graph.Variables[0], graph.Variables[1]);
        Func<DagVariable, DagVariable, int, IEnumerable<IReadOnlyList<DagVariable>>> original = graph.EnumerateSimplePaths;
        Assert.Equal(0, AllocationCounter.Allocated(() => original(first, second, 0)));

        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        Assert.InRange(AllocationCounter.Allocated(() => Ends(0)), 0, count - 1);
        source.Cancel();
        Assert.InRange(AllocationCounter.Allocated(() => Throws(0)), 0, count - 1);
        Assert.InRange(AllocationCounter.Allocated(() => Throws(1)), 0, count - 1);

        object Ends(int limit)
        {
            using var paths = graph.EnumerateSimplePaths(first, second, limit, source.Token).GetEnumerator();
            Assert.False(paths.MoveNext());
            return paths;
        }

        object Throws(int limit)
        {
            using var paths = graph.EnumerateSimplePaths(first, second, limit, source.Token).GetEnumerator();
            try
            {
                paths.MoveNext();
            }
            catch (OperationCanceledException)
            {
                return paths;
            }

            throw new InvalidOperationException("The canceled token must throw.");
        }
    }

    // From A the search first exhausts the dead end D, E. It then finds A, B, Y and A, C, B, Y.
    private static (Dag Graph, DagVariable First, DagVariable Second, DagVariable[][] Paths) TwoPathsAndADeadEnd()
    {
        var builder = new DagBuilder();
        var a = builder.Observed("A");
        var b = builder.Observed("B");
        var c = builder.Observed("C");
        var d = builder.Observed("D");
        var e = builder.Observed("E");
        var y = builder.Observed("Y");
        var graph = builder.Arrow(a, d).Arrow(d, e).Arrow(a, b).Arrow(a, c).Arrow(c, b).Arrow(b, y).Build();
        return (graph, a, y, [[a, b, y], [a, c, b, y]]);
    }
}
