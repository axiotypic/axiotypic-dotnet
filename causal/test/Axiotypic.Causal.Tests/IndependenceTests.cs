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
        var report = DagReferenceTests.Build(ReferenceGraphs.Find("tutoring").Graph).ImpliedIndependencies(10, Token);

        Assert.True(report.IsComplete);
        Assert.Equal(
            ["prior, practice: tutoring", "prior, reply: tutoring, passed", "practice, reply: tutoring, passed"],
            report.Statements.Select(Line));
    }

    [Fact]
    public void TheEarlierOfTwoSmallestSetsSeparatesTheEndsOfAChain()
    {
        var report = DagReferenceTests.Build(ReferenceGraphs.Find("chain").Graph).ImpliedIndependencies(10, Token);

        Assert.Equal(["A, C: B", "A, D: B", "B, D: C"], report.Statements.Select(Line));
    }

    [Fact]
    public void OneVariableIsChosenOverTwoThatWereDeclaredBeforeIt()
    {
        var report = DagReferenceTests.Build(ReferenceGraphs.Find("unequalSeparators").Graph).ImpliedIndependencies(10, Token);

        Assert.Equal(["X, B1: A", "X, B2: A", "X, Y: A", "B1, B2: A", "A, Y: B1, B2"], report.Statements.Select(Line));
    }

    [Fact]
    public void TheSetWithTheEarliestVariableIsFirstAmongSetsOfOneSize()
    {
        // {A, D}, {B, C} and {B, D} separate X and Y. A set with A comes first, although both members of {B, C} precede D.
        var builder = new DagBuilder();
        var x = builder.AddObservedVariable("X");
        var y = builder.AddObservedVariable("Y");
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var c = builder.AddObservedVariable("C");
        var d = builder.AddObservedVariable("D");
        builder.AddArrow(x, a);
        builder.AddArrow(a, b);
        builder.AddArrow(b, y);
        builder.AddArrow(x, d);
        builder.AddArrow(d, c);
        builder.AddArrow(c, y);
        builder.AddArrow(d, b);
        var graph = builder.Build();

        Assert.True(graph.IsDSeparated(x, y, [b, c]));
        Assert.Equal("X, Y: A, D", Line(graph.ImpliedIndependencies(1, Token).Statements[0]));
    }

    [Theory]
    [MemberData(nameof(ReferenceGraphTests.Names), MemberType = typeof(ReferenceGraphTests))]
    public void EachStatementHasTheFirstOfTheSmallestSetsFromDagitty(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var report = DagReferenceTests.Build(reference.Graph).ImpliedIndependencies(int.MaxValue, Token);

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
            DagReferenceTests.Build(graph.Graph).ImpliedIndependencies(int.MaxValue, Token).Statements.Count));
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
        Func<int, IndependenceReport> withoutToken = dag.ImpliedIndependencies;
        var all = withoutToken(int.MaxValue).Statements.Select(Line).ToArray();
        for (var limit = 0; limit <= all.Length + 1; limit++)
        {
            foreach (var report in new[] { withoutToken(limit), dag.ImpliedIndependencies(limit, Token) })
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
        Func<int, IndependenceReport> withoutToken = graph.ImpliedIndependencies;
        var canceled = new CancellationToken(canceled: true);

        Assert.Throws<ArgumentOutOfRangeException>("maxResults", () => withoutToken(-1));
        Assert.Throws<ArgumentOutOfRangeException>("maxResults", () => graph.ImpliedIndependencies(-1, canceled));
        var error = Assert.Throws<OperationCanceledException>(() => graph.ImpliedIndependencies(0, canceled));
        Assert.Equal(canceled, error.CancellationToken);

        var report = graph.ImpliedIndependencies(0, Token);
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
        var expected = dag.ImpliedIndependencies(limit, _ => steps++, Token);
        Assert.InRange(steps, 1, int.MaxValue);

        for (var last = 1; last <= steps; last++)
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var step = 0;
            var error = Assert.Throws<OperationCanceledException>(() => dag.ImpliedIndependencies(limit, _ =>
            {
                if (++step == last)
                {
                    source.Cancel();
                }
            }, source.Token));
            Assert.Equal(source.Token, error.CancellationToken);
            Assert.Equal(last, step);
        }

        Assert.Equal(expected.Statements.Select(Line), dag.ImpliedIndependencies(limit, Token).Statements.Select(Line));
    }

    [Fact]
    public void TheNumberOfSmallestSetsDoesNotSlowTheSearch()
    {
        // Each of the 40 paths X -> A -> B -> Y can be blocked at A or at B, so there are 2^40 smallest sets.
        var builder = new DagBuilder();
        var x = builder.AddObservedVariable("X");
        var y = builder.AddObservedVariable("Y");
        DagVariable[] near = [.. Enumerable.Range(0, 40).Select(i => builder.AddObservedVariable($"A{i}"))];
        foreach (var variable in near)
        {
            var far = builder.AddObservedVariable($"B of {variable}");
            builder.AddArrow(x, variable);
            builder.AddArrow(variable, far);
            builder.AddArrow(far, y);
        }

        var report = builder.Build().ImpliedIndependencies(1, Token);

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
        var x = builder.AddObservedVariable("X");
        for (var i = 0; i < limit; i++)
        {
            // This pair is unconditionally independent and needs no flow search.
            builder.AddObservedVariable("alone");
        }

        var y = builder.AddObservedVariable("Y");
        for (var i = 0; i < 1_000; i++)
        {
            var middle = builder.AddObservedVariable($"M{i}");
            builder.AddArrow(x, middle);
            builder.AddArrow(middle, y);
        }

        var graph = builder.Build();
        var steps = 0;
        var report = graph.ImpliedIndependencies(limit, _ => steps++, Token);

        // One search expands each of the three nodes of a variable at most once.
        Assert.False(report.IsComplete);
        Assert.Equal(limit, report.Statements.Count);
        Assert.InRange(steps, 1, 3 * graph.Variables.Count);
    }

    [Fact]
    public void PathsWithOnlyLatentNoncollidersNeedNoFlowNetwork()
    {
        var builder = new DagBuilder();
        var root = builder.AddObservedVariable("root");
        var cause = builder.AddLatentVariable("cause");
        builder.AddArrow(root, cause);
        for (var i = 0; i < 100; i++)
        {
            var middle = builder.AddLatentVariable($"U{i}");
            builder.AddArrow(cause, middle);
            builder.AddArrow(middle, builder.AddObservedVariable($"X{i}"));
        }

        // Every pair has a directed path or a fork that no observed set can block.
        var report = builder.Build().ImpliedIndependencies(0, _ => Assert.Fail("A latent path needs no flow search."), Token);

        Assert.True(report.IsComplete);
        Assert.Empty(report.Statements);
    }

    [Fact]
    public void APathThroughAnObservedVariableCanStillBeBlocked()
    {
        var graph = Dagitty.Read("dag { X Y U [latent] V [latent] X <- U -> M -> V -> Y }").Graph;

        Assert.Equal("X, Y: M", Line(Assert.Single(graph.ImpliedIndependencies(1, Token).Statements)));
    }

    [Fact]
    public void PairsSeparatedByCollidersNeedNoFlowNetwork()
    {
        var builder = new DagBuilder();
        var collider = builder.AddLatentVariable("collider");
        for (var i = 0; i < 100; i++)
        {
            builder.AddArrow(builder.AddObservedVariable($"X{i}"), collider);
        }

        var graph = builder.Build();
        var report = graph.ImpliedIndependencies(100, _ => Assert.Fail("An empty set needs no flow search."), Token);

        Assert.False(report.IsComplete);
        Assert.Equal(100, report.Statements.Count);
        Assert.All(report.Statements, statement => Assert.Empty(statement.Given));
        Assert.Equal("X1, X2: ", Line(report.Statements[^1]));
    }

    [Fact]
    public void AGraphWithoutAPairToSearchNeedsNoNetwork()
    {
        var complete = new DagBuilder();
        DagVariable[] variables = [.. Enumerable.Range(0, 200).Select(i => complete.AddObservedVariable($"{i}"))];
        var arrows = 0;
        for (var i = 0; i < variables.Length; i++)
        {
            foreach (var child in variables.AsSpan(i + 1))
            {
                complete.AddArrow(variables[i], child);
                arrows++;
            }
        }

        var latent = new DagBuilder();
        for (var i = 0; i < 10_000; i++)
        {
            latent.AddLatentVariable($"{i}");
        }

        // A network keeps several numbers for each arrow and several lists for each variable.
        Assert.InRange(Allocated(complete.Build()), 0, arrows);
        Assert.InRange(Allocated(latent.Build()), 0, 16 * 10_000);

        static long Allocated(Dag graph) => AllocationCounter.Allocated(() =>
        {
            var report = graph.ImpliedIndependencies(10, Token);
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
        var start = builder.AddObservedVariable("start");
        var end = builder.AddObservedVariable("end");
        DagVariable[] middle = [.. Enumerable.Range(0, 100_000).Select(i => builder.AddObservedVariable($"{i}"))];
        var previous = start;
        foreach (var variable in middle)
        {
            builder.AddArrow(previous, variable);
            previous = variable;
        }

        builder.AddArrow(previous, end);
        var report = builder.Build().ImpliedIndependencies(1, Token);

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

        var report = DagReferenceTests.Build(graph).ImpliedIndependencies(int.MaxValue, Token);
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
