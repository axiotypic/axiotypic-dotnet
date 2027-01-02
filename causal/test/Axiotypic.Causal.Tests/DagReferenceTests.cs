// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>Checks the public graph queries against DAGitty and the independent path oracle.</summary>
public sealed class DagReferenceTests
{
    [Theory]
    [MemberData(nameof(ReferenceGraphTests.Names), MemberType = typeof(ReferenceGraphTests))]
    public void RelativesReachabilityAndOrderMatchTheReferenceGraph(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;
        var dag = Build(graph);

        Assert.Equal(graph.Variables.Select(item => item.Name), dag.Variables.Select(variable => variable.Id));
        Assert.Equal(graph.Variables.Select(item => item.Latent), dag.Variables.Select(variable => variable.IsLatent));
        Assert.Equal(graph.All, SetOf(dag.TopologicalOrder));
        var before = 0;
        foreach (var variable in dag.TopologicalOrder)
        {
            var entry = reference.Relatives[graph.IndexOf(variable.Id)];
            Assert.Equal(graph.SetOf(entry.Parents), SetOf(dag.Parents(variable)));
            Assert.Equal(graph.SetOf(entry.Children), SetOf(dag.Children(variable)));
            Assert.Equal(graph.SetOf(entry.Ancestors), SetOf(dag.Ancestors(variable)));
            Assert.Equal(graph.SetOf(entry.Descendants), SetOf(dag.Descendants(variable)));
            Assert.Equal(0, graph.SetOf(entry.Parents) & ~before);
            before |= 1 << graph.IndexOf(variable.Id);

            foreach (var other in dag.Variables.Where(other => other != variable))
            {
                Assert.Equal(entry.Descendants.Contains(other.Id), dag.CanReach(variable, other));
                Assert.Equal(entry.Descendants.Contains(other.Id), dag.TotalEffect(variable, other).HasCausalPath);
            }
        }

        int SetOf(IEnumerable<DagVariable> variables) => graph.SetOf(variables.Select(variable => variable.Id));
    }

