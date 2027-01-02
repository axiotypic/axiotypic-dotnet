// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using Axiotypic.Testing;

namespace Axiotypic.Causal;

/// <summary>Checks the independencies that a graph implies against DAGitty and the independent path oracle.</summary>
public sealed class IndependenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheTutoringGraphImpliesThreeStatements()
    {
        var report = DagReferenceTests.Build(ReferenceGraphs.Find("tutoring").Graph).FindImpliedIndependencies(10, Token);

        Assert.True(report.IsComplete);
        Assert.Equal(
            ["prior, practice: tutoring", "prior, reply: tutoring, passed", "practice, reply: tutoring, passed"],
            report.Statements.Select(Line));
    }

    [Fact]
    public void TheEarlierOfTwoSmallestSetsSeparatesTheEndsOfAChain()
    {
        var report = DagReferenceTests.Build(ReferenceGraphs.Find("chain").Graph).FindImpliedIndependencies(10, Token);

        Assert.Equal(["A, C: B", "A, D: B", "B, D: C"], report.Statements.Select(Line));
    }

    [Fact]
    public void OneVariableIsChosenOverTwoThatWereDeclaredBeforeIt()
    {
        var report = DagReferenceTests.Build(ReferenceGraphs.Find("unequalSeparators").Graph).FindImpliedIndependencies(10, Token);

        Assert.Equal(["X, B1: A", "X, B2: A", "X, Y: A", "B1, B2: A", "A, Y: B1, B2"], report.Statements.Select(Line));
    }

    [Fact]
    public void TheSetWithTheEarliestVariableIsFirstAmongSetsOfOneSize()
    {
        // {A, D}, {B, C} and {B, D} separate X and Y. A set with A comes first, although both members of {B, C} precede D.
        var builder = new DagBuilder();
        var x = builder.Observed("X");
        var y = builder.Observed("Y");
        var a = builder.Observed("A");
        var b = builder.Observed("B");
        var c = builder.Observed("C");
        var d = builder.Observed("D");
        var graph = builder.Arrow(x, a).Arrow(a, b).Arrow(b, y).Arrow(x, d).Arrow(d, c).Arrow(c, y).Arrow(d, b).Build();

        Assert.True(graph.IsDSeparated(x, y, [b, c]));
        Assert.Equal("X, Y: A, D", Line(graph.FindImpliedIndependencies(1, Token).Statements[0]));
    }

    [Theory]
    [MemberData(nameof(ReferenceGraphTests.Names), MemberType = typeof(ReferenceGraphTests))]
    public void EachStatementHasTheFirstOfTheSmallestSetsFromDagitty(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var report = DagReferenceTests.Build(reference.Graph).FindImpliedIndependencies(int.MaxValue, Token);

        // The file lists the pairs and the sets of one size in the order of the variables.
        Assert.True(report.IsComplete);
        Assert.Equal(
            reference.MinimalSeparators.Where(entry => entry.Sets.Count > 0)
                .Select(entry => $"{entry.First}, {entry.Second}: {string.Join(", ", entry.Sets.MinBy(set => set.Count)!)}"),
            report.Statements.Select(Line));
    }

    [Fact]
    public void TheReferenceGraphsHaveAStatementFor72Of205ObservedPairs()
    {
        // The graph unequalSeparators has 5 of the statements and 10 of the pairs.
        var pairs = ReferenceGraphs.File.Graphs.SelectMany(graph => graph.MinimalSeparators).ToArray();
        Assert.Equal(205, pairs.Length);
        Assert.Equal(72, pairs.Count(pair => pair.Sets.Count > 0));
        Assert.Equal(72, ReferenceGraphs.File.Graphs.Sum(graph =>
            DagReferenceTests.Build(graph.Graph).FindImpliedIndependencies(int.MaxValue, Token).Statements.Count));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void EveryChoiceOfLatentVariablesMatchesThePathsOnAllGraphsOfFiveOrderedNodes()
    {
        var checks = 0;
        foreach (var (number, graph) in GraphRecord.FiveNodeGraphs())
        {
            var oracle = new PathOracle(graph);
            foreach (var latent in GraphRecord.Subsets(graph.All))
            {
                VariableRecord[] variables = [.. graph.Variables
                    .Select((variable, i) => variable with { Latent = (latent & (1 << i)) != 0 })];
                CheckAgainstEverySet(graph with { Variables = variables }, oracle, $"Graph {number}");
                checks++;
            }
        }

        Assert.Equal(32_768, checks);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AnyOrderOfDeclarationMatchesThePathsOnAThousandSeededGraphs()
    {
        // With five variables, sets of one size have the same order whether the first or the last member decides it. These
        // graphs have six or more, and their arrows can go against the order of the variables.
        const int seed = 1396;
        var random = new Random(seed);
        for (var sample = 0; sample < 1_000; sample++)
        {
#pragma warning disable CA5394 // A fixed seed makes the test graphs reproducible.
            VariableRecord[] variables = [.. "ABCDEFGH".Take(random.Next(6, 9))
                .Select(name => new VariableRecord($"{name}", Latent: random.Next(5) == 0))];
            var probability = random.NextDouble() * 0.5 + 0.2;
            ArrowRecord[] arrows = [.. new GraphRecord(variables, []).Pairs
                .Where(_ => random.NextDouble() < probability)
                .Select(pair => new ArrowRecord(variables[pair.First].Name, variables[pair.Second].Name))];
            random.Shuffle(variables);
            random.Shuffle(arrows);
#pragma warning restore CA5394
            GraphRecord graph = new(variables, arrows);
            CheckAgainstEverySet(graph, new PathOracle(graph), $"Seed {seed}, sample {sample}");
        }
    }

    [Theory]
    [MemberData(nameof(ReferenceGraphTests.Names), MemberType = typeof(ReferenceGraphTests))]
    public void TheListIsCompleteOnlyWhenTheLimitReachesTheNumberOfStatements(string name)
    {
        var dag = DagReferenceTests.Build(ReferenceGraphs.Find(name).Graph);
        Func<int, IndependenceReport> withoutToken = dag.FindImpliedIndependencies;
        var all = withoutToken(int.MaxValue).Statements.Select(Line).ToArray();
        for (var limit = 0; limit <= all.Length + 1; limit++)
        {
            foreach (var report in new[] { withoutToken(limit), dag.FindImpliedIndependencies(limit, Token) })
            {
                Assert.Equal(limit >= all.Length, report.IsComplete);
                Assert.Equal(all.Take(limit), report.Statements.Select(Line));
            }
        }
    }

    [Fact]
    public void AnInvalidLimitPrecedesCancellationAndCancellationPrecedesAnyResult()
    {
        var graph = new DagBuilder().Build();
        Func<int, IndependenceReport> withoutToken = graph.FindImpliedIndependencies;
        var canceled = new CancellationToken(canceled: true);

        Assert.Throws<ArgumentOutOfRangeException>("maxResults", () => withoutToken(-1));
        Assert.Throws<ArgumentOutOfRangeException>("maxResults", () => graph.FindImpliedIndependencies(-1, canceled));
        var error = Assert.Throws<OperationCanceledException>(() => graph.FindImpliedIndependencies(0, canceled));
        Assert.Equal(canceled, error.CancellationToken);

        var report = graph.FindImpliedIndependencies(0, Token);
        Assert.True(report.IsComplete);
        Assert.Empty(report.Statements);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public void CancellationStopsTheSearchAtTheNextStepWhereverItHappens(int limit)
    {
        var dag = DagReferenceTests.Build(ReferenceGraphs.Find("tutoring").Graph);
        var steps = 0;
        var expected = dag.FindImpliedIndependencies(limit, _ => steps++, Token);
        Assert.InRange(steps, 1, int.MaxValue);

        for (var last = 1; last <= steps; last++)
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var step = 0;
            var error = Assert.Throws<OperationCanceledException>(() => dag.FindImpliedIndependencies(limit, _ =>
            {
                if (++step == last)
                {
                    source.Cancel();
                }
            }, source.Token));
            Assert.Equal(source.Token, error.CancellationToken);
            Assert.Equal(last, step);
        }

        Assert.Equal(expected.Statements.Select(Line), dag.FindImpliedIndependencies(limit, Token).Statements.Select(Line));
    }

    [Fact]
    public void TheNumberOfSmallestSetsDoesNotSlowTheSearch()
    {
        // Each of the 40 paths X -> A -> B -> Y can be blocked at A or at B, so there are 2^40 smallest sets.
        var builder = new DagBuilder();
        var x = builder.Observed("X");
        var y = builder.Observed("Y");
        DagVariable[] near = [.. Enumerable.Range(0, 40).Select(i => builder.Observed($"A{i}"))];
        foreach (var variable in near)
        {
            var far = builder.Observed($"B of {variable}");
            builder.Arrow(x, variable).Arrow(variable, far).Arrow(far, y);
        }

        var report = builder.Build().FindImpliedIndependencies(1, Token);

        Assert.False(report.IsComplete);
        Assert.Equal(near, Assert.Single(report.Statements).Given);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ThePairBeyondTheLimitNeedsOneSearchAndNotItsSet(int limit)
    {
        // The smallest set for X and Y has all 1,000 variables between them, and finding it takes a search for each one.
        var builder = new DagBuilder();
        var x = builder.Observed("X");
        for (var i = 0; i < limit; i++)
        {
            // This pair is unconditionally independent and needs no flow search.
            builder.Observed("alone");
        }

        var y = builder.Observed("Y");
        for (var i = 0; i < 1_000; i++)
        {
            var middle = builder.Observed($"M{i}");
            builder.Arrow(x, middle).Arrow(middle, y);
        }

        var graph = builder.Build();
        var steps = 0;
        var report = graph.FindImpliedIndependencies(limit, _ => steps++, Token);

        // One search expands each of the three nodes of a variable at most once.
        Assert.False(report.IsComplete);
        Assert.Equal(limit, report.Statements.Count);
        Assert.InRange(steps, 1, 3 * graph.Variables.Count);
    }

    [Fact]
    public void PathsWithOnlyLatentNoncollidersNeedNoFlowNetwork()
    {
        var builder = new DagBuilder();
        var root = builder.Observed("root");
        var cause = builder.Latent("cause");
        builder.Arrow(root, cause);
        for (var i = 0; i < 100; i++)
        {
            var middle = builder.Latent($"U{i}");
            builder.Arrow(cause, middle).Arrow(middle, builder.Observed($"X{i}"));
        }

        // Every pair has a directed path or a fork that no observed set can block.
        var report = builder.Build().FindImpliedIndependencies(0, _ => Assert.Fail("A latent path needs no flow search."), Token);

        Assert.True(report.IsComplete);
        Assert.Empty(report.Statements);
    }

    [Fact]
    public void APathThroughAnObservedVariableCanStillBeBlocked()
    {
        var graph = Dagitty.Read("dag { X Y U [latent] V [latent] X <- U -> M -> V -> Y }").Graph;

        Assert.Equal("X, Y: M", Line(Assert.Single(graph.FindImpliedIndependencies(1, Token).Statements)));
    }

    [Fact]
    public void PairsSeparatedByCollidersNeedNoFlowNetwork()
    {
        var builder = new DagBuilder();
        var collider = builder.Latent("collider");
        for (var i = 0; i < 100; i++)
        {
            builder.Arrow(builder.Observed($"X{i}"), collider);
        }

        var graph = builder.Build();
        var report = graph.FindImpliedIndependencies(100, _ => Assert.Fail("An empty set needs no flow search."), Token);

        Assert.False(report.IsComplete);
        Assert.Equal(100, report.Statements.Count);
        Assert.All(report.Statements, statement => Assert.Empty(statement.Given));
        Assert.Equal("X1, X2: ", Line(report.Statements[^1]));
    }

    [Fact]
    public void AGraphWithoutAPairToSearchNeedsNoNetwork()
    {
        var complete = new DagBuilder();
        DagVariable[] variables = [.. Enumerable.Range(0, 200).Select(i => complete.Observed($"{i}"))];
        var arrows = 0;
        for (var i = 0; i < variables.Length; i++)
        {
            foreach (var child in variables.AsSpan(i + 1))
            {
                complete.Arrow(variables[i], child);
                arrows++;
            }
        }

        var latent = new DagBuilder();
        for (var i = 0; i < 10_000; i++)
        {
            latent.Latent($"{i}");
        }

        // A network keeps several numbers for each arrow and several lists for each variable.
        Assert.InRange(Allocated(complete.Build()), 0, arrows);
        Assert.InRange(Allocated(latent.Build()), 0, 16 * 10_000);

        static long Allocated(Dag graph) => AllocationCounter.Allocated(() =>
        {
            var report = graph.FindImpliedIndependencies(10, Token);
            Assert.True(report.IsComplete);
            Assert.Empty(report.Statements);
            return report;
        });
    }

    [Fact]
    public void ALongChainNeedsNoRecursion()
    {
        // The two ends come first, so the first pair makes the search follow the whole chain.
        var builder = new DagBuilder();
        var start = builder.Observed("start");
        var end = builder.Observed("end");
        DagVariable[] middle = [.. Enumerable.Range(0, 100_000).Select(i => builder.Observed($"{i}"))];
        var previous = start;
        foreach (var variable in middle)
        {
            builder.Arrow(previous, variable);
            previous = variable;
        }

        var report = builder.Arrow(previous, end).Build().FindImpliedIndependencies(1, Token);

        Assert.False(report.IsComplete);
        Assert.Equal([middle[0]], Assert.Single(report.Statements).Given);
    }

    private static void CheckAgainstEverySet(GraphRecord graph, PathOracle oracle, string description)
    {
        var observed = graph.Observed;
        List<string> expected = [];
        foreach (var (first, second) in graph.Pairs)
        {
            if ((observed & (1 << first)) == 0 || (observed & (1 << second)) == 0)
            {
                continue;
            }

            // Each position has one digit, so sets of one size sort as their text does.
            var smallest = GraphRecord.Subsets(observed & ~(1 << first) & ~(1 << second))
                .Where(set => oracle.AreSeparated(first, second, set))
                .OrderBy(set => BitOperations.PopCount((uint)set))
                .ThenBy(set => string.Concat(GraphRecord.Members(set)), StringComparer.Ordinal)
                .Select(set => (int?)set)
                .FirstOrDefault();
            if (smallest is { } given)
            {
                expected.Add(string.Create(CultureInfo.InvariantCulture, $"{first} {second} {given}"));
            }
        }

        var report = DagReferenceTests.Build(graph).FindImpliedIndependencies(int.MaxValue, Token);
        var actual = report.Statements.Select(statement => string.Create(CultureInfo.InvariantCulture,
            $"{statement.First.Index} {statement.Second.Index} {graph.SetOf(statement.Given.Select(v => v.Id))}"));
        var inOrder = report.Statements.All(statement =>
            statement.Given.Zip(statement.Given.Skip(1)).All(pair => pair.First.Index < pair.Second.Index));
        if (!report.IsComplete || !inOrder || !expected.SequenceEqual(actual))
        {
            Assert.Fail($"{description}, observed {graph.Describe(observed)} in {graph}. "
                + $"Expected {string.Join("; ", expected)}, got {string.Join("; ", report.Statements.Select(Line))}.");
        }
    }

    private static string Line(IndependenceStatement statement) =>
        $"{statement.First}, {statement.Second}: {string.Join(", ", statement.Given)}";
}
