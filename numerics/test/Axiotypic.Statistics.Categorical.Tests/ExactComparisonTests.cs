// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.TableReference;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class ExactComparisonTests
{
    // AC has the totals 2, 3, 3 and 2, and B = (5, 5). In this table all of the first level of B is at the first level of C.
    private static readonly CountTable Extreme = CountTable.Create(Axes(2, 2, 2), [2, 0, 0, 3, 3, 0, 0, 2]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C48TheStatisticOfTheLargerModelHasSixValues()
    {
        var law = Law(ConditionalProblem.Create(Model(Extreme, "B AC")));
        Assert.Equal(28, law.Count);
        var grouped = law.GroupBy(IntegerStatistics.FromMargin(Extreme, Extreme.Axes[1], Extreme.Axes[2]));

        // The number at the first level of both B and C runs from 0 to 5, and the other three totals follow from it.
        Assert.Equal((6, 4), (grouped.Count, grouped.OutcomeLength));
        int[] weights = [1, 25, 100, 100, 25, 1];
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal([i, 5 - i, 5 - i, i], grouped.Outcome(i).ToArray());
            Assert.Equal(weights[i] / 252.0, grouped.Probabilities[i]);
        }

        Assert.Equal(5, grouped.ObservedIndex);

        // Both extreme values are in the tail, because their weights tie. The tables themselves have another tail: four of them
        // are as unlikely as the observed one.
        var groups = grouped.Test(ExactTail.ProbabilityOrder);
        Assert.Equal((2.0 / 252, 1.0 / 252, 0, 6), (groups.PValue, groups.ObservedProbability, groups.UnresolvedProbability, groups.OutcomeCount));
        Assert.Null(groups.IntegerStatistic);
        Assert.Equal(4.0 / 252, law.Test(ExactTail.ProbabilityOrder).PValue);
        var tables = Test(ExactConditional.Test(ConditionalProblem.Create(Model(Extreme, "B AC")), TableOrdering.Probability, cancellationToken: Token));
        Assert.Equal((4.0 / 252, 1.0 / 252, 28), (tables.PValue, tables.ObservedProbability, tables.OutcomeCount));
    }

    [Fact]
    public void C48EachWayToAskGivesTheSameTest()
    {
        var problem = ConditionalProblem.Create(Model(Extreme, "B AC"));
        var margin = IntegerStatistics.FromMargin(Extreme, Extreme.Axes[1], Extreme.Axes[2]);
        var expected = Law(problem).GroupBy(margin).Test(ExactTail.ProbabilityOrder);
        var result = ExactConditional.Compare(problem, margin, ExactTail.ProbabilityOrder, cancellationToken: Token);
        Assert.Equal(expected, Test(result));
        Assert.Equal(28, result.TableCount);
        Assert.Equal(expected, Test(ExactConditional.Compare(Model(Extreme, "B AC"), Model(Extreme, "BC AC"), cancellationToken: Token)));
        // One of the four totals is enough, and it also gives the comparison a direction.
        var one = IntegerStatistics.Create(8, margin.Coefficients(0));
        var test = Test(ExactConditional.Compare(problem, one, ExactTail.ProbabilityOrder, cancellationToken: Token));
        Assert.Equal((expected.PValue, expected.OutcomeCount, 5), (test.PValue, test.OutcomeCount, test.IntegerStatistic));
        Assert.Equal(1.0 / 252, Test(ExactConditional.Compare(problem, one, ExactTail.Upper, cancellationToken: Token)).PValue);
        Assert.Equal(1, Test(ExactConditional.Compare(problem, one, ExactTail.Lower, cancellationToken: Token)).PValue);
        Assert.Equal(2.0 / 252, Test(ExactConditional.Compare(problem, one, ExactTail.Doubled, cancellationToken: Token)).PValue);
    }

    [Fact]
    public void ComparisonsAgreeWithGroupsMadeInFractions()
    {
        (string Name, int[] Levels, long[] Counts, string Reduced, long[] Weights)[] cases =
        [
            // The number with the first level of A and B, given C.
            ("common odds ratio", [2, 2, 3], [3, 1, 2, 1, 2, 0, 1, 2, 0, 3, 1, 2], "AC BC", [1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
            // Products of row and column scores.
            ("trend", [3, 4], [2, 1, 0, 0, 1, 1, 2, 0, 0, 0, 1, 2], "A B", [0, 0, 0, 0, 0, 1, 2, 5, 0, 2, 4, 10]),
            // Negative weights and gaps between the values.
            ("contrast", [2, 3], [4, 0, 2, 1, 3, 2], "A B", [-3, 0, 3, 3, 0, -3]),
        ];
        foreach (var (_, levels, counts, reduced, weights) in cases)
        {
            var shape = CountTable.Create(Axes(levels), counts);
            var tables = Tables(counts, _ => true, Margins(shape, reduced));
            var statistics = IntegerStatistics.Create(counts.Length, weights);
            var total = Sum(tables, _ => true);
            foreach (var observed in tables)
            {
                var problem = ConditionalProblem.Create(Model(CountTable.Create([.. shape.Axes], observed), reduced));
                var value = Value(observed);
                var groups = tables.GroupBy(Value).ToDictionary(group => group.Key, group => Sum(group, _ => true));
                var lower = Ratio(Sum(tables, table => Value(table) <= value), total);
                var upper = Ratio(Sum(tables, table => Value(table) >= value), total);
                var order = groups.Values.Where(weight => weight <= groups[value]).Aggregate(BigInteger.Zero, BigInteger.Add);
                Check(ExactTail.Lower, lower);
                Check(ExactTail.Upper, upper);
                Check(ExactTail.Doubled, Math.Min(1, 2 * Math.Min(lower, upper)));
                Check(ExactTail.ProbabilityOrder, Ratio(order, total));

                void Check(ExactTail tail, double expected)
                {
                    var test = Test(ExactConditional.Compare(problem, statistics, tail, cancellationToken: Token));
                    Assert.Equal(expected, test.PValue, 1e-12);
                    Assert.Equal(Ratio(groups[value], total), test.ObservedProbability, 1e-12);
                    Assert.Equal((groups.Count, value, 0), (test.OutcomeCount, test.IntegerStatistic, test.UnresolvedProbability));
                }
            }

            long Value(long[] table) => table.Zip(weights, (count, weight) => count * weight).Sum();
        }
    }

    [Fact]
    public void OneCellOfATwoByTwoTableAgreesWithTheHypergeometricTest()
    {
        foreach (var counts in new long[][] { [3, 1, 2, 6], [0, 5, 4, 1], [7, 0, 0, 2], [4, 4, 4, 4], [5, 0, 3, 0] })
        {
            var table = CountTable.Create(Axes(2, 2), counts);
            foreach (var tail in Enum.GetValues<ExactTail>())
            {
                var expected = FisherExact.Test(TwoWayTable.Analyze(Array.ConvertAll(counts, count => (int)count), 2, 2), tail);
                var test = Test(ExactConditional.Compare(ConditionalProblem.Create(Model(table, "A B")),
                    IntegerStatistics.Create(4, [1, 0, 0, 0]), tail, cancellationToken: Token));
                Assert.Equal(expected.PValue, test.PValue, 1e-12);
                Assert.Equal(expected.ObservedProbability, test.ObservedProbability, 1e-12);
                Assert.Equal(expected.Observed, test.IntegerStatistic);
            }
        }
    }

    [Fact]
    public void RationalScoresKeepTiesAndNearTiesApart()
    {
        var table = CountTable.Create(Axes(2, 3), [1, 2, 1, 1, 1, 2]);
        var problem = ConditionalProblem.Create(Model(table, "A B"));
        // Column scores of 0, 1/3 and 1 for the first row.
        var thirds = IntegerStatistics.FromRatios(6, [0, 1, 1, 0, 0, 0], [1, 3, 1, 1, 1, 1]);
        var whole = IntegerStatistics.Create(6, [0, 1, 3, 0, 0, 0]);
        var law = Law(problem);
        Assert.Equal(3, thirds.Multipliers[0]);
        var expected = law.GroupBy(whole);
        Same(expected, law.GroupBy(thirds));
        Assert.Equal(5, Test(ExactConditional.Compare(problem, thirds, ExactTail.Upper, cancellationToken: Token)).IntegerStatistic);

        // A decimal that is close to 1/3 is another number. The first rows 0, 3, 1 and 2, 0, 2 no longer tie.
        var close = law.GroupBy(IntegerStatistics.FromRatios(6, [0, 333_333_333, 1, 0, 0, 0], [1, 1_000_000_000, 1, 1, 1, 1]));
        Assert.True(close.Count > expected.Count);

        static void Same(ConditionalDistribution first, ConditionalDistribution second)
        {
            Assert.Equal(first.Count, second.Count);
            Assert.Equal(first.Probabilities.ToArray(), second.Probabilities.ToArray());
            for (var i = 0; i < first.Count; i++)
                Assert.Equal(first.Outcome(i).ToArray(), second.Outcome(i).ToArray());
        }
    }

    [Fact]
    public void TheObservedStatisticIsNotRounded()
    {
        // These two weights are the same number as doubles.
        long[] weights = [9_007_199_254_740_993, 9_007_199_254_740_992];
        var problem = ConditionalProblem.Create(CountTable.Create(Axes(2), [1, 0]), IntegerStatistics.Create(2, [1, 1]));
        var statistic = IntegerStatistics.Create(2, weights);
        var test = Test(ExactConditional.Compare(problem, statistic, ExactTail.Upper, cancellationToken: Token));
        Assert.Equal((0.5, weights[0]), (test.PValue, test.IntegerStatistic));
        var groups = Law(problem).GroupBy(statistic);
        Assert.Equal(groups.Outcome(groups.ObservedIndex!.Value)[0], test.IntegerStatistic);
    }

    [Fact]
    public void AResultStatesItsOrderOrItsTail()
    {
        var problem = ConditionalProblem.Create(Model(Extreme, "B AC"));
        foreach (var ordering in Enum.GetValues<TableOrdering>())
        {
            var test = Test(ExactConditional.Test(problem, ordering, cancellationToken: Token));
            Assert.Equal((ordering, null, null), (test.Ordering, test.Tail, test.IntegerStatistic));
            Assert.Equal(ordering != TableOrdering.Probability, test.Statistic.HasValue);
        }

        var one = IntegerStatistics.Create(8, [1, 1, 0, 0, 0, 0, 0, 0]);
        foreach (var tail in Enum.GetValues<ExactTail>())
        {
            var test = Test(ExactConditional.Compare(problem, one, tail, cancellationToken: Token));
            Assert.Equal((null, tail, null), (test.Ordering, test.Tail, test.Statistic));
            Assert.Equal(test, Law(problem).GroupBy(one).Test(tail));
        }

        var models = Test(ExactConditional.Compare(Model(Extreme, "B AC"), Model(Extreme, "BC AC"), cancellationToken: Token));
        Assert.Equal((null, ExactTail.ProbabilityOrder), (models.Ordering, models.Tail));
    }

    [Fact]
    public void AKnownOffsetMovesTheNullHypothesis()
    {
        // An offset of ln 2 in the first cell asks whether the odds ratio is 2, not 1. The weight of a table then has another
        // factor of 2 for each count there.
        var table = CountTable.Create(Axes(2, 2), [6, 2, 3, 5]);
        var problem = ConditionalProblem.Create(LogLinearSpec.Create(table,
            GeneratorSet.Maximal(Generator.Of(table.Axes[0]), Generator.Of(table.Axes[1])), SamplingPlan.Poisson,
            Offset.LogExposure<double>([2, 1, 1, 1])));
        var tables = Tables(table.Counts.ToArray(), _ => true, Margins(table, "A B"));
        var weights = tables.ConvertAll(other => Arrangements(other) * BigInteger.Pow(2, (int)other[0]));
        var total = weights.Aggregate(BigInteger.Add);
        var upper = tables.Zip(weights).Where(pair => pair.First[0] >= 6).Aggregate(BigInteger.Zero, (sum, pair) => sum + pair.Second);
        var test = Test(ExactConditional.Compare(problem, IntegerStatistics.Create(4, [1, 0, 0, 0]), ExactTail.Upper, cancellationToken: Token));
        Assert.Equal(Ratio(upper, total), test.PValue, 1e-12);
        // This tail compares whole numbers, so the rounded weights leave no doubt about the order.
        Assert.Equal(0, test.UnresolvedProbability);
        Assert.True(test.PValue > Test(ExactConditional.Compare(ConditionalProblem.Create(Model(table, "A B")),
            IntegerStatistics.Create(4, [1, 0, 0, 0]), ExactTail.Upper, cancellationToken: Token)).PValue);
    }

    [Fact]
    public void RoundedGroupsThatTieAreReported()
    {
        // With the same offset in every cell the weights are still symmetric, but they are now rounded.
        var problem = ConditionalProblem.Create(Extreme, FixedTotals(), Offset.Fixed<double>([.. Enumerable.Repeat(0.1, 8)]));
        var margin = IntegerStatistics.FromMargin(Extreme, Extreme.Axes[1], Extreme.Axes[2]);
        var test = Test(ExactConditional.Compare(problem, margin, ExactTail.ProbabilityOrder, cancellationToken: Token));
        Assert.Equal(2.0 / 252, test.PValue, 1e-12);
        Assert.Equal(1.0 / 252, test.UnresolvedProbability, 1e-12);
    }

    [Fact]
    public void AUniqueTableSaysNothing()
    {
        // With all of B at one level, the totals leave no choice.
        var table = CountTable.Create(Axes(2, 2, 2), [2, 3, 0, 0, 3, 2, 0, 0]);
        var result = ExactConditional.Compare(Model(table, "B AC"), Model(table, "BC AC"), cancellationToken: Token);
        var test = Test(result);
        Assert.Equal((1, 1, 1), (test.PValue, test.ObservedProbability, test.OutcomeCount));
        Assert.Equal((1, 1), (result.TableCount, result.VisitedStates));
    }

    [Fact]
    public void ModelsMustBeNested()
    {
        var spec = Model(Extreme, "B AC");
        var problem = ConditionalProblem.Create(spec);
        // AB and C are not among the totals of BC and AC.
        Refuse("The second model does not contain", () => ExactConditional.Compare(Model(Extreme, "AB C"), Model(Extreme, "BC AC"), cancellationToken: Token));
        Refuse("The second model does not contain", () => ExactConditional.Compare(Model(Extreme, "BC AC"), spec, cancellationToken: Token));
        Refuse("have the same totals", () => ExactConditional.Compare(spec, spec, cancellationToken: Token));
        // The number in A follows from the totals of A and C, and so does this combination of them with those of B.
        Refuse("follows from the fixed", () => ExactConditional.Compare(problem, IntegerStatistics.FromMargin(Extreme, Extreme.Axes[0]),
            ExactTail.ProbabilityOrder, cancellationToken: Token), "additional");
        Refuse("follows from the fixed", () => ExactConditional.Compare(problem, IntegerStatistics.Create(8, [5, 7, 3, 5, 9, 4, 7, 2]),
            ExactTail.Upper, cancellationToken: Token), "additional");
        // A change of one in one weight makes it a new statistic.
        Test(ExactConditional.Compare(problem, IntegerStatistics.Create(8, [5, 7, 3, 5, 9, 4, 7, 3]), ExactTail.Upper, cancellationToken: Token));

        // With one cell impossible, the interaction of three factors adds nothing to the pairs that a table can show.
        var support = CellMask.Create([true, true, true, true, true, true, true, false]);
        var bounded = CountTable.Create(Axes(2, 2, 2), [1, 2, 1, 1, 2, 1, 1, 0], support);
        Refuse("have the same totals", () => ExactConditional.Compare(Model(bounded, "AB AC BC"), Model(bounded, "ABC"), cancellationToken: Token));
        Test(ExactConditional.Compare(Model(Extreme, "AB AC BC"), Model(Extreme, "ABC"), cancellationToken: Token));

        // The two models must be for one experiment.
        var other = CountTable.Create([.. Extreme.Axes], [2, 0, 0, 3, 3, 0, 1, 2]);
        Refuse("The two models do not have the same counts", () => ExactConditional.Compare(Model(other, "B AC"), Model(Extreme, "BC AC"), cancellationToken: Token));
        Refuse("The two models do not have the same sampling plan", () => ExactConditional.Compare(Model(Extreme, "B AC", SamplingPlan.FixedTotal),
            Model(Extreme, "BC AC"), cancellationToken: Token));

        static void Refuse(string message, Action action, string parameter = "reduced") =>
            Assert.Contains(message, Assert.Throws<ArgumentException>(parameter, action).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AComparisonStopsAtItsLimits()
    {
        var problem = ConditionalProblem.Create(Model(Extreme, "B AC"));
        var margin = IntegerStatistics.FromMargin(Extreme, Extreme.Axes[1], Extreme.Axes[2]);
        var states = ExactConditional.Compare(problem, margin, ExactTail.ProbabilityOrder, cancellationToken: Token).VisitedStates;
        for (var limit = 1L; limit < states; limit++)
            Assert.Equal(EnumerationError.StateLimit, Run(new EnumerationBudget { MaxStates = limit })!.Error);
        Assert.Null(Run(new EnumerationBudget { MaxStates = states }));

        // Raise the storage to what each failure asked for, until there is enough.
        long bytes = 1, steps = 0;
        while (Run(new EnumerationBudget { MaxWorkspaceBytes = bytes }) is { } failure)
        {
            Assert.Equal((EnumerationError.WorkspaceLimit, bytes), (failure.Error, failure.Limit));
            Assert.NotNull(Run(new EnumerationBudget { MaxWorkspaceBytes = failure.Requested!.Value - 1 }));
            bytes = failure.Requested.Value;
            steps++;
        }

        // The two sets of equations, the independent rows, the weights, a few levels of the search and six groups.
        Assert.InRange(steps, 10, 20);

        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => ExactConditional.Compare(problem, margin, ExactTail.ProbabilityOrder, cancellationToken: source.Token));
        Assert.Throws<OperationCanceledException>(() => ExactConditional.Compare(Model(Extreme, "B AC"), Model(Extreme, "BC AC"), cancellationToken: source.Token));

        ExactResult.Failure? Run(EnumerationBudget budget) =>
            ExactConditional.Compare(problem, margin, ExactTail.ProbabilityOrder, budget, Token) as ExactResult.Failure;
    }

    [Fact]
    public void InvalidArgumentsThrow()
    {
        var spec = Model(Extreme, "B AC");
        var problem = ConditionalProblem.Create(spec);
        var one = IntegerStatistics.Create(8, [1, 0, 0, 0, 0, 0, 0, 0]);
        var two = IntegerStatistics.FromMargin(Extreme, Extreme.Axes[1]);
        var margins = ConditionalProblem.Create(MarginProblem.Create([.. Extreme.Axes], [Extreme.Project(Extreme.Axes[0], Extreme.Axes[2]),
            Extreme.Project(Extreme.Axes[1])]));
        Assert.Throws<ArgumentNullException>("reduced", () => ExactConditional.Compare(null!, one, ExactTail.Upper, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("additional", () => ExactConditional.Compare(problem, null!, ExactTail.Upper, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("reduced", () => ExactConditional.Compare(null!, spec, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("full", () => ExactConditional.Compare(spec, null!, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("tail", () => ExactConditional.Compare(problem, one, (ExactTail)4, cancellationToken: Token));
        Assert.Throws<ArgumentException>("tail", () => ExactConditional.Compare(problem, two, ExactTail.Upper, cancellationToken: Token));
        Assert.Throws<ArgumentException>("reduced", () => ExactConditional.Compare(margins, one, ExactTail.Upper, cancellationToken: Token));
        Assert.Throws<ArgumentException>("additional",
            () => ExactConditional.Compare(problem, IntegerStatistics.Create(4, [1, 0, 0, 0]), ExactTail.Upper, cancellationToken: Token));
        Assert.Throws<OverflowException>(() => ExactConditional.Compare(problem,
            IntegerStatistics.Create(8, [long.MaxValue / 2, 1, 0, 0, 0, 0, 0, 0]), ExactTail.Upper, cancellationToken: Token));

        var law = Law(problem);
        Assert.Throws<ArgumentNullException>("statistics", () => law.GroupBy(null!));
        Assert.Throws<ArgumentException>("statistics", () => law.GroupBy(IntegerStatistics.Create(4, [1, 0, 0, 0])));
        Assert.Throws<OverflowException>(() => law.GroupBy(IntegerStatistics.Create(8, [long.MaxValue, 0, 0, 0, 0, 0, 0, 0])));
        Assert.Throws<ArgumentException>("tail", () => law.Test(ExactTail.Doubled));
        Assert.Throws<ArgumentOutOfRangeException>("tail", () => law.Test((ExactTail)(-1)));
        // The law of the margins alone is the same, but it has nothing to test.
        var unobserved = Law(margins);
        Assert.Equal(law.Probabilities.ToArray(), unobserved.Probabilities.ToArray());
        var grouped = unobserved.GroupBy(one);
        Assert.Null(grouped.ObservedIndex);
        Assert.Throws<InvalidOperationException>(() => grouped.Test(ExactTail.Upper));
    }

    [Fact]
    public void GroupsCanBeGroupedAgain()
    {
        var law = Law(ConditionalProblem.Create(Model(Extreme, "B AC")));
        var direct = law.GroupBy(IntegerStatistics.Create(8, [1, 0, 0, 0, 1, 0, 0, 0]));
        var again = law.GroupBy(IntegerStatistics.Create(8, [1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0]))
            .GroupBy(IntegerStatistics.Create(2, [1, 1]));
        Assert.Equal(direct.Probabilities.ToArray(), again.Probabilities.ToArray());
        Assert.Equal((5, 5), (direct.ObservedIndex, again.ObservedIndex));
        Assert.Equal(direct.Test(ExactTail.Doubled), again.Test(ExactTail.Doubled));
    }

    [Fact]
    public void TheRankOfWholeNumbersIsExact()
    {
        // The rows (1, 10¹⁸) and (1, 10¹⁸ + 1) differ by less than a double can show. Three times the first is no news.
        const long large = 1_000_000_000_000_000_000;
        var rank = new IntegerRank();
        rank.Add(Rows([1, large], [3, 3 * large], [0, 0]), Token);
        Assert.Equal(1, rank.Rank);
        rank.Add(Rows([1, large + 1]), Token);
        Assert.Equal(2, rank.Rank);

        // Four rows of rank three: the last is the first minus the second plus twice the third.
        rank = new IntegerRank();
        rank.Add(Rows([0, 2, 4, 1], [0, 2, 4, 2], [3, 0, 0, 5], [6, 0, 0, 9]), Token);
        Assert.Equal(3, rank.Rank);

        static FeasibilityProblem Rows(params long[][] rows) => new([.. Enumerable.Range(0, rows[0].Length).Select(cell =>
            rows.Index().Where(pair => pair.Item[cell] != 0).Select(pair => (pair.Index, pair.Item[cell])).ToArray())], new long[rows.Length]);
    }

    private static IntegerStatistics FixedTotals()
    {
        var (b, ac) = (IntegerStatistics.FromMargin(Extreme, Extreme.Axes[1]), IntegerStatistics.FromMargin(Extreme, Extreme.Axes[0], Extreme.Axes[2]));
        return IntegerStatistics.Create(8, [.. b.Coefficients(0), .. b.Coefficients(1), .. ac.Coefficients(0), .. ac.Coefficients(1),
            .. ac.Coefficients(2), .. ac.Coefficients(3)]);
    }

    private static ConditionalDistribution Law(ConditionalProblem problem) =>
        Assert.IsType<EnumerationResult.Complete>(ExactConditional.Enumerate(problem, cancellationToken: Token)).Distribution;

    private static ConditionalTest Test(ExactResult result) => Assert.IsType<ExactResult.Complete>(result).Test;

    private static BigInteger Sum(IEnumerable<long[]> tables, Func<long[], bool> isIncluded) =>
        tables.Where(isIncluded).Aggregate(BigInteger.Zero, (sum, table) => sum + Arrangements(table));

    private static double Ratio(BigInteger part, BigInteger total) => (double)part / (double)total;
}
