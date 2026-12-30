// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class ModelGraphTests
{
    [Theory]
    [InlineData("A B C D", "A B C D", true, true)]
    [InlineData("AB C D", "AB C D", true, true)]
    [InlineData("AB CD", "AB CD", true, true)]
    [InlineData("AB BC CD", "AB BC CD", true, true)]
    [InlineData("AB AC BC D", "ABC D", false, true)]
    [InlineData("ABC D", "ABC D", true, true)]
    [InlineData("AB BC CD AD", "AB AD BC CD", true, false)]
    [InlineData("AB BC CD AD AC", "ABC ACD", false, true)]
    [InlineData("ABC ACD", "ABC ACD", true, true)]
    [InlineData("ABC ABD ACD BCD", "ABCD", false, true)]
    [InlineData("ABCD", "ABCD", true, true)]
    [InlineData("ABC", "ABC D", false, true)]
    [InlineData("", "A B C D", false, true)]
    public void C20TheContainingGraphCanRequireHigherInteractionsOrMissingMainEffects(
        string terms, string cliques, bool graphical, bool chordal)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(cliques);
        var graph = Analyze("ABCD", terms);
        Assert.Equal(terms.Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal),
            graph.MaximalGenerators.Select(Key).Order(StringComparer.Ordinal));
        Assert.Equal(cliques.Split(' '), graph.MaximalCliques.Select(Key).Order(StringComparer.Ordinal));
        Assert.Equal(graphical, graph.IsGraphical);
        Assert.Equal(chordal, graph.IsChordal);
        Assert.Equal(graphical && chordal, graph.IsDecomposable);
    }

    [Fact]
    public void C08TheJointSamplingMarginCanCompleteATriangle()
    {
        var graph = Analyze("ABC", "AC BC");
        var (a, b, c) = Axes(graph);
        Assert.True(graph.Separates([a], [b], c));
        Assert.False(graph.Separates([a], [b]));
        var spec = LogLinearSpec.Create(graph.Spec.Table,
            GeneratorSet.Maximal(Generator.Of(a, c), Generator.Of(b, c)), SamplingPlan.FixedBy(a, b));
        var conditioned = ModelGraph.Analyze(spec);
        Assert.False(conditioned.IsGraphical);
        Assert.False(conditioned.Separates([a], [b], c));
        Assert.Equal("ABC", Key(Assert.Single(conditioned.MaximalCliques)));

        var saturated = LogLinearSpec.Create(spec.Table, GeneratorSet.Maximal(Generator.Of(a, b, c)), SamplingPlan.Poisson);
        Assert.True(ModelGraph.Analyze(saturated).IsDecomposable);
        Assert.False(ModelGraph.Analyze(saturated.Reduce(Generator.Of(a, b, c))).IsGraphical);
    }

    [Fact]
    public void C20SeparatorsCountEveryJoinIncludingTheEmptyOnes()
    {
        var graph = Analyze("ABCDEFGH", "ABC ABD ABE FG H");
        var axes = graph.Spec.Table.Axes;
        Assert.True(graph.IsDecomposable);
        Assert.True(graph.Separates([axes[2], axes[3]], [axes[4]], axes[0], axes[1]));
        Assert.False(graph.Separates([axes[2], axes[3]], [axes[4]], axes[1]));
        Assert.True(graph.Separates([axes[0]], [axes[5], axes[7]]));
        Assert.Equal(2, graph.Separators.Count);
        Assert.Equal(2, graph.Separators.Single(s => s.Axes.Count == 0).Multiplicity);
        var shared = graph.Separators.Single(s => s.Axes.Count != 0);
        Assert.Equal([axes[0], axes[1]], shared.Axes);
        Assert.Equal(2, shared.Multiplicity);
    }

    [Fact]
    public void SeparationRequiresDisjointSetsOfOriginalAxes()
    {
        var graph = Analyze("ABC", "AC BC");
        var (a, b, c) = Axes(graph);
        Assert.Throws<ArgumentException>("left", () => graph.Separates([], [b]));
        Assert.Throws<ArgumentException>("right", () => graph.Separates([a], [a, b]));
        Assert.Throws<ArgumentException>("given", () => graph.Separates([a], [b], c, c));
        Assert.Throws<ArgumentException>("given", () => graph.Separates([a], [b], a));
        Assert.Throws<ArgumentException>("left", () => graph.Separates([TableAxis.Create<int>("A", [0, 1])], [b]));
    }

    [Fact]
    public void SearchCountsTheRootAndEveryPartialClique()
    {
        var spec = Analyze("ABC", "ABC").Spec;
        Assert.True(ModelGraph.Analyze(spec, 4).IsDecomposable);
        Assert.Throws<ArgumentOutOfRangeException>("maxSearchNodes", () => ModelGraph.Analyze(spec, 3));
        Assert.Throws<ArgumentOutOfRangeException>("maxSearchNodes", () => ModelGraph.Analyze(spec, 0));
    }

    [Fact]
    public void VerticesBeyondTheFirstMachineWordRemainDistinct()
    {
        var axes = Enumerable.Range(0, 65).Select(i => TableAxis.Create<int>($"a{i}", [0])).ToArray();
        var table = CountTable.Create(axes, [1]);
        var terms = GeneratorSet.Maximal(Generator.Of(axes[0], axes[64]), Generator.Of(axes[1], axes[64]));
        var graph = ModelGraph.Analyze(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal));
        Assert.Equal(64, graph.MaximalCliques.Count);
        Assert.False(graph.Separates([axes[0]], [axes[1]]));
        Assert.True(graph.Separates([axes[0]], [axes[1]], axes[64]));
    }

    [Fact]
    public void TheAxisLimitAppliesEvenWhenTheTableHasOnlyOneCell()
    {
        var axes = Enumerable.Range(0, 4097).Select(i => TableAxis.Create<int>($"a{i}", [0])).ToArray();
        static LogLinearSpec Intercept(TableAxis[] items) =>
            LogLinearSpec.Create(CountTable.Create(items, [1]), GeneratorSet.Maximal(), SamplingPlan.Poisson);

        var graph = ModelGraph.Analyze(Intercept(axes[..4096]));
        Assert.Equal(4096, graph.MaximalCliques.Count);
        Assert.Equal(4095, Assert.Single(graph.Separators).Multiplicity);
        Assert.Throws<ArgumentOutOfRangeException>("spec", () => ModelGraph.Analyze(Intercept(axes)));
    }

    [Fact]
    public void EveryFiveVertexGraphAgreesWithExhaustiveSubsetChecks()
    {
        var axes = "ABCDE".Select(c => TableAxis.Create<int>(c.ToString(), [0, 1])).ToArray();
        var table = CountTable.Create(axes, new long[32]);
        var pairs = (from i in Enumerable.Range(0, 5)
                     from j in Enumerable.Range(0, i)
                     select (i, j)).ToArray();
        int Mask(IEnumerable<TableAxis> members) => members.Sum(axis => 1 << (axis.Name[0] - 'A'));

        for (var edges = 0; edges < 1 << pairs.Length; edges++)
        {
            var neighbors = new int[5];
            var terms = axes.Select(axis => Generator.Of(axis)).ToList();
            for (var bit = 0; bit < pairs.Length; bit++)
            {
                if ((edges & (1 << bit)) == 0)
                    continue;
                var (i, j) = pairs[bit];
                neighbors[i] |= 1 << j;
                neighbors[j] |= 1 << i;
                terms.Add(Generator.Of(axes[i], axes[j]));
            }

            var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(terms.ToArray()), SamplingPlan.Poisson);
            var graph = ModelGraph.Analyze(spec);
            var subsets = Enumerable.Range(1, 31).ToArray();
            var cliques = subsets.Where(set => AllDegrees(set, Size(set) - 1)).ToArray();
            var maximal = cliques.Where(set => !cliques.Any(other => set != other && (set & other) == set));
            Assert.Equal(maximal, graph.MaximalCliques.Select(c => Mask(c.Axes)).Order());
            Assert.Equal(cliques.All(set => Size(set) <= 2), graph.IsGraphical);

            // On at most five vertices a simple graph of degree two everywhere is a single cycle.
            var holes = subsets.Where(set => Size(set) >= 4 && AllDegrees(set, 2)).ToArray();
            Assert.Equal(holes.Length == 0, graph.IsChordal);
            if (holes.Length > 0)
            {
                Assert.Empty(graph.PerfectOrder);
                Assert.Empty(graph.Separators);
                var cycle = graph.ChordlessCycle;
                Assert.Contains(Mask(cycle), holes);
                for (var i = 0; i < cycle.Count; i++)
                    Assert.Contains(Mask([cycle[i], cycle[(i + 1) % cycle.Count]]), cliques);
                continue;
            }

            Assert.Empty(graph.ChordlessCycle);
            Assert.Equal(axes.OrderBy(a => a.Name, StringComparer.Ordinal),
                graph.PerfectOrder.OrderBy(a => a.Name, StringComparer.Ordinal));
            var remaining = 31;
            foreach (var axis in graph.PerfectOrder)
            {
                Assert.Contains(Mask([axis]) | (neighbors[axis.Name[0] - 'A'] & remaining), cliques);
                remaining -= Mask([axis]);
            }

            var prior = new List<int>();
            var separators = new List<int>();
            var seen = 0;
            foreach (var clique in graph.MaximalCliques)
            {
                var set = Mask(clique.Axes);
                if (prior.Count > 0)
                {
                    var shared = set & seen;
                    Assert.Contains(prior, earlier => (earlier & shared) == shared);
                    separators.Add(shared);
                }
                prior.Add(set);
                seen |= set;
            }

            Assert.Equal(separators.Order(), graph.Separators
                .SelectMany(s => Enumerable.Repeat(Mask(s.Axes), s.Multiplicity)).Order());

            bool AllDegrees(int set, int degree) => Enumerable.Range(0, 5)
                .All(i => (set & (1 << i)) == 0 || Size(set & neighbors[i]) == degree);
        }

        static int Size(int set) => BitOperations.PopCount((uint)set);
    }

    private static (TableAxis, TableAxis, TableAxis) Axes(ModelGraph graph) =>
        (graph.Spec.Table.Axes[0], graph.Spec.Table.Axes[1], graph.Spec.Table.Axes[2]);

    private static string Key(Generator generator) => string.Concat(generator.Axes.Select(a => a.Name));

    private static ModelGraph Analyze(string names, string terms)
    {
        var axes = names.Select(c => TableAxis.Create<int>(c.ToString(), [0, 1])).ToArray();
        var table = CountTable.Create(axes, Enumerable.Repeat(1L, 1 << axes.Length).ToArray());
        var generators = terms.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => Generator.Of(word.Select(letter => axes[names.IndexOf(letter, StringComparison.Ordinal)]).ToArray()));
        var model = GeneratorSet.Maximal(generators.ToArray());
        return ModelGraph.Analyze(LogLinearSpec.Create(table, model, SamplingPlan.Poisson));
    }
}