    [Theory]
    [MemberData(nameof(ReferenceGraphTests.Names), MemberType = typeof(ReferenceGraphTests))]
    public void SimplePathsMatchThePathOracleInBothDirections(string name)
    {
        var graph = ReferenceGraphs.Find(name).Graph;
        var dag = Build(graph);
        var oracle = new PathOracle(graph);
        foreach (var (first, second) in graph.Pairs)
        {
            Check(first, second);
            Check(second, first);
        }

        void Check(int first, int second)
        {
            var expected = oracle.Paths(first, second);
            var paths = dag.SimplePaths(dag.Variables[first], dag.Variables[second], expected.Count + 1);
            Assert.Equal(expected.Select(path => string.Join(",", path)).Order(StringComparer.Ordinal),
                paths.Select(path => string.Join(",", path.Select(item => graph.IndexOf(item.Id))))
                    .Order(StringComparer.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(ReferenceGraphTests.Names), MemberType = typeof(ReferenceGraphTests))]
    public void SeparationAndMinimalObservedSeparatorsMatchDagitty(string name)
    {
        var reference = ReferenceGraphs.Find(name);
        var graph = reference.Graph;
        var dag = Build(graph);

        foreach (var entry in reference.Separation ?? [])
        {
            var sets = Separating(entry.First, entry.Second, graph.All);
            Assert.Equal(entry.SeparatedBy.Select(graph.SetOf).Order(), sets);
        }

        foreach (var entry in reference.MinimalSeparators)
        {
            var sets = Separating(entry.First, entry.Second, graph.Observed);
            var minimal = sets.Where(set => !sets.Any(other => other != set && (other & ~set) == 0));
            Assert.Equal(entry.Sets.Select(graph.SetOf).Order(), minimal);
        }

        int[] Separating(string first, string second, int candidates)
        {
            var a = graph.IndexOf(first);
            var b = graph.IndexOf(second);
            return [.. GraphRecord.Subsets(candidates & ~(1 << a) & ~(1 << b))
                .Where(set => dag.IsDSeparated(dag.Variables[a], dag.Variables[b],
                    GraphRecord.Members(set).Select(i => dag.Variables[i])))];
        }
    }

    [Fact]
    public void SimplePathsFollowTheOracleOrderOnEveryGraphOfFiveOrderedNodes()
    {
        // Here parents precede children by index and each list is declared in index order.
        // The independent oracle visits neighbors by index, so even the first path must match.
        foreach (var (number, graph) in GraphRecord.FiveNodeGraphs())
        {
            var dag = Build(graph);
            var oracle = new PathOracle(graph);
            foreach (var (first, second) in graph.Pairs)
            {
                Check(first, second);
                Check(second, first);
            }

            void Check(int start, int end)
            {
                var expected = oracle.Paths(start, end);
                var paths = dag.SimplePaths(dag.Variables[start], dag.Variables[end], expected.Count + 1);
                var count = 0;
                foreach (var path in paths)
                {
                    if (count >= expected.Count || !path.Select(v => v.Index).SequenceEqual(expected[count]))
                    {
                        Assert.Fail($"Graph {number}, {start} to {end}, unexpected path {count}: {string.Join(", ", path)}.");
                    }

                    count++;
                }

                Assert.Equal(expected.Count, count);
            }
        }
    }

    [Fact]
    public void EverySeparationAndTrailMatchesTheOracleOnAllGraphsOfFiveOrderedNodes()
    {
        var checks = 0;
        foreach (var (number, graph) in GraphRecord.FiveNodeGraphs())
        {
            checks += CheckEverySet(graph, $"Graph {number}");
        }

        Assert.Equal(163_840, checks);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void EverySeparationAndTrailMatchesTheOracleOnAThousandSeededGraphs()
    {
        const int seed = 580;
        var random = new Random(seed);
        for (var sample = 0; sample < 1_000; sample++)
        {
#pragma warning disable CA5394 // A fixed seed makes the test graphs reproducible.
            var count = random.Next(6, 9);
            VariableRecord[] variables = [.. "ABCDEFGH".Take(count)
                .Select(name => new VariableRecord($"{name}", Latent: random.Next(3) == 0))];
            var probability = random.NextDouble() * 0.6 + 0.1;
            ArrowRecord[] arrows = [.. new GraphRecord(variables, []).Pairs
                .Where(_ => random.NextDouble() < probability)
                .Select(pair => new ArrowRecord(variables[pair.First].Name, variables[pair.Second].Name))];
            random.Shuffle(variables);
            random.Shuffle(arrows);
#pragma warning restore CA5394
            var checks = CheckEverySet(new(variables, arrows), $"Seed {seed}, sample {sample}");
            Assert.Equal(count * (count - 1) * (1 << (count - 2)), checks);
        }
    }

    internal static Dag Build(GraphRecord graph)
    {
        var builder = new DagBuilder();
        var variables = graph.Variables.ToDictionary(item => item.Name,
            item => item.Latent ? builder.AddLatentVariable(item.Name) : builder.AddObservedVariable(item.Name), StringComparer.Ordinal);
        foreach (var edge in graph.Arrows)
        {
            builder.AddArrow(variables[edge.From], variables[edge.To]);
        }

        return builder.Build();
    }

    private static int CheckEverySet(GraphRecord graph, string description)
    {
        var oracle = new PathOracle(graph);
        var dag = Build(graph);
        var variables = dag.Variables;
        var sets = GraphRecord.Subsets(graph.All)
            .Select(set => GraphRecord.Members(set).Select(i => variables[i]).ToArray()).ToArray();
        var checks = 0;
        foreach (var (first, second) in graph.Pairs)
        {
            foreach (var set in GraphRecord.Subsets(graph.All & ~(1 << first) & ~(1 << second)))
            {
                Check(first, second, set);
                Check(second, first, set);
            }
        }

        return checks;

        void Check(int first, int second, int set)
        {
            var answer = dag.IsDSeparated(variables[first], variables[second], sets[set]);
            var separated = dag.IsDSeparated(variables[first], variables[second], sets[set], out var trail);
            var found = dag.TryFindOpenTrail(variables[first], variables[second], sets[set], out var witness);
            if (found == separated || found != (witness is not null)
                || !(witness?.Variables ?? []).SequenceEqual(trail?.Variables ?? [])
                || (set == 0 && dag.IsDSeparated(variables[first], variables[second]) != answer))
            {
                Assert.Fail($"{description}, {variables[first]} and {variables[second]} given {graph.Describe(set)} "
                    + $"in {graph}. The forms of the query disagree.");
            }

            if (answer != separated || separated != oracle.AreSeparated(first, second, set) || separated != (trail is null)
                || (trail is not null && !ValidTrail(trail, first, second, set)))
            {
                Assert.Fail($"{description}, {variables[first]} and {variables[second]} given {graph.Describe(set)} "
                    + $"in {graph}. Separated = {answer}, with explanation = {separated}, "
                    + $"trail = {string.Join(", ", trail?.Variables ?? [])}.");
            }

            checks++;
        }

        bool ValidTrail(OpenTrail trail, int first, int second, int set)
        {
            int[] path = [.. trail.Variables.Select(item => graph.IndexOf(item.Id))];
            if (!oracle.Paths(first, second).Any(candidate => candidate.AsSpan().SequenceEqual(path))
                || !oracle.IsOpen(path, set))
            {
                return false;
            }

            var found = 0;
            for (var i = 1; i < path.Length - 1; i++)
            {
                if (!oracle.HasArrow(path[i - 1], path[i]) || !oracle.HasArrow(path[i + 1], path[i]))
                {
                    continue;
                }

                var collider = variables[path[i]];
                if (found >= trail.Colliders.Count || trail.Colliders[found++] != collider)
                {
                    return false;
                }

                var route = trail.OpeningRoute(collider);
                if (route.Count == 0 || route[0] != collider || !sets[set].Contains(route[^1])
                    || !oracle.IsDirected([.. route.Select(item => graph.IndexOf(item.Id))]))
                {
                    return false;
                }
            }

            return found == trail.Colliders.Count;
        }
    }
}
