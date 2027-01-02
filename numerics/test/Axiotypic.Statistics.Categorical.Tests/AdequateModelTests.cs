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
        { AitkinCorrection.None, "ABC D, ABD ACD BCD", 23 },
        { AitkinCorrection.TermCount, "ABC ABD, ABC BCD", 16 }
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

    [Fact]
    public void C24TheThresholdTableShowsHowEachCeilingArises()
    {
        var family = Family(BranchCounts);
        var plain = Selection.AitkinThresholds(family, 0.05, AitkinCorrection.None, cancellationToken: Token);
        var corrected = Selection.AitkinThresholds(family, 0.05, AitkinCorrection.TermCount, cancellationToken: Token);
        Check(plain, [0.05, 0.05, 0.05], [3.8414588207, 10.3004741145, 38.0692646104]);
        // With four and six terms the probabilities are 1 − 0.95⁴ and 1 − 0.95⁶.
        Check(corrected, [0.05, 0.18549375, 0.264908109375], [3.8414588207, 7.0014240784, 33.1273580507]);

        // A caller's own correction takes the place of both. Bonferroni divides by the number of terms.
        var bonferroni = plain.ToDictionary(row => row.Order, row => 0.05 / row.TermCount);
        var own = Selection.AitkinThresholdsByOrder(family, bonferroni, cancellationToken: Token);
        // On 4 and 6 degrees of freedom the survival function is exp(−x/2) times a short polynomial in x/2.
        var three = (own[1].Cutoff - own[1].Upper.Deviance) / 2;
        var two = (own[2].Cutoff - own[2].Upper.Deviance) / 2;
        Assert.Equal(0.05 / 4, Math.Exp(-three) * (1 + three), 1e-12);
        Assert.Equal(0.05 / 6, Math.Exp(-two) * (1 + two + two * two / 2), 1e-12);
        Assert.Equal([0.05, 0.0125, 0.05 / 6], own.Select(row => row.Probability));

        static void Check(IReadOnlyList<AitkinThreshold> rows, double[] probabilities, double[] cutoffs)
        {
            Assert.Equal([4, 3, 2], rows.Select(row => row.Order));
            Assert.Equal([1, 4, 6], rows.Select(row => row.TermCount));
            Assert.Equal([1, 4, 6], rows.Select(row => row.Test.DegreesOfFreedom));
            double[] gains = [0.8127450777, 24.6649322889, 80.1633950947];
            for (var i = 0; i < rows.Count; i++)
            {
                Assert.Equal(probabilities[i], rows[i].Probability, 1e-14);
                Assert.Equal(cutoffs[i], rows[i].Cutoff, 1e-8);
                Assert.Equal(gains[i], rows[i].Test.Statistic, 1e-8);
                Assert.Equal(i == 0 ? 0 : Deviances[i == 1 ? "ABC ABD ACD BCD" : "AB AC AD BC BD CD"], rows[i].Upper.Deviance, 1e-8);
            }

            Assert.Same(rows[0].Lower, rows[1].Upper);
            Assert.Same(rows[1].Lower, rows[2].Upper);
        }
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
        Assert.Equal(1 - 0.95 * 0.95 * 0.95, rows[1].Probability, 1e-14);
        Assert.Equal("ABC AD BD CD", Label(rows[1].Upper));
        Assert.Empty(Selection.AitkinThresholds(CandidateSet.Create(required, required), 0.05, AitkinCorrection.None,
            cancellationToken: Token));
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
    public void C24AModelAboveTheNextCeilingIsNotReportedAsAdequate()
    {
        // With a ceiling of 10 for triples, [ABC][ABD][CD] and others have deviances between 5 and 10.
        var family = Family(BranchCounts);
        var cutoffs = new Dictionary<int, double> { [4] = 10, [3] = 10, [2] = 5 };
        var trace = Selection.Aitkin(family, cutoffs, cancellationToken: Token);
        Assert.Empty(trace.Models);
        Assert.False(trace.Complete);
        Assert.Equal("A model kept at order 3 exceeds the deviance ceiling for order 2.", trace.StoppingReason);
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
