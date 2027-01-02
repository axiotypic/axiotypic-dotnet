// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class SelectionPathTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C23AnIneligibleNeighborLeavesTheLastRegularFitInTheTrace()
    {
        var a = TableAxis.Create<int>("A", [0, 1]);
        var b = TableAxis.Create<int>("B", [0, 1]);
        var table = CountTable.Create([a, b], [0, 8, 5, 2]);
        var lower = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.FixedTotal);
        var upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.FixedTotal);
        var trace = Selection.Stepwise(CandidateSet.Create(lower, upper), SearchDirection.Forward, cancellationToken: Token);

        // The main effects have positive margins. The saturated fit needs a zero in the first cell.
        Assert.False(trace.Complete);
        Assert.Same(trace.Start, Assert.Single(trace.Models));
        Assert.Equal((2, 2), (trace.Visits, trace.Fits));
        Assert.Equal(trace.Start!.EstimatedWorkspaceBytes, trace.CacheBytes);
        var move = Assert.Single(trace.Moves);
        Assert.False(move.Accepted);
        Assert.Null(move.Test);
        Assert.Contains("boundary", move.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void C23OnlyATieForFirstPlaceDecidesAMove()
    {
        var a = TableAxis.Create<int>("A", [0, 1]);
        var b = TableAxis.Create<int>("B", [0, 1]);
        var c = TableAxis.Create<int>("C", [0, 1]);
        // The support makes A and B identical. Their first tie loses to C. They tie again after C enters.
        var table = CountTable.Create([a, b, c], [3, 20, 0, 0, 0, 0, 4, 21],
            CellMask.Create([true, true, false, false, false, false, true, true]));
        var lower = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedTotal);
        var upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(c), Generator.Of(b), Generator.Of(a)),
            SamplingPlan.FixedTotal);
        var family = CandidateSet.Create(lower, upper);
        var options = new SelectionOptions { Entry = 1 };
        var trace = Selection.Stepwise(family, SearchDirection.Forward, options, cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        Assert.Equal([c, a], trace.Moves.Where(move => move.Accepted).Select(move => Assert.Single(move.Term.Axes)));
        Assert.Equal(trace.Moves[0].Reason, trace.Moves[1].Reason);
        Assert.Contains("tied", trace.Moves[3].Reason, StringComparison.Ordinal);
        Assert.Contains("tie", trace.Moves[4].Reason, StringComparison.Ordinal);
        Assert.Contains("Aliased", trace.Moves[5].Reason, StringComparison.Ordinal);

        // The start and the first two proposals use up the budget before C can compete.
        var partial = Selection.Stepwise(family, SearchDirection.Forward, options with { MaxCandidates = 3 },
            cancellationToken: Token);
        Assert.False(partial.Complete);
        Assert.Same(partial.Start, Assert.Single(partial.Models));
        Assert.Equal(2, partial.Moves.Count);
        Assert.All(partial.Moves, move =>
        {
            Assert.False(move.Accepted);
            Assert.Contains("incomplete", move.Reason, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void C23RemovalDistinguishesProbabilitiesThatBothRoundToOne()
    {
        var a = TableAxis.Create<int>("A", [.. Enumerable.Range(0, 9)]);
        var b = TableAxis.Create<int>("B", [.. Enumerable.Range(0, 9)]);
        var counts = Enumerable.Repeat(10_000L, 81).ToArray();
        counts[0]++;
        counts[9]--;
        var table = CountTable.Create([a, b], counts);
        var lower = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedTotal);
        var upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.FixedTotal);

        // Each column still sums to 90,000. Two rows miss by one, so the Pearson loss for A is 2/90,000.
        var trace = Selection.Stepwise(CandidateSet.Create(lower, upper), SearchDirection.Backward,
            new SelectionOptions { Statistic = NestedStatistic.Pearson }, cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        var first = trace.Moves.Where(move => move.Parent == -1).ToArray();
        Assert.Equal(2, first.Length);
        Assert.All(first, move =>
        {
            Assert.Equal(8, move.Test!.Value.DegreesOfFreedom);
            Assert.Equal(1, move.Test.Value.PValue);
        });
        Assert.Equal(2.0 / 90_000, first[0].Test!.Value.Statistic, 1e-10);
        Assert.Equal(0, first[1].Test!.Value.Statistic, 1e-10);
        Assert.True(first[1].Accepted);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void C23AnUnderflowedLowerTailLosesToAnExactlyZeroRemovalCost()
    {
        var a = TableAxis.Create<int>("A", [.. Enumerable.Range(0, 129)]);
        var b = TableAxis.Create<int>("B", [0, 1]);
        var counts = Enumerable.Repeat(10_000L, 258).ToArray();
        counts[0] = counts[1] = 10_001;
        counts[2] = counts[3] = 9_999;
        var table = CountTable.Create([a, b], counts);
        var lower = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedTotal);
        var upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.FixedTotal);
        var trace = Selection.Stepwise(CandidateSet.Create(lower, upper), SearchDirection.Backward, cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);

        // B has identical columns. Removing A replaces the four changed counts by 10,000.
        var first = trace.Moves.Where(move => move.Parent == -1).ToArray();
        Assert.Equal(2, first.Length);
        var row = first[0].Test!.Value;
        var column = first[1].Test!.Value;
        Assert.Equal(128, row.DegreesOfFreedom);
        Assert.Equal(0.000400000000666667, row.Statistic, 1e-10);
        Assert.Equal(0, column.Statistic);
        Assert.Equal((1.0, 1.0), (row.PValue, column.PValue));
        var accepted = Assert.Single(first, move => move.Accepted);
        Assert.Same(b, Assert.Single(accepted.Term.Axes));
    }

    [Fact]
    public void C23AdjacentSubnormalCutoffsRemainDistinct()
    {
        var a = TableAxis.Create<int>("A", [0, 1, 2]);
        var table = CountTable.Create([a], [802, 25, 25]);
        var lower = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedTotal);
        var upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.FixedTotal);
        var family = CandidateSet.Create(lower, upper);
        var test = Selection.TestOrder(family, 1, cancellationToken: Token);
        Assert.Equal(2, test.DegreesOfFreedom);
        Assert.True(double.IsSubnormal(test.PValue));
        var cutoff = Math.BitDecrement(test.PValue);
        // With two degrees of freedom the survival probability is exp(−x/2).
        Assert.True(Math.Exp(-test.Statistic / 2) > cutoff);
        var options = new SelectionOptions { Entry = cutoff, Removal = cutoff };
        var forward = Selection.Stepwise(family, SearchDirection.Forward, options, cancellationToken: Token);
        var backward = Selection.Stepwise(family, SearchDirection.Backward, options, cancellationToken: Token);
        Assert.False(Assert.Single(forward.Moves).Accepted);
        Assert.True(Assert.Single(backward.Moves).Accepted);
    }

    [Fact]
    public void C23AdjacentProbabilityCutoffsKeepTheirStrictAndInclusiveMeanings()
    {
        var a = TableAxis.Create<int>("A", [0, 1]);
        var table = CountTable.Create([a], [80, 20]);
        var lower = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedTotal);
        var upper = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.FixedTotal);
        var family = CandidateSet.Create(lower, upper);
        bool Accepted(SearchDirection direction, double cutoff) =>
            Assert.Single(Selection.Stepwise(family, direction, new SelectionOptions { Entry = cutoff, Removal = cutoff },
                cancellationToken: Token).Moves).Accepted;

        var p = Selection.TestOrder(family, 1, cancellationToken: Token).PValue;
        Assert.True(Accepted(SearchDirection.Forward, p));
        Assert.False(Accepted(SearchDirection.Forward, Math.BitDecrement(p)));
        Assert.False(Accepted(SearchDirection.Backward, p));
        Assert.True(Accepted(SearchDirection.Backward, Math.BitDecrement(p)));
    }

    [Fact]
    public void C22AdjustingForDChangesTheTestOfWM()
    {
        var t = TableAxis.Create<int>("T", [1, -1]);
        var w = TableAxis.Create<int>("W", [1, -1]);
        var m = TableAxis.Create<int>("M", [1, -1]);
        var d = TableAxis.Create<int>("D", [1, -1]);
        long[] layer = [38, 6, 10, 14, 10, 14, 10, 34];
        var table = CountTable.Create([t, w, m, d], [.. layer, .. layer]);
        var lower = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedTotal);
        var full = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(t, w, m, d)), SamplingPlan.FixedTotal);
        var family = CandidateSet.Create(lower, full);
        var pair = Generator.Of(w, m);

        // Within each T the pair margins come from [36, 8, 12, 12, 12, 12, 8, 36].
        // Both conditional odds ratios there are 2. Without WM use the WD and MD margins within each D.
        Check(Selection.Marginal(full, pair, cancellationToken: Token), 1, 23.880961174841744);
        Check(Selection.Partial(family.AllOfOrder(2), pair, cancellationToken: Token), 1, 5.935277403429916);
        Check(Selection.TestOrder(family, 2, cancellationToken: Token), 6, 100.97173053558373);
        Check(Selection.TestOrder(family, 3, cancellationToken: Token), 4, 5.145197261711125);
        Assert.Throws<ArgumentException>(() => Selection.Partial(full, pair, cancellationToken: Token));

        var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(full)).Fit;
        var cells = Enumerable.Range(0, 16).ToArray();
        // The signed log counts give the sum and difference of the two log odds ratios, divided by eight.
        var variance = 2 * layer.Sum(n => 1.0 / n) / 256;
        Last([1, 1, -1, -1, -1, -1, 1, 1], 0.4726606509356463, 5.683994672983759);
        Last([1, -1, -1, 1, -1, 1, 1, -1], 0.41925348655137357, 5.0417452340713895);

        void Last(double[] signs, double sumOfSquares, double wald)
        {
            var contrast = fit.Basis.CreateContrast(cells, [.. signs.Concat(signs).Select(sign => sign / 16)]);
            var estimate = SamplingInference.From(fit, Token).Estimate(contrast)[0];
            Assert.Equal(sumOfSquares, 16 * estimate.Estimate * estimate.Estimate, 1e-8);
            Assert.Equal(variance, estimate.StandardError * estimate.StandardError, 1e-10);
            var test = Selection.TestLast(fit, contrast.EqualTo(), Token);
            Assert.Equal(1, test.NumeratorDegreesOfFreedom);
            Assert.Equal(wald, test.Statistic, 1e-8);
        }

        static void Check(ChiSquaredTestResult test, int df, double expected)
        {
            Assert.Equal(df, test.DegreesOfFreedom);
            Assert.Equal(expected, test.Statistic, 1e-8);
        }
    }
}
