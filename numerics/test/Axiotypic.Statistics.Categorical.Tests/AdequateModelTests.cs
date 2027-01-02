// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class AdequateModelTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly long[] BranchCounts = [10, 16, 26, 53, 16, 2, 12, 13, 19, 20, 3, 6, 23, 14, 12, 29];
    private static readonly long[] EdgeCounts = [32, 18, 4, 12, 55, 11, 5, 25, 10, 6, 12, 42, 7, 4, 21, 22];

    // Every model that either search of BranchCounts fits after the saturated one, with its deviance from iterative
    // proportional fitting in Python. The README describes the calculation.
    private static readonly Dictionary<string, double> Deviances = new()
    {
        ["ABC ABD ACD BCD"] = 0.8127450777,
        ["ABC ABD BCD"] = 0.8753888294,
        ["ABC ABD ACD"] = 5.1464332138,
        ["ABC ABD CD"] = 5.6683631222,
        ["ABC ACD BCD"] = 5.7085237347,
        ["ABC AD BCD"] = 5.9400310332,
        ["ABC ACD BD"] = 7.2375020974,
        ["ABC BCD"] = 7.6888731544,
        ["ABC AD BD CD"] = 8.1891534922,
        ["ABD ACD BCD"] = 9.7667019872,
        ["ABC BD CD"] = 11.1618332235,
        ["ABD AC BCD"] = 11.1984331464,
        ["ABC AD CD"] = 15.6724311497,
        ["ABC CD"] = 16.4184878634,
        ["ABC ABD"] = 18.0740254357,
        ["ABD ACD BC"] = 19.4003165075,
        ["ABD AC BC CD"] = 19.4004106628,
        ["AB ACD BCD"] = 21.8387188355,
        ["AB AC AD BCD"] = 21.9768464217,
        ["ABC AD BD"] = 24.3044486744,
        ["ABC BD"] = 24.5277025315,
        ["AB ACD BC BD"] = 25.3972490246,
        ["AB AC AD BC BD CD"] = 25.4776773666,
        ["ABC AD"] = 29.9158244699,
        ["ABC D"] = 30.0256362473
    };

    private static CandidateSet Family(long[] counts, params int[] order)
    {
        TableAxis[] axes = [.. "ABCD".Select(name => TableAxis.Create<int>(name.ToString(), [0, 1]))];
        var table = CountTable.Create(axes, counts);
        if (order.Length > 0)
            table = table.Reorder([.. order.Select(i => axes[i])]);
        return CandidateSet.Create(
            LogLinearSpec.Create(table, GeneratorSet.Maximal([.. axes.Select(axis => Generator.Of(axis))]), SamplingPlan.FixedTotal),
            LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(axes)), SamplingPlan.FixedTotal));
    }

    private static string Name(TableTerm term) => string.Concat(term.Axes.Select(axis => axis.Name).Order(StringComparer.Ordinal));

    /// <summary>Names a hierarchy by its maximal terms, whatever the order of the axes.</summary>
    private static string Label(IEnumerable<string> terms)
    {
        var all = terms.Where(term => term.Length > 0).ToArray();
        return string.Join(" ", all.Where(term => !all.Any(other => other.Length > term.Length && term.All(other.Contains)))
            .Order(StringComparer.Ordinal));
    }

    private static string Label(TableFit fit) => Label(fit.Spec.Terms.Select(Name));

    private static string[] Labels(SearchTrace trace) => [.. trace.Models.Select(Label).Order(StringComparer.Ordinal)];

    /// <summary>Names the model that a move proposes, by following its parents back to the start.</summary>
    private static string Proposal(SearchTrace trace, SearchMove move)
    {
        var terms = trace.StartSpec.Terms.Select(Name).ToHashSet();
        for (var next = move; ; next = trace.Moves[next.Parent])
        {
            terms.Remove(Name(next.Term));
            if (next.Parent < 0)
                return Label(terms);
        }
    }

    private static Dictionary<int, double> Cutoffs(IReadOnlyList<AitkinThreshold> thresholds) =>
        thresholds.ToDictionary(row => row.Order, row => row.Cutoff);

    public static TheoryData<AitkinCorrection, string, int> Variants => new()
    {
        { AitkinCorrection.None, "ABC CD, ABD ACD BCD", 23 },
        { AitkinCorrection.TermCount, "ABC ABD CD, ABC BCD", 16 }
    };

    [Theory]
    [MemberData(nameof(Variants))]
    [Trait("Tier", "Slow")]
    public void C24EachCorrectionKeepsItsModelsAndDecisionsInEveryAxisOrder(AitkinCorrection correction, string minimal, int tested)
    {
        var orders = from a in Enumerable.Range(0, 4)
                     from b in Enumerable.Range(0, 4)
                     from c in Enumerable.Range(0, 4)
                     where a != b && a != c && b != c
                     select new[] { a, b, c, 6 - a - b - c };
        string[]? decisions = null;
        foreach (var order in orders)
        {
            var family = Family(BranchCounts, order);
            var cutoffs = Cutoffs(Selection.AitkinThresholds(family, 0.05, correction, cancellationToken: Token));
            var trace = Selection.Aitkin(family, cutoffs, cancellationToken: Token);
            Assert.True(trace.Complete, trace.StoppingReason);
            Assert.True(trace.Exploratory);
            Assert.Equal(minimal, string.Join(", ", Labels(trace)));
            Assert.Equal(tested + 1, trace.Fits);

            // A model can be reached by several paths. Each distinct one is taken once, if it is adequate.
            var moves = trace.Moves.Where(move => move.Criterion.HasValue).ToLookup(move => Proposal(trace, move));
            Assert.Equal(tested, moves.Count);
            foreach (var group in moves)
            {
                var expected = Deviances[group.Key];
                Assert.All(group, move => Assert.Equal(expected, move.Criterion!.Value, 1e-8));
                Assert.All(group, move => Assert.Equal(cutoffs[move.Term.Axes.Count], move.Cutoff));
                Assert.Equal(expected <= group.First().Cutoff ? 1 : 0, group.Count(move => move.Accepted));
            }

            Assert.All(trace.Moves.Where(move => !move.Criterion.HasValue),
                move => Assert.Equal("Required by a retained interaction.", move.Reason));
            string[] current = [.. moves.Select(group => $"{group.Key}: {group.Any(move => move.Accepted)}").Order(StringComparer.Ordinal)];
            decisions ??= current;
            Assert.Equal(decisions, current);
        }
    }

    // For an even number of degrees of freedom the survival function is exp(−x/2) times a partial sum of its series.
    private static double UpperProbability(double x, int df)
    {
        var term = Math.Exp(-x / 2);
        var sum = term;
        for (var i = 1; i < df / 2; i++)
            sum += term *= x / 2 / i;
        return sum;
    }

    [Theory]
    [InlineData(AitkinCorrection.None, 0.0975)]
    [InlineData(AitkinCorrection.TermCount, 0.40126306076162109375)]
    public void C24KeepingATripleGivesNoCreditForItWhenPairsAreTested(AitkinCorrection correction, double joint)
    {
        // Every adequate model keeps a triple, so judge each one against the fit with all triples. The ten optional triples
        // and pairs have one degree of freedom each. This test does not use the ceilings that the library calculates.
        var family = Family(BranchCounts);
        var cutoffs = Cutoffs(Selection.AitkinThresholds(family, 0.05, correction, cancellationToken: Token));
        var trace = Selection.Aitkin(family, cutoffs, cancellationToken: Token);
        var pairs = trace.Moves.Where(move => move.Term.Axes.Count == 2 && move.Criterion.HasValue).ToArray();
        Assert.NotEmpty(pairs);
        Assert.All(pairs, move =>
        {
            var loss = Deviances[Proposal(trace, move)] - Deviances["ABC ABD ACD BCD"];
            Assert.Equal(UpperProbability(loss, 10) < joint, move.Reason == "Deviance exceeds the order cutoff.");
        });
        Assert.All(trace.Models, fit => Assert.True(UpperProbability(fit.Deviance - Deviances["ABC ABD ACD BCD"], 10) > joint));
    }

    [Fact]
    public void C24AStrongPairStaysBesideTwoKeptTriples()
    {
        // Dropping CD from [ABC][ABD][CD] costs 12.4 on one degree of freedom. Without a correction the search ends first.
        var family = Family(BranchCounts);
        var cutoffs = Cutoffs(Selection.AitkinThresholds(family, 0.05, AitkinCorrection.TermCount, cancellationToken: Token));
        var trace = Selection.Aitkin(family, cutoffs, cancellationToken: Token);
        var drop = Assert.Single(trace.Moves, move =>
            move.Criterion.HasValue && Proposal(trace, move) == "ABC ABD" && Name(move.Term) == "CD");
        Assert.False(drop.Accepted);
        Assert.Equal(12.4, drop.Test!.Value.Statistic, 0.05);
    }

    [Fact]
    public void C24TheThresholdTableShowsHowEachCeilingArises()
    {
        var family = Family(BranchCounts);
        var plain = Selection.AitkinThresholds(family, 0.05, AitkinCorrection.None, cancellationToken: Token);
        var corrected = Selection.AitkinThresholds(family, 0.05, AitkinCorrection.TermCount, cancellationToken: Token);
        // The four triples cannot all go. The last ceiling covers them and the six pairs, at 1 − 0.95² or 1 − 0.95¹⁰.
        Check(plain, [0.05, 0.05, 0.0975], [3.8414588207, 10.3004741145, 16.8879399040]);
        Check(corrected, [0.05, 0.18549375, 0.40126306076162109375], [3.8414588207, 7.0014240784, 11.2708349440]);

        // A caller's own correction takes the place of both. Bonferroni divides by the number of terms.
        var bonferroni = plain.ToDictionary(row => row.Order, row => 0.05 / row.TermCount);
        var own = Selection.AitkinThresholdsByOrder(family, bonferroni, cancellationToken: Token);
        var joint = 1 - (1 - 0.05 / 4) * (1 - 0.05 / 6);
        Assert.Equal(0.05 / 4, UpperProbability(own[1].Cutoff - own[1].Upper.Deviance, 4), 1e-12);
        Assert.Equal(joint, UpperProbability(own[2].Cutoff - own[2].Upper.Deviance, 10), 1e-12);
        Assert.Equal(joint, own[2].Probability, 1e-14);

        static void Check(IReadOnlyList<AitkinThreshold> rows, double[] probabilities, double[] cutoffs)
        {
            Assert.Equal([4, 3, 2], rows.Select(row => row.Order));
            Assert.Equal([4, 3, 3], rows.Select(row => row.BaselineOrder));
            Assert.Equal([1, 4, 6], rows.Select(row => row.TermCount));
            Assert.Equal([1, 4, 10], rows.Select(row => row.Test.DegreesOfFreedom));
            double[] gains = [0.8127450777, 24.6649322889, 104.8283273836];
            for (var i = 0; i < rows.Count; i++)
            {
                Assert.Equal(probabilities[i], rows[i].Probability, 1e-14);
                Assert.Equal(Math.Log(1 - probabilities[i]), rows[i].LogLowerProbability, 1e-14);
                Assert.Equal(cutoffs[i], rows[i].Cutoff, 1e-8);
                Assert.Equal(gains[i], rows[i].Test.Statistic, 1e-8);
                Assert.Equal(i == 0 ? 0 : Deviances["ABC ABD ACD BCD"], rows[i].Upper.Deviance, 1e-8);
            }

            Assert.Same(rows[0].Lower, rows[1].Upper);
            Assert.Same(rows[1].Upper, rows[2].Upper);
        }
    }

    [Fact]
    public void C24AnOrderThatCanGoEntirelyStartsTheNextOneAfresh()
    {
        // Only A and B are associated, so no triple is needed.
        var family = Family([36, 36, 36, 36, 4, 4, 4, 4, 4, 4, 4, 4, 36, 36, 36, 36]);
        var rows = Selection.AitkinThresholds(family, 0.05, AitkinCorrection.TermCount, cancellationToken: Token);
        Assert.Equal([(4, 4, 1), (3, 3, 4), (2, 2, 6)],
            rows.Select(row => (row.Order, row.BaselineOrder, row.Test.DegreesOfFreedom)));
        Assert.Equal(1 - Math.Pow(0.95, 6), rows[2].Probability, 1e-14);
        Assert.Equal(1 - Math.Pow(0.95, 6), UpperProbability(rows[2].Cutoff - rows[2].Upper.Deviance, 6), 1e-12);
        var trace = Selection.Aitkin(family, Cutoffs(rows), cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        Assert.Equal(["AB C D"], Labels(trace));
    }

    [Fact]
    public void C24AFourWayInteractionThatStaysCoversEveryLowerOrder()
    {
        var family = Family(EdgeCounts);
        var rows = Selection.AitkinThresholds(family, 0.05, AitkinCorrection.TermCount, cancellationToken: Token);
        Assert.Equal([4, 4, 4], rows.Select(row => row.BaselineOrder));
        Assert.Equal([1, 5, 11], rows.Select(row => row.Test.DegreesOfFreedom));
        double[] expected = [3.8414588207, 6.9257782147, 11.1449631172];
        Assert.All(rows.Zip(expected), pair => Assert.Equal(pair.Second, pair.First.Cutoff, 1e-8));
        var trace = Selection.Aitkin(family, Cutoffs(rows), cancellationToken: Token);
        Assert.Equal(["ABCD"], Labels(trace));
        Assert.Contains(trace.Moves, move => move.Reason == "Required by a retained interaction.");
    }

    [Fact]
    public void C24OnlyOptionalTermsCountTowardACorrection()
    {
        var all = Family(BranchCounts);
        var axes = all.Largest.Table.Axes;
        var required = LogLinearSpec.Create(all.Largest.Table,
            GeneratorSet.Maximal(Generator.Of(axes[0], axes[1], axes[2]), Generator.Of(axes[3])), SamplingPlan.FixedTotal);
        var rows = Selection.AitkinThresholds(CandidateSet.Create(required, all.AllOfOrder(3)), 0.05, AitkinCorrection.TermCount,
            cancellationToken: Token);
        Assert.Equal([(3, 3), (2, 3)], rows.Select(row => (row.Order, row.TermCount)));
        // ABC stays anyway. Dropping the other triples costs 7.38, above the 5.43 allowed, so the pairs are pooled with them.
        Assert.Equal([3, 3], rows.Select(row => row.BaselineOrder));
        Assert.Equal(1 - Math.Pow(0.95, 6), rows[1].Probability, 1e-14);
        Assert.Equal("ABC D", Label(rows[1].Lower));
        Assert.Empty(Selection.AitkinThresholds(CandidateSet.Create(required, required), 0.05, AitkinCorrection.None,
            cancellationToken: Token));
    }

    [Fact]
    public void C24ACorrectedProbabilityThatRoundsToOneKeepsItsLowerTail()
    {
        var family = Family(BranchCounts);
        var rows = Selection.AitkinThresholds(family, 0.9999, AitkinCorrection.TermCount, cancellationToken: Token);
        Assert.Equal(1, rows[2].Probability);
        // Even the four-way interaction exceeds its tiny allowance, so the last ceiling covers all 11 terms.
        Assert.Equal(11 * Math.Log(0.0001), rows[2].LogLowerProbability, 1e-9);
        // Near zero the lower tail on 11 degrees of freedom is (x/2)^5.5 / Γ(6.5). Γ(6.5) is 10395 √π / 64.
        Assert.Equal(2 * Math.Pow(10395 * Math.Sqrt(Math.PI) / 64 * 1e-44, 1 / 5.5), rows[2].Cutoff - rows[2].Upper.Deviance, 1e-14);
        var trace = Selection.Aitkin(family, Cutoffs(rows), cancellationToken: Token);
        Assert.Equal(rows[2].Cutoff, trace.Cutoffs![2]);
        var probabilities = rows.ToDictionary(row => row.Order, row => row.Probability);
        Assert.Throws<ArgumentException>(() => Selection.AitkinThresholdsByOrder(family, probabilities, cancellationToken: Token));
    }

    [Fact]
    public void C24ThresholdsRejectMissingProbabilitiesAndNonregularFits()
    {
        var family = Family(BranchCounts);
        foreach (var bad in new[] { 0, 1, -0.1, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Selection.AitkinThresholds(family, bad, AitkinCorrection.None, cancellationToken: TestContext.Current.CancellationToken));
            var table = new Dictionary<int, double> { [4] = 0.05, [3] = bad, [2] = 0.05 };
            Assert.Contains("order 3", Assert.Throws<ArgumentException>(() => Selection.AitkinThresholdsByOrder(family, table, cancellationToken: TestContext.Current.CancellationToken)).Message,
                StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentException>(() => Selection.AitkinThresholdsByOrder(family, new Dictionary<int, double> { [4] = 0.05 }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => Selection.AitkinThresholds(family, 0.05, (AitkinCorrection)2, cancellationToken: TestContext.Current.CancellationToken));
        long[] zero = [.. BranchCounts];
        zero[0] = 0;
        Assert.Throws<InvalidOperationException>(() =>
            Selection.AitkinThresholds(Family(zero), 0.05, AitkinCorrection.None, cancellationToken: Token));
    }

    [Fact]
    public void C24ALowerCeilingForTheNextOrderStopsRemovalsButKeepsTheModel()
    {
        // Pooling one optional pair with four triples lowers the quantile. Its 95% point on 4 df is 9.49, and the 90.25%
        // point on 5 df is 9.30.
        var all = Family(BranchCounts);
        var axes = all.Largest.Table.Axes;
        Generator Pair(int i, int j) => Generator.Of(axes[i], axes[j]);
        var required = LogLinearSpec.Create(all.Largest.Table,
            GeneratorSet.Maximal(Pair(0, 1), Pair(0, 2), Pair(0, 3), Pair(1, 2), Pair(1, 3)), SamplingPlan.FixedTotal);
        var rows = Selection.AitkinThresholds(CandidateSet.Create(required, all.AllOfOrder(3)), 0.05, AitkinCorrection.None,
            cancellationToken: Token);
        Assert.Equal(9.487729036781154, rows[0].Cutoff - rows[0].Upper.Deviance, 1e-9);
        Assert.Equal(9.304996964, rows[1].Cutoff - rows[1].Upper.Deviance, 1e-8);

        // [ABD][ACD][BCD] has deviance 9.77. It passes at order 3 and loses nothing at order 2.
        var cutoffs = new Dictionary<int, double> { [4] = 10, [3] = 10, [2] = 9 };
        var trace = Selection.Aitkin(all, cutoffs, cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        Assert.Contains("ABD ACD BCD", Labels(trace));
        Assert.All(trace.Moves.Where(move => move.Accepted), move => Assert.True(move.Criterion <= move.Cutoff));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void C24EveryBudgetKeepsOnlyModelsOfTheFullSearch()
    {
        var family = Family(BranchCounts);
        var cutoffs = Cutoffs(Selection.AitkinThresholds(family, 0.05, AitkinCorrection.TermCount, cancellationToken: Token));
        var full = Selection.Aitkin(family, cutoffs, cancellationToken: Token);
        var found = 0;
        for (var visits = 1; visits < full.Visits; visits++)
        {
            var partial = Selection.Aitkin(family, cutoffs, new SelectionOptions { MaxCandidates = visits }, Token);
            Assert.False(partial.Complete);
            Assert.Contains("visits", partial.StoppingReason, StringComparison.Ordinal);
            Assert.Equal(visits, partial.Visits);
            Assert.Subset(Labels(full).ToHashSet(), Labels(partial).ToHashSet());
            Assert.True(partial.Models.Count >= found);
            found = partial.Models.Count;
        }

        Assert.Equal(1, found);
        Assert.Equal(full.Moves.Count + 1, full.Visits);
    }

    [Fact]
    public void C24ATraceRecordsItsMethodAndCeilings()
    {
        var family = Family(BranchCounts);
        var cutoffs = new Dictionary<int, double> { [4] = 4, [3] = 12, [2] = 40, [1] = 7 };
        var trace = Selection.Aitkin(family, cutoffs, cancellationToken: Token);
        cutoffs[3] = 0;
        Assert.Equal(SearchMethod.Aitkin, trace.Method);
        Assert.Null(trace.StepwiseDirection);
        Assert.Equal([(2, 40.0), (3, 12.0), (4, 4.0)], trace.Cutoffs!.OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value)));
        var repeat = Selection.Aitkin(trace.Candidates, trace.Cutoffs!, trace.Options, Token);
        Assert.Equal(trace.Moves, repeat.Moves);
        Assert.Equal(Labels(trace), Labels(repeat));

        var path = Selection.Stepwise(family, SearchDirection.Backward, cancellationToken: Token);
        Assert.Equal(SearchMethod.Stepwise, path.Method);
        Assert.Null(path.Cutoffs);
        Assert.Equal(SearchMethod.Wermuth, GraphBackward.Wermuth(family, cancellationToken: Token).Method);
        Assert.Equal(SearchMethod.EdwardsKreiner, GraphBackward.EdwardsKreiner(family, cancellationToken: Token).Method);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void C24EachEdgeRuleTestsAnEdgeAgainAfterKeepingIt(bool decomposable)
    {
        var family = Family(EdgeCounts);
        var trace = decomposable ? GraphBackward.Wermuth(family, cancellationToken: Token)
            : GraphBackward.EdwardsKreiner(family, cancellationToken: Token);
        Assert.True(trace.Complete, trace.StoppingReason);
        Assert.True(trace.Exploratory);
        var index = 0;
        var parent = -1;

        // The first pass keeps AD at .05. Once BC is gone, AD is the chord of a four-cycle.
        Pass("BC", ("AB", 4, 13.558910132), ("AC", 4, 75.514184607), ("AD", 4, 10.561272986), ("BC", 4, 8.441872624),
            ("BD", 4, 13.689837438), ("CD", 4, 57.672746607));
        if (decomposable)
        {
            Pass("AB", ("AB", 2, 5.931444588), ("AC", 2, 67.886719063), ("AD", 0, 0), ("BD", 2, 6.31449326), ("CD", 2, 50.297402429));
            Pass("AD", ("AC", 2, 67.886719063), ("AD", 2, 4.816995341), ("BD", 1, 7.355496051), ("CD", 2, 50.297402429));
            Pass(null, ("AC", 1, 73.206199803), ("BD", 1, 7.355496051), ("CD", 1, 55.616883168));
        }
        else
        {
            Pass("AD", ("AB", 2, 5.931444588), ("AC", 2, 67.886719063), ("AD", 3, 6.269529985), ("BD", 2, 6.31449326), ("CD", 2, 50.297402429));
            Pass(null, ("AB", 1, 4.478909945), ("AC", 1, 70.712662368), ("BD", 1, 4.861958616), ("CD", 1, 53.123345733));
        }

        Assert.Equal(trace.Moves.Count, index);
        var graph = ModelGraph.Analyze(Assert.Single(trace.Models).Spec);
        Assert.True(graph.IsGraphical);
        Assert.Equal(decomposable, graph.IsDecomposable);
        Assert.Equal([decomposable ? "AC BD CD" : "AB AC BD CD"], Labels(trace));

        void Pass(string? deleted, params (string Edge, int Df, double Statistic)[] expected)
        {
            var next = parent;
            foreach (var (edge, df, statistic) in expected)
            {
                var move = trace.Moves[index];
                Assert.Equal((edge, parent, edge == deleted), (Name(move.Term), move.Parent, move.Accepted));
                if (df == 0)
                {
                    Assert.Null(move.Test);
                    Assert.Contains("decomposability", move.Reason, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Equal(df, move.Test!.Value.DegreesOfFreedom);
                    Assert.Equal(statistic, move.Test.Value.Statistic, 1e-8);
                }

                if (move.Accepted)
                    next = index;
                index++;
            }

            parent = next;
        }
    }

    [Fact]
    public void C24AFourCycleCanStartOnlyTheGraphicalSearch()
    {
        var all = Family(EdgeCounts);
        var axes = all.Largest.Table.Axes;
        Generator Pair(int i, int j) => Generator.Of(axes[i], axes[j]);
        var cycle = LogLinearSpec.Create(all.Largest.Table,
            GeneratorSet.Maximal(Pair(0, 1), Pair(0, 2), Pair(1, 3), Pair(2, 3)), SamplingPlan.FixedTotal);
        var family = CandidateSet.Create(all.Required, cycle);
        Assert.Throws<ArgumentException>(() => GraphBackward.Wermuth(family, cancellationToken: Token));
        Assert.Equal(["AB AC BD CD"], Labels(GraphBackward.EdwardsKreiner(family, cancellationToken: Token)));

        // All pairs without their triples form a complete graph, but not a graphical model.
        var pairs = CandidateSet.Create(all.Required, all.AllOfOrder(2));
        Assert.Throws<ArgumentException>(() => GraphBackward.Wermuth(pairs, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => GraphBackward.EdwardsKreiner(pairs, cancellationToken: Token));
    }
}
