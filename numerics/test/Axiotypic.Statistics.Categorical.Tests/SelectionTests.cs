// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class SelectionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static TableAxis Axis(string name) => TableAxis.Create<int>(name, [0, 1]);

    private static CandidateSet Family(long[] counts, bool pairs = false)
    {
        var a = Axis("A");
        var b = Axis("B");
        var c = Axis("C");
        var table = CountTable.Create([a, b, c], counts);
        var main = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b), Generator.Of(c));
        var top = pairs ? GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(b, c), Generator.Of(a, c))
            : GeneratorSet.Maximal(Generator.Of(a, b, c));
        return CandidateSet.Create(LogLinearSpec.Create(table, main, SamplingPlan.FixedTotal),
            LogLinearSpec.Create(table, top, SamplingPlan.FixedTotal));
    }

    [Theory]
    [InlineData(SearchDirection.Forward)]
    [InlineData(SearchDirection.Backward)]
    [InlineData(SearchDirection.Alternating)]
    public void C23OnlyTheFirstPairIsAssociated(SearchDirection direction)
    {
        var family = Family([18, 18, 2, 2, 2, 2, 18, 18]);
        var trace = Selection.Stepwise(family, direction, cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        var fit = Assert.Single(trace.Models);
        Assert.Equal(3, fit.DegreesOfFreedom);
        Assert.Equal([0, 1], fit.Spec.Terms[^1].AxisIndices);
        Assert.All(trace.Moves, move => Assert.NotEmpty(move.Reason));
        var changes = trace.Moves.Where(move => move.Accepted).ToArray();
        Assert.Equal(direction == SearchDirection.Backward ? 3 : 1, changes.Length);
        if (direction == SearchDirection.Backward)
            Assert.Equal(3, changes[0].Term.Axes.Count);
        else
        {
            var first = Assert.Single(changes);
            Assert.Equal(8 * (18 * Math.Log(1.8) + 2 * Math.Log(0.2)), first.Test!.Value.Statistic, 1e-8);
            Assert.Equal(1, first.Test.Value.DegreesOfFreedom);
        }
    }

    [Fact]
    public void C23UnderflowDoesNotChangeThePathWhenAxesAreReordered()
    {
        var original = Family([7200, 200, 1800, 800, 800, 1800, 200, 7200]);
        var axes = original.Largest.Table.Axes;
        var reordered = original.Largest.Table.Reorder(axes[2], axes[0], axes[1]);
        var other = CandidateSet.Create(
            LogLinearSpec.Create(reordered, GeneratorSet.Maximal([.. axes.Select(axis => Generator.Of(axis))]), SamplingPlan.FixedTotal),
            LogLinearSpec.Create(reordered, GeneratorSet.Maximal(Generator.Of([.. axes])), SamplingPlan.FixedTotal));
        foreach (var family in new[] { original, other })
        {
            var trace = Selection.Stepwise(family, SearchDirection.Forward, cancellationToken: Token);
            Assert.True(trace.Complete, trace.StoppingReason);
            // The three one-df statistics are 4803.61 (AB), 14722.57 (AC) and 7709.79 (BC).
            var pairs = trace.Moves.Where(move => move.Parent == -1 && move.Test.HasValue).ToArray();
            Assert.Equal(3, pairs.Length);
            Assert.All(pairs, move => Assert.Equal(0, move.Test!.Value.PValue));
            var path = trace.Moves.Where(move => move.Accepted)
                .Select(move => string.Concat(move.Term.Axes.Select(axis => axis.Name).Order(StringComparer.Ordinal)));
            Assert.Equal(["AC", "BC"], path);
        }
    }

    [Fact]
    public void C22MarginalResolvesEquivalentFixedAxes()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [1, 2, 3, 4]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.FixedBy(a));
        var term = Generator.Of(Axis("A"), b);
        var expected = Selection.Partial(spec, term, cancellationToken: Token);
        var actual = Selection.Marginal(spec, term, cancellationToken: Token);
        Assert.Equal(expected.Statistic, actual.Statistic, 1e-12);
        Assert.Throws<ArgumentException>(() => Selection.Marginal(spec, Generator.Of(b), cancellationToken: Token));
    }

    [Fact]
    public void C22TermTestsIdentifyTheSupportLimit()
    {
        var a = Axis("A");
        var b = Axis("B");
        var c = TableAxis.Create<int>("C", [.. Enumerable.Range(0, 65)]);
        var counts = Enumerable.Repeat(10L, 260).ToArray();
        counts[0] = 0;
        var table = CountTable.Create([a, b, c], counts);
        var term = Generator.Of(a, b);
        var lower = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.FixedTotal);
        var upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(term), SamplingPlan.FixedTotal);
        var family = CandidateSet.Create(lower, upper);
        var failure = Assert.Throws<InvalidOperationException>(() => Selection.Partial(upper, term, cancellationToken: Token));
        Assert.Contains("MaxCells", failure.Message, StringComparison.Ordinal);
        Assert.Contains("256", failure.Message, StringComparison.Ordinal);
        Assert.Contains("260", failure.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Selection.TestOrder(family, 2, cancellationToken: Token));
        var options = new LogLinearOptions { BoundaryHandling = BoundaryHandling.Extend, Support = new SupportOptions { MaxCells = 260 } };
        // Collapsing C leaves the 2 × 2 table [640, 650, 650, 650].
        var partial = Selection.Partial(upper, term, options: options, cancellationToken: Token);
        var order = Selection.TestOrder(family, 2, options: options, cancellationToken: Token);
        foreach (var test in new[] { partial, order })
        {
            Assert.Equal(1, test.DegreesOfFreedom);
            Assert.Equal(0.03891002171, test.Statistic, 1e-9);
        }
    }

    [Fact]
    public void C22JointPartialAndMarginalTestsUseDifferentDimensions()
    {
        var family = Family([18, 18, 2, 2, 2, 2, 18, 18]);
        var axes = family.Largest.Table.Axes;
        var term = Generator.Of(axes[0], axes[1]);
        var marginal = Selection.Marginal(family.Largest, term, cancellationToken: Token);
        var partial = Selection.Partial(family.AllOfOrder(2), term, cancellationToken: Token);
        var joint = Selection.TestOrder(family, 2, cancellationToken: Token);
        Assert.Equal(1, marginal.DegreesOfFreedom);
        Assert.Equal(1, partial.DegreesOfFreedom);
        Assert.Equal(3, joint.DegreesOfFreedom);
        var expected = 8 * (18 * Math.Log(1.8) + 2 * Math.Log(0.2));
        Assert.Equal(expected, marginal.Statistic, 1e-8);
        Assert.Equal(expected, partial.Statistic, 1e-8);
        Assert.Equal(expected, joint.Statistic, 1e-8);
    }

    [Fact]
    public void C22TestLastUsesTheSpecifiedSignedContrast()
    {
        var family = Family([18, 18, 2, 2, 2, 2, 18, 18]);
        var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(family.Largest)).Fit;
        var contrast = fit.Basis.Contrast([0, 1, 2, 3, 4, 5, 6, 7], [1, 1, -1, -1, -1, -1, 1, 1]);
        var test = Selection.TestLast(fit, contrast.EqualTo(), Token);
        var estimate = 4 * Math.Log(9);
        Assert.Equal(estimate * estimate / (4.0 / 18 + 4.0 / 2), test.Statistic, 1e-8);
    }

    private static CandidateSet AliasedPair()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [0, 8, 5, 2], CellMask.Create([false, true, true, true]));
        var required = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.FixedTotal);
        var largest = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.FixedTotal);
        return CandidateSet.Create(required, largest);
    }

    [Fact]
    public void C23BoundaryAndAliasedChangesCannotEnterAPath()
    {
        var family = Family([0, 2, 3, 4, 5, 6, 7, 0]);
        var trace = Selection.Stepwise(family, SearchDirection.Backward, cancellationToken: Token);
        Assert.False(trace.Complete);
        Assert.Empty(trace.Models);
        Assert.Contains("boundary", trace.StoppingReason, StringComparison.OrdinalIgnoreCase);

        var alias = Selection.Stepwise(AliasedPair(), SearchDirection.Forward, cancellationToken: Token);
        Assert.Contains("Aliased", Assert.Single(alias.Moves).Reason, StringComparison.Ordinal);
        Assert.Same(alias.Start, Assert.Single(alias.Models));
    }

    [Fact]
    public void C23TheBudgetIncludesExcludedTermsCacheHitsAndTheStartingModel()
    {
        var family = Family([18, 18, 2, 2, 2, 2, 18, 18]);
        var options = new SelectionOptions();
        Assert.Equal(10_000, options.MaxCandidates);
        var early = Selection.Stepwise(family, SearchDirection.Backward, options with { MaxCandidates = 2 }, cancellationToken: Token);
        Assert.False(early.Complete);
        Assert.Equal(2, early.Visits);
        Assert.Equal(1, early.Fits);
        Assert.False(Assert.Single(early.Moves).Accepted);
        var limited = Selection.Stepwise(family, SearchDirection.Forward, options with { MaxCacheBytes = 1 }, cancellationToken: Token);
        Assert.False(limited.Complete);
        Assert.Empty(limited.Models);
        var cycle = Selection.Stepwise(family, SearchDirection.Alternating, options with { Entry = 1, Removal = 0 },
            cancellationToken: Token);
        Assert.False(cycle.Complete);
        Assert.Contains("recurred", cycle.StoppingReason, StringComparison.Ordinal);
        Assert.True(cycle.Fits < cycle.Visits);
        var aic = Selection.Stepwise(family, SearchDirection.Forward, options with { Rule = SelectionRule.Aic },
            cancellationToken: Token);
        Assert.True(aic.Complete);
        Assert.True(Assert.Single(aic.Moves, move => move.Accepted).Criterion < 0);
        var cp = Selection.Stepwise(family, SearchDirection.Forward, options with { Rule = SelectionRule.Cp },
            cancellationToken: Token);
        Assert.False(cp.Complete);
        Assert.Contains("scale", cp.StoppingReason, StringComparison.Ordinal);
    }

    [Fact]
    public void C23AnExplicitStartCanRemoveOnlyOptionalTermsWithCp()
    {
        // The alternating perturbation leaves all pair margins unchanged and gives the
        // reference model positive residual dispersion on its one remaining degree of freedom.
        var all = Family([18, 17, 2, 3, 2, 3, 18, 17], pairs: true);
        var axes = all.Largest.Table.Axes;
        var required = LogLinearSpec.Create(all.Largest.Table,
            GeneratorSet.Maximal(Generator.Of(axes[0], axes[1]), Generator.Of(axes[2])), SamplingPlan.FixedTotal);
        var start = all.Largest.Reduce(Generator.Of(axes[0], axes[2]));
        var family = CandidateSet.Create(required, all.Largest);
        var options = new SelectionOptions { Rule = SelectionRule.Cp };
        var inadequate = Selection.Aitkin(all, new Dictionary<int, double> { [2] = 0.01 }, cancellationToken: Token);
        Assert.Empty(inadequate.Models);
        Assert.Contains("ceiling", inadequate.StoppingReason, StringComparison.Ordinal);
        var trace = Selection.Stepwise(family, SearchDirection.Backward, options, start, Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        var removal = Assert.Single(trace.Moves, move => move.Accepted);
        Assert.Equal([1, 2], removal.Term.AxisIndices);
        Assert.Equal(-2, removal.Criterion!.Value, 1e-9);
        // The four large cells miss 17.5 by half, the other four miss 2.5 by half, on one residual df.
        Assert.Equal(1 / 17.5 + 1 / 2.5, trace.Dispersion!.Value, 1e-9);
        var replay = Selection.Stepwise(trace.Candidates, trace.StepwiseDirection!.Value, trace.Options, trace.StartSpec, Token);
        Assert.Equal(trace.Moves, replay.Moves);
        Assert.Equal((trace.Visits, trace.Fits, trace.CacheBytes), (replay.Visits, replay.Fits, replay.CacheBytes));
        Assert.Equal(3, Assert.Single(trace.Models).DegreesOfFreedom);
        Assert.Throws<ArgumentException>(() => Selection.Stepwise(family, SearchDirection.Forward, options, all.Required, Token));
    }

    [Theory]
    [InlineData(SearchDirection.Forward, 11, 11)]
    [InlineData(SearchDirection.Backward, 16, 8)]
    [InlineData(SearchDirection.Alternating, 29, 12)]
    public void C23EveryVisitMatchesTheFourPairHierarchy(SearchDirection direction, int visits, int fits)
    {
        var (table, r, s, o, a) = OpinionTable();
        var main = GeneratorSet.Maximal(Generator.Of(r), Generator.Of(s), Generator.Of(o), Generator.Of(a));
        var pairs = GeneratorSet.Maximal(Generator.Of(r, s), Generator.Of(r, o), Generator.Of(s, o), Generator.Of(o, a));
        var family = CandidateSet.Create(LogLinearSpec.Create(table, main, SamplingPlan.FixedTotal),
            LogLinearSpec.Create(table, pairs, SamplingPlan.FixedTotal));
        var trace = Selection.Stepwise(family, direction, new SelectionOptions { Entry = 0.1 }, cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        Assert.Equal((visits, fits), (trace.Visits, trace.Fits));
        Assert.Equal(48, Assert.Single(trace.Models).DegreesOfFreedom);

        // Each edge of a tree adds the gain for its own two-way margin. Given O, R and S are independent.
        const double RS = 12.013927613286434, RO = 301.39093080837955, SO = 72.76940329412335, OA = 558.9180787821479;
        var index = 0;
        var parent = -1;
        if (direction == SearchDirection.Backward)
        {
            Pass(false, "RS", ("RS", 0), ("RO", RO - RS), ("SO", SO - RS), ("OA", OA));
            Pass(false, null, ("RO", RO), ("SO", SO), ("OA", OA));
        }
        else
        {
            Pass(true, "OA", ("RS", RS), ("RO", RO), ("SO", SO), ("OA", OA));
            if (direction == SearchDirection.Alternating)
                Pass(false, null, ("OA", OA));
            Pass(true, "RO", ("RS", RS), ("RO", RO), ("SO", SO));
            if (direction == SearchDirection.Alternating)
                Pass(false, null, ("RO", RO), ("OA", OA));
            Pass(true, "SO", ("RS", RS), ("SO", SO));
            if (direction == SearchDirection.Alternating)
                Pass(false, null, ("RO", RO), ("SO", SO), ("OA", OA));
            Pass(true, null, ("RS", 0));
        }

        Assert.Equal(trace.Moves.Count, index);

        void Pass(bool add, string? winner, params (string Pair, double Gain)[] expected)
        {
            if (!add)
            {
                foreach (var axis in table.Axes)
                {
                    var excluded = trace.Moves[index++];
                    Assert.Same(axis, Assert.Single(excluded.Term.Axes));
                    Assert.Equal(parent, excluded.Parent);
                    Assert.False(excluded.Addition);
                    Assert.False(excluded.Accepted);
                    Assert.Null(excluded.Test);
                    Assert.Contains("Required", excluded.Reason, StringComparison.Ordinal);
                }
            }

            var next = parent;
            foreach (var (pair, gain) in expected)
            {
                var move = trace.Moves[index++];
                Assert.Equal(pair, string.Concat(move.Term.Axes.Select(axis => axis.Name)));
                Assert.Equal((parent, add, pair == winner), (move.Parent, move.Addition, move.Accepted));
                Assert.Equal(add ? 0.1 : 0.05, move.Cutoff);
                Assert.Equal(pair switch { "RS" => 1, "OA" => 10, _ => 2 }, move.Test!.Value.DegreesOfFreedom);
                Assert.Equal(gain, move.Test.Value.Statistic, 1e-8);
                if (move.Accepted)
                    next = index - 1;
            }

            parent = next;
        }
    }

    private static (CountTable Table, TableAxis R, TableAxis S, TableAxis O, TableAxis A) OpinionTable()
    {
        var r = Axis("R");
        var s = Axis("S");
        var o = TableAxis.Create<int>("O", [-1, 0, 1]);
        var a = TableAxis.Create<int>("A", [0, 1, 2, 3, 4, 5]);
        // The three factors are independent given O. All one-way margins are uniform.
        var counts = new long[72];
        for (var i = 0; i < counts.Length; i++)
        {
            var x = i / 6 % 3 - 1;
            counts[i] = (2 + (i < 36 ? x : -x)) * (4 + (i / 18 % 2 == 0 ? x : -x)) * (3 + (i % 6 < 3 ? 2 : -2) * x);
        }

        return (CountTable.Create([r, s, o, a], counts), r, s, o, a);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void C23AndC24RecoverThreeMinimalModelsInBothAxisOrders()
    {
        var (original, r, s, o, a) = OpinionTable();
        Assert.Equal(1728, original.Total);
        var main = GeneratorSet.Maximal(Generator.Of(r), Generator.Of(s), Generator.Of(o), Generator.Of(a));
        var saturated = GeneratorSet.Maximal(Generator.Of(r, s, o, a));
        // At either extreme of O the relative counts are 1 ± x. The middle contributes zero.
        static double Gain(double x) => 1152 * ((1 + x) * Math.Log(1 + x) + (1 - x) * Math.Log(1 - x));

        foreach (var table in new[] { original, original.Reorder(a, o, s, r) })
        {
            var lower = LogLinearSpec.Create(table, main, SamplingPlan.FixedTotal);
            var largest = LogLinearSpec.Create(table, saturated, SamplingPlan.FixedTotal);
            var family = CandidateSet.Create(lower, largest);
            var forward = Selection.Stepwise(family, SearchDirection.Forward, new SelectionOptions { Entry = 0.1 },
                cancellationToken: Token);
            Assert.True(forward.Complete, forward.StoppingReason);
            Assert.Equal(48, Assert.Single(forward.Models).DegreesOfFreedom);
            var accepted = forward.Moves.Where(move => move.Accepted).ToArray();
            Assert.Equal(3, accepted.Length);
            double[] expected = [Gain(2.0 / 3), Gain(0.5), Gain(0.25)];
            for (var i = 0; i < accepted.Length; i++)
                Assert.Equal(expected[i], accepted[i].Test!.Value.Statistic, 1e-8);
            Assert.Equal(expected.Sum(), forward.Start!.Deviance, 1e-8);

            // Requiring a further gain of 55 after OA admits RO, SO and RA. The two
            // remaining edges RS and SA together gain less than 55.
            var pairs = CandidateSet.Create(lower, family.AllOfOrder(2));
            var ceilings = new Dictionary<int, double> { [2] = Gain(0.5) + Gain(0.25) - 55 };
            var branches = Selection.Aitkin(pairs, ceilings, cancellationToken: Token);
            Assert.True(branches.Complete, branches.StoppingReason);
            var minimal = branches.Models.Select(fit => string.Join(" ", fit.Spec.Terms.Where(t => t.Axes.Count == 2)
                .Select(t => string.Concat(t.Axes.Select(axis => axis.Name).Order(StringComparer.Ordinal)))
                .Order(StringComparer.Ordinal))).Order(StringComparer.Ordinal);
            Assert.Equal(["AO AR", "AO OR", "AO OS"], minimal);
        }
    }

    [Fact]
    public void C24AnUnresolvedDeletionDoesNotProveMinimality()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [6, 66, 6, 129]);
        var lower = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.FixedTotal);
        var upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.FixedTotal);
        var family = CandidateSet.Create(lower, upper);
        SearchTrace Run(int iterations) => Selection.Aitkin(family, new Dictionary<int, double> { [2] = 2 },
            new SelectionOptions { FitOptions = new LogLinearOptions { Counts = new CountFitOptions { MaxIterations = iterations } } }, Token);
        var limited = Run(7);
        Assert.False(limited.Complete);
        Assert.Contains("NotConverged", Assert.Single(limited.Moves).Reason, StringComparison.Ordinal);
        Assert.Empty(limited.Models);
        var complete = Run(8);
        Assert.True(complete.Complete, complete.StoppingReason);
        Assert.Equal(1.242135, Assert.Single(complete.Models).Deviance, 1e-6);
    }

    [Fact]
    public void C24TinyUpperTailsStayFiniteWithAndWithoutCorrection()
    {
        var a = Axis("A");
        var b = TableAxis.Create<int>("B", [0, 1, 2]);
        var table = CountTable.Create([a, b], [1, 1, 1, 1, 1, 1]);
        TableFit Fit(GeneratorSet terms) => Assert.IsType<TableFitResult.Regular>(
            LogLinear.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal))).Fit;
        var lower = Fit(GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)));
        var upper = Fit(GeneratorSet.Maximal(Generator.Of(a, b)));
        // The upper tail for two degrees of freedom is exp(−x/2).
        foreach (var size in new[] { 1, 2, 1000 })
            Assert.Equal(-2 * Math.Log(size * 1e-20), Selection.AitkinCutoff(lower, upper, 1e-20, size), 1e-10);
    }

    [Fact]
    public void C24AnAliasedPairCanBeRemovedWithoutATest()
    {
        var trace = Selection.Aitkin(AliasedPair(), new Dictionary<int, double> { [2] = 1 }, cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        var fit = Assert.Single(trace.Models);
        Assert.Equal(trace.Start!.Rank, fit.Rank);
        Assert.Equal(trace.Start.Deviance, fit.Deviance, 1e-10);
        Assert.DoesNotContain(fit.Spec.Terms, term => term.Axes.Count == 2);
        var move = Assert.Single(trace.Moves);
        Assert.True(move.Accepted);
        Assert.Null(move.Test);
        Assert.Contains("Aliased", move.Reason, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void C24ALargeFamilyRetainsTheSmallLowerTail()
    {
        var a = TableAxis.Create<int>("A", [.. Enumerable.Range(0, 11)]);
        var b = TableAxis.Create<int>("B", [.. Enumerable.Range(0, 11)]);
        var table = CountTable.Create([a, b], [.. Enumerable.Repeat(1L, 121)]);
        TableFit Fit(GeneratorSet terms) => Assert.IsType<TableFitResult.Regular>(
            LogLinear.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal), new LogLinearOptions(), Token)).Fit;
        var lower = Fit(GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)));
        var upper = Fit(GeneratorSet.Maximal(Generator.Of(a, b)));
        // For 100 df, bisect on x until the Poisson(x/2) probability of at least 50 equals 0.95^1000.
        Assert.Equal(16.40123897605, Selection.AitkinCutoff(lower, upper, 0.05, 1000) - upper.Deviance, 1e-9);
    }

    [Fact]
    public void C24TheFamilyCorrectionChangesTheCommonThreshold()
    {
        var family = Family([18, 18, 2, 2, 2, 2, 18, 18]);
        var lower = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(family.AllOfOrder(2))).Fit;
        var upper = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(family.Largest)).Fit;
        // A squared standard normal has one degree of freedom. Its 95th percentile is 1.95996398454 squared.
        Assert.Equal(3.8414588207, Selection.AitkinCutoff(lower, upper, 0.05), 1e-9);
        Assert.Equal(3.8414588207, Selection.AitkinCutoff(lower, upper, 1 - Math.Sqrt(0.95), 2), 1e-9);
    }

    [Fact]
    public void C24ThreeSymmetricMinimalBranchesRemainAfterDeduplication()
    {
        var family = Family([80, 5, 5, 5, 5, 5, 5, 80], pairs: true);
        // With any one pair, the two large counts share a fitted value of 42.5 with two small ones.
        var onePair = 4 * (80 * Math.Log(80 / 42.5) + 5 * Math.Log(5 / 42.5));
        var main = 4 * (80 * Math.Log(80 / 23.75) + 15 * Math.Log(5 / 23.75));
        var cutoffs = new Dictionary<int, double> { [2] = (onePair + main) / 2 };
        var trace = Selection.Aitkin(family, cutoffs, cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        Assert.True(trace.Exploratory);
        Assert.Equal(8, trace.Fits);
        Assert.Equal(13, trace.Visits);
        Assert.Equal(3, trace.Models.Count);
        Assert.All(trace.Models, fit => Assert.Equal(onePair, fit.Deviance, 1e-8));
        Assert.Equal(3, trace.Models.Select(fit => string.Join(",", fit.Spec.Terms[^1].AxisIndices)).Distinct().Count());
        var limited = Selection.Aitkin(family, cutoffs, new SelectionOptions { MaxCandidates = 5 }, Token);
        Assert.False(limited.Complete);
        Assert.Empty(limited.Models);
        // The final three visits each rule out deleting the last pair on a different branch.
        var partial = Selection.Aitkin(family, cutoffs, new SelectionOptions { MaxCandidates = 12 }, Token);
        Assert.False(partial.Complete);
        Assert.Equal(2, partial.Models.Count);
        Assert.All(partial.Models, fit => Assert.Equal(onePair, fit.Deviance, 1e-8));
    }

    [Fact]
    public void C24TheCacheLimitPreservesOnlyFullyCheckedBranches()
    {
        var family = Family([80, 5, 5, 5, 5, 5, 5, 80], pairs: true);
        // Two pairs give deviance 24.08 and one gives 159.61. The first two failed deletions
        // establish one minimal model before the last distinct one-pair fit fills the cache.
        var cutoffs = new Dictionary<int, double> { [2] = 50 };
        var full = Selection.Aitkin(family, cutoffs, cancellationToken: Token);
        Assert.True(full.Complete, full.StoppingReason);
        Assert.Equal(3, full.Models.Count);
        var options = new SelectionOptions { MaxCacheBytes = full.CacheBytes - 1 };
        var partial = Selection.Aitkin(family, cutoffs, options, Token);
        Assert.False(partial.Complete);
        Assert.Contains("cache", partial.StoppingReason, StringComparison.Ordinal);
        var fit = Assert.Single(partial.Models);
        Assert.Equal(2, fit.Spec.Terms.Count(term => term.Axes.Count == 2));
        Assert.DoesNotContain(fit.Spec.Terms, term => term.AxisIndices.SequenceEqual([0, 1]));
    }

    [Fact]
    public void C24AfterRemovingOneEdgeOnlyTheGraphicalSearchCanRemoveTheOppositeEdge()
    {
        var axes = new[] { Axis("R"), Axis("S"), Axis("O"), Axis("A") };
        // Each pair except SA contributes a factor of four on agreement. SA is the only
        // conditional independence, and deleting RO next would leave an induced four-cycle.
        var counts = new long[16];
        for (var i = 0; i < counts.Length; i++)
        {
            long Weight(int x, int y) => ((i & x) == 0) == ((i & y) == 0) ? 4 : 1;
            counts[i] = 10 * Weight(8, 4) * Weight(8, 2) * Weight(8, 1) * Weight(4, 2) * Weight(2, 1);
        }

        var table = CountTable.Create(axes, counts);
        var required = GeneratorSet.Maximal([.. axes.Select(a => Generator.Of(a))]);
        var family = CandidateSet.Create(LogLinearSpec.Create(table, required, SamplingPlan.FixedTotal),
            LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(axes)), SamplingPlan.FixedTotal));
        var first = GraphBackward.Wermuth(family, cancellationToken: Token);
        var second = GraphBackward.EdwardsKreiner(family, cancellationToken: Token);
        foreach (var trace in new[] { first, second })
        {
            Assert.True(trace.Complete, trace.StoppingReason);
            Assert.Equal([1, 3], trace.Moves.First(move => move.Accepted).Term.AxisIndices);
            var opposite = Assert.Single(trace.Moves, move => move.Parent >= 0 && move.Term.AxisIndices.SequenceEqual([0, 2]));
            Assert.Equal(trace == second, opposite.Test.HasValue);
        }
    }
}
