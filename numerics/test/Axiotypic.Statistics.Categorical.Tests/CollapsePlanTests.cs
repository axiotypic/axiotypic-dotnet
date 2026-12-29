// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class CollapsePlanTests
{
    [Fact]
    public void C20BothCliqueMarginsPreserveTheirModelAndEffectsOutsideTheSeparator()
    {
        var r = Axis("R");
        var s = Axis("S");
        var o = Axis("O");
        var a = Axis("A");
        var rso = Generator.Of(r, s, o);
        var oa = Generator.Of(o, a);
        var terms = GeneratorSet.Maximal(rso, oa);
        // For O = 0 multiply the four RS weights by (1, 2), and for O = 1 by (3, 1).
        var table = CountTable.Create([r, s, o, a], [1, 2, 6, 2, 3, 6, 3, 1, 2, 4, 9, 3, 4, 8, 6, 2]);
        foreach (var plan in new[] { SamplingPlan.Poisson, SamplingPlan.FixedTotal, SamplingPlan.FixedBy(o) })
        {
            var graph = ModelGraph.Analyze(LogLinearSpec.Create(table, terms, plan));
            Assert.True(graph.IsDecomposable);
            Assert.True(graph.Separates([r, s], [a], o));
            Assert.Equal([o], Assert.Single(graph.Separators).Axes);
            Assert.Equal(CollapseStatus.Preserved, graph.PlanCollapse([r, s, o]).Status);
            Assert.Equal(CollapseStatus.Preserved, graph.PlanCollapse([o, a]).Status);
            Assert.Equal(CollapseStatus.Preserved, graph.PlanCollapse([r, s, o], rso, Generator.Of(r, o)).Status);
            Assert.Equal(CollapseStatus.Preserved, graph.PlanCollapse([o, a], oa).Status);

            // The O ratio alone can change, even though the OA odds ratio stays at 1/6.
            var effect = Generator.Of(o);
            var risk = graph.PlanCollapse([o, a], oa, effect);
            Assert.Equal(CollapseStatus.NotGuaranteed, risk.Status);
            Assert.Same(effect, risk.Effect);
            Assert.Equal([o], risk.Boundary);
        }

        var margin = table.Margin(o, a);
        Assert.Equal([10L, 20L, 24L, 8L], margin);
        Assert.Equal(6 * margin[0] * margin[3], margin[1] * margin[2]);
        for (var i = 0; i < 16; i += 4)
        {
            var n = table.Counts;
            Assert.Equal(6 * n[i] * n[i + 3], n[i + 1] * n[i + 2]);
        }
        Assert.NotEqual(table.Counts[0] * margin[2], table.Counts[2] * margin[0]);
    }

    [Fact]
    public void C08CommonConditionalOddsCanReverseWhenPooled()
    {
        var stratum = Axis("stratum");
        var group = Axis("group");
        var outcome = Axis("outcome");
        var table = CountTable.Create([stratum, group, outcome], [1, 3, 5, 10, 4, 2, 3, 1]);
        var effect = Generator.Of(group, outcome);
        var terms = GeneratorSet.Maximal(Generator.Of(stratum, group), Generator.Of(stratum, outcome), effect);
        var graph = ModelGraph.Analyze(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal));
        Assert.False(graph.IsGraphical);
        Assert.Equal(CollapseStatus.Preserved, graph.PlanCollapse([group, outcome]).Status);
        var risk = graph.PlanCollapse([group, outcome], effect);
        Assert.Equal(CollapseStatus.NotGuaranteed, risk.Status);
        Assert.Equal([group, outcome], risk.Boundary);

        // The group odds ratio is 3/2 at both levels. Pooling changes it to 8/11.
        for (var i = 0; i < 8; i += 4)
        {
            var n = table.Counts;
            Assert.Equal(3 * n[i] * n[i + 3], 2 * n[i + 1] * n[i + 2]);
        }
        var pooled = table.Margin(group, outcome);
        Assert.Equal([5L, 5L, 8L, 11L], pooled);
        Assert.True(pooled[1] * pooled[2] < pooled[0] * pooled[3]);
    }

    [Fact]
    public void C08ConditionalIndependenceNeedNotSurvivePoolingAConnectedPath()
    {
        var a = Axis("A");
        var b = Axis("B");
        var c = Axis("C");
        var d = Axis("D");
        var table = CountTable.Create([a, b, c, d], new long[16]);
        var terms = GeneratorSet.Maximal(Generator.Of(a, c), Generator.Of(c, d), Generator.Of(d, b));
        var graph = ModelGraph.Analyze(LogLinearSpec.Create(table, terms, SamplingPlan.Poisson));
        Assert.True(graph.Separates([a], [b], c));
        Assert.Equal(CollapseStatus.NotGuaranteed, graph.PlanCollapse([a, b]).Status);
        var risk = graph.PlanCollapse([a, b], Generator.Of(a, b));
        Assert.Equal(CollapseStatus.NotGuaranteed, risk.Status);
        Assert.Equal([a, b], risk.Boundary);
        Assert.Equal(CollapseStatus.Preserved, graph.PlanCollapse([a, b, c], Generator.Of(a, b)).Status);

        // Without CD the dropped vertices belong to separate components, each touching just one axis.
        var separate = ModelGraph.Analyze(graph.Spec.Reduce(Generator.Of(c, d)));
        Assert.True(separate.Separates([a], [b]));
        Assert.Equal(CollapseStatus.Preserved, separate.PlanCollapse([a, b]).Status);
        Assert.Equal(CollapseStatus.Preserved, separate.PlanCollapse([a, b], Generator.Of(a, b)).Status);
    }

    [Fact]
    public void ACompleteBoundaryStillNeedsOneGeneratorContainingIt()
    {
        var a = Axis("A");
        var b = Axis("B");
        var c = Axis("C");
        var d = Axis("D");
        var table = CountTable.Create([a, b, c, d], new long[16]);
        var terms = GeneratorSet.Maximal(Generator.Of(a, b, d), Generator.Of(a, c, d), Generator.Of(b, c, d));
        var graph = ModelGraph.Analyze(LogLinearSpec.Create(table, terms, SamplingPlan.Poisson));
        var risk = graph.PlanCollapse([a, b, c]);
        Assert.Equal(CollapseStatus.NotGuaranteed, risk.Status);
        Assert.Equal([a, b, c], risk.Boundary);
        Assert.Null(risk.Effect);
    }

    [Fact]
    public void UnknownCoversPoolingFixedProfilesAndUnverifiedSupportOrOffsets()
    {
        var a = Axis("A");
        var b = Axis("B");
        var c = Axis("C");
        var axes = new[] { a, b, c };
        var table = CountTable.Create(axes, [1, 0, 2, 3, 0, 0, 0, 0]);
        var ab = Generator.Of(a, b);
        var terms = GeneratorSet.Maximal(ab, Generator.Of(b, c));
        CollapsePlan Check(CountTable input, SamplingPlan sampling, Offset? offset = null) =>
            ModelGraph.Analyze(LogLinearSpec.Create(input, terms, sampling, offset)).PlanCollapse([a, b], ab);

        Assert.Equal(CollapseStatus.Preserved, Check(table, SamplingPlan.FixedBy(b)).Status);
        Assert.Equal(CollapseStatus.Unknown, Check(table, SamplingPlan.FixedBy(c)).Status);
        Assert.Equal(CollapseStatus.Unknown, Check(table, SamplingPlan.FixedBy(a)).Status);
        var mask = CellMask.Create([true, false, true, true, true, true, true, true]);
        var masked = CountTable.Create(axes, table.Counts.ToArray(), mask);
        Assert.Equal(CollapseStatus.Unknown, Check(masked, SamplingPlan.Poisson).Status);
        Assert.Equal(CollapseStatus.Unknown, Check(table, SamplingPlan.Poisson, Offset.Fixed([1, 2, 1, 1, 1, 1, 1, 1])).Status);
        Assert.Equal(CollapseStatus.Preserved, Check(table, SamplingPlan.Poisson, Offset.Fixed(new double[8])).Status);
    }

    [Fact]
    public void ValidateTheMarginAndEveryEffectBeforeCheckingSupport()
    {
        var a = Axis("A");
        var b = Axis("B");
        var c = TableAxis.Create<int>("C", [1]);
        var table = CountTable.Create([a, b, c], new long[4]);
        var graph = ModelGraph.Analyze(LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson));
        Assert.Equal(CollapseStatus.Unknown, graph.PlanCollapse([a, b]).Status);
        Assert.Throws<ArgumentException>("retain", () => graph.PlanCollapse([]));
        Assert.Throws<ArgumentException>("retain", () => graph.PlanCollapse([a, a]));
        Assert.Throws<ArgumentException>("effects", () => graph.PlanCollapse([a], Generator.Of(a), Generator.Of(b)));
        Assert.Throws<ArgumentException>("effects", () => graph.PlanCollapse([a], Generator.Of(Axis("A"))));
    }

    [Fact]
    public void EveryFourAxisHierarchyAgreesWithExactMarginalCrossProducts()
    {
        // A four-bit index identifies a term, or a cell by its axes at level one.
        // Multiplying the means by a distinct prime for each active term gives an exact log-linear model.
        int[] weights = [1, 2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47];
        var sets = Enumerable.Range(0, 16).ToArray();
        var subsets = sets.Select(s => sets.Where(t => (t & s) == t).ToArray()).ToArray();
        TableAxis[] axes = [Axis("A"), Axis("B"), Axis("C"), Axis("D")];
        var margins = sets.Select(s => axes.Where((_, i) => (s & (1 << i)) != 0).ToArray()).ToArray();
        var table = CountTable.Create([.. axes.Reverse()], new long[16]);
        var models = 0;
        // Each bit selects one of 16 terms. Keep the intercept and require every subset of every term.
        for (var mask = 1; mask < 1 << 16; mask += 2)
        {
            bool Includes(int term) => (mask & (1 << term)) != 0;
            var terms = sets.Where(Includes).ToArray();
            if (terms.Any(s => !subsets[s].All(Includes)))
                continue;
            models++;
            var generators = GeneratorSet.Maximal(terms.Skip(1).Select(s => Generator.Of(margins[s])).ToArray());
            var graph = ModelGraph.Analyze(LogLinearSpec.Create(table, generators, SamplingPlan.Poisson));
            var means = sets.Select(x => subsets[x].Where(Includes)
                .Aggregate(BigInteger.One, (product, term) => product * weights[term])).ToArray();
            foreach (var keep in sets.Skip(1))
            {
                var pooled = new BigInteger[16];
                foreach (var x in sets)
                    pooled[x & keep] += means[x];

                var inModel = true;
                foreach (var effect in subsets[keep].Skip(1))
                {
                    // A missing term must have zero log contrast at the reference levels.
                    var (p, q) = Products(pooled, subsets[effect], 0);
                    if (!Includes(effect) && p != q)
                        inModel = false;

                    var preserved = true;
                    foreach (var slice in subsets[15 ^ effect])
                    {
                        var (a, b) = Products(means, subsets[effect], slice);
                        var (c, d) = Products(pooled, subsets[effect], slice & keep);
                        if (a * d != b * c)
                            preserved = false;
                    }

                    var plan = graph.PlanCollapse(margins[keep], Generator.Of(margins[effect]));
                    Assert.Equal(preserved ? CollapseStatus.Preserved : CollapseStatus.NotGuaranteed, plan.Status);
                }

                Assert.Equal(inModel ? CollapseStatus.Preserved : CollapseStatus.NotGuaranteed,
                    graph.PlanCollapse(margins[keep]).Status);
            }
        }

        Assert.Equal(167, models);
    }

    // Taking logs of the ratio gives the alternating sum over all corners of the effect.
    private static (BigInteger Even, BigInteger Odd) Products(BigInteger[] means, int[] corners, int slice)
    {
        BigInteger even = 1, odd = 1;
        foreach (var x in corners)
        {
            if (BitOperations.PopCount((uint)x) % 2 == 0)
                even *= means[slice | x];
            else
                odd *= means[slice | x];
        }
        return (even, odd);
    }

    private static TableAxis Axis(string name) => TableAxis.Create<int>(name, [0, 1]);
}
