// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.TableReference;

namespace Axiotypic.Statistics.Categorical.Tests;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

public sealed class ExactConditionalTests
{
    // The margins are A = (5, 5), B = (5, 5) and C = (5, 5), and AC has the totals 2, 3, 3 and 2.
    private static readonly CountTable Cube = CountTable.Create(Axes(2, 2, 2), [1, 1, 1, 2, 2, 1, 1, 1]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C46TwelveTablesHaveRowAndColumnTotalsOneTwoThree()
    {
        var table = CountTable.Create(Axes(3, 3), [1, 0, 0, 0, 2, 0, 0, 0, 3]);
        var law = Law(ConditionalProblem.Create(Model(table, "A B")));
        Assert.Equal(12, law.Count);
        Assert.Equal(9, law.OutcomeLength);
        CheckLaw(law, Tables(table.Counts.ToArray(), _ => true, Margins(table, "A B")), table.Counts);

        // This table is the only one with a Pearson statistic of at least 12.
        var test = Test(ConditionalProblem.Create(Model(table, "A B")), TableOrdering.Pearson);
        Assert.Equal(1.0 / 60, test.PValue);
        Assert.Equal(12, test.Statistic!.Value, 1e-10);
        Assert.Equal(12, test.OutcomeCount);
    }

    [Fact]
    public void C46EachOrderAgreesWithASortInFractions()
    {
        CheckOrders(CountTable.Create(Axes(3, 3), [1, 0, 0, 0, 2, 0, 0, 0, 3]));
        // The table [2, 2, 2; 2, 0, 0] has the same margins, and the same deviance because 4⁴ = (2²)⁴.
        CheckOrders(CountTable.Create(Axes(2, 3), [4, 1, 1, 0, 1, 1]));
        // Here the three orders give three p-values. The fractions come from a separate script.
        var table = CountTable.Create(Axes(3, 3), [2, 0, 2, 2, 0, 2, 0, 2, 0]);
        CheckOrders(table);
        var problem = ConditionalProblem.Create(Model(table, "A B"));
        Assert.Equal(11.0 / 75, Test(problem, TableOrdering.Probability).PValue);
        Assert.Equal(1.0 / 25, Test(problem, TableOrdering.Pearson).PValue);
        Assert.Equal(3.0 / 35, Test(problem, TableOrdering.Deviance).PValue);
    }

    // Test every table with these margins.
    private static void CheckOrders(CountTable shape)
    {
        var tables = Tables(shape.Counts.ToArray(), _ => true, Margins(shape, "A B"));
        var rows = shape.Margin(shape.Axes[0]);
        var columns = shape.Margin(shape.Axes[1]);
        var products = shape.Counts.ToArray().Select((_, i) => (BigInteger)rows[i / columns.Length] * columns[i % columns.Length]).ToArray();
        var common = products.Aggregate(BigInteger.One, (product, value) => product * value);
        foreach (var observed in tables)
        {
            var problem = ConditionalProblem.Create(Model(CountTable.Create([.. shape.Axes], observed), "A B"));
            foreach (var ordering in Enum.GetValues<TableOrdering>())
            {
                // A table is in the tail if its key is at least that of the observed table. A key is a fraction.
                var key = Key(ordering, observed);
                var expected = Ratio(Sum(tables.Where(table => Compare(Key(ordering, table), key) >= 0)), Sum(tables));
                var test = Test(problem, ordering);
                Assert.Equal(expected, test.PValue, 1e-12);
                Assert.Equal(Ratio(Arrangements(observed), Sum(tables)), test.ObservedProbability, 1e-12);
                Assert.Equal(0, test.UnresolvedProbability);
                Assert.Equal(tables.Count, test.OutcomeCount);
            }
        }

        (BigInteger Numerator, BigInteger Denominator) Key(TableOrdering ordering, long[] table) => ordering switch
        {
            TableOrdering.Probability => (1, Arrangements(table)),
            // The sum of n²/(rc) over a common denominator.
            TableOrdering.Pearson => (table.Index().Aggregate(BigInteger.Zero,
                (sum, pair) => sum + (pair.Item * pair.Item * common / products[pair.Index])), 1),
            _ => (table.Aggregate(BigInteger.One, (product, n) => product * BigInteger.Pow(n, (int)n)), 1),
        };
    }

    [Fact]
    public void C46TwoByTwoTablesAgreeWithTheHypergeometricTest()
    {
        var axes = Axes(2, 2);
        for (var code = 1; code < 625; code++)
        {
            long[] counts = [code % 5, code / 5 % 5, code / 25 % 5, code / 125];
            var expected = FisherExact.Test(TwoWayTable.Analyze(Array.ConvertAll(counts, count => (int)count), 2, 2), ExactTail.ProbabilityOrder);
            var problem = ConditionalProblem.Create(Model(CountTable.Create(axes, counts), "A B"));
            var test = Test(problem, TableOrdering.Probability);
            Assert.Equal(expected.PValue, test.PValue, 1e-12);
            Assert.Equal(expected.ObservedProbability, test.ObservedProbability, 1e-12);
            Assert.Equal(expected.Support.Upper - expected.Support.Lower + 1, test.OutcomeCount);
            Assert.Null(test.Statistic);
        }
    }

    [Fact]
    public void C46AnEmptyRowChangesNothing()
    {
        long[] rows = [3, 1, 0, 1, 2, 4];
        var full = CountTable.Create(Axes(2, 3), rows);
        var padded = CountTable.Create(Axes(3, 3), [3, 1, 0, 0, 0, 0, 1, 2, 4]);
        foreach (var ordering in Enum.GetValues<TableOrdering>())
        {
            var expected = Test(ConditionalProblem.Create(Model(full, "A B")), ordering);
            Assert.Equal(expected, Test(ConditionalProblem.Create(Model(padded, "A B")), ordering));
            // A design that fixes the rows drops the empty one, and its totals are those of the model.
            var plan = SamplingPlan.FixedBy(padded.Axes[0]);
            Assert.Equal(expected, Test(ConditionalProblem.Create(Model(padded, "A B", plan)), ordering));
        }
    }

    [Fact]
    public void ATableWithNoObservationsIsTheOnlyOne()
    {
        var table = CountTable.Create(Axes(2, 2), [0, 0, 0, 0]);
        foreach (var ordering in Enum.GetValues<TableOrdering>())
        {
            var result = ExactConditional.Test(ConditionalProblem.Create(Model(table, "A B")), ordering, cancellationToken: Token);
            Assert.Equal(1, result.VisitedStates);
            var test = Assert.IsType<ExactResult.Complete>(result).Test;
            Assert.Equal((1, 1, 1), (test.PValue, test.ObservedProbability, test.OutcomeCount));
        }
    }

    [Fact]
    public void C47ConditionalIndependenceLeavesNineTables()
    {
        var problem = ConditionalProblem.Create(Model(Cube, "AC BC"));
        var law = Law(problem);
        Assert.Equal(9, law.Count);
        CheckLaw(law, Tables(Cube.Counts.ToArray(), _ => true, Margins(Cube, "AC BC")), Cube.Counts);
        // Each level of C has three tables, and the observed one has probability 6/10.
        Assert.Equal(0.36, law.Probabilities[law.ObservedIndex!.Value]);
        Assert.Equal(0.36, Test(problem, TableOrdering.Probability).ObservedProbability);
    }

    [Fact]
    public void C47JointIndependenceLeavesTwentyEightTables()
    {
        var law = Law(ConditionalProblem.Create(Model(Cube, "B AC")));
        Assert.Equal(28, law.Count);
        CheckLaw(law, Tables(Cube.Counts.ToArray(), _ => true, Margins(Cube, "B AC")), Cube.Counts);
        // Five of the ten observations are at the first level of B. In 2 × 3 × 3 × 2 of the 252 choices of five, the numbers from
        // the AC groups of 2, 3, 3 and 2 are 1, 1, 2 and 1.
        Assert.Equal(36.0 / 252, law.Probabilities[law.ObservedIndex!.Value], 1e-12);
    }

    [Fact]
    public void C47AnImpossibleCellStaysEmpty()
    {
        var support = CellMask.Create([true, true, true, false, true, true, true, true]);
        var table = CountTable.Create(Axes(2, 2, 2), [1, 2, 1, 0, 2, 1, 1, 2], support);
        foreach (var model in new[] { "AC BC", "B AC", "AB AC BC" })
        {
            var law = Law(ConditionalProblem.Create(Model(table, model)));
            var tables = Tables(table.Counts.ToArray(), cell => cell != 3, Margins(table, model));
            CheckLaw(law, tables, table.Counts);
            Assert.True(tables.Count < Tables(table.Counts.ToArray(), _ => true, Margins(table, model)).Count || model == "AB AC BC");
        }
    }

    [Fact]
    public void C47EquivalentConstraintsGiveTheSameLaw()
    {
        var expected = Law(ConditionalProblem.Create(Model(Cube, "B AC")));
        var (a, b, c) = (Cube.Axes[0], Cube.Axes[1], Cube.Axes[2]);

        // The same totals without the table, with one margin twice and one that follows from another.
        CountTable[] margins = [Cube.Project(b), Cube.Project(c, a), Cube.Project(a), Cube.Project(b)];
        Check(ConditionalProblem.Create(MarginProblem.Create([a, b, c], margins)));
        // As weights, with a sum of two totals, the double of one and a difference that is negative for some cells.
        long[] weights =
        [
            .. IntegerStatistics.FromMargin(Cube, a, c).Coefficients(0), .. IntegerStatistics.FromMargin(Cube, a, c).Coefficients(1),
            0, 0, 0, 0, 2, 0, 2, 0,
            1, 1, 1, 1, 1, 1, 1, 1,
            1, 1, -1, -1, 1, 1, -1, -1,
        ];
        Check(ConditionalProblem.Create(Cube, IntegerStatistics.Create(8, weights)));
        // A design that fixes A and C adds their totals, which the model already has.
        Check(ConditionalProblem.Create(Model(Cube, "B AC", SamplingPlan.FixedBy(a, c))));

        void Check(ConditionalProblem problem)
        {
            var law = Law(problem);
            Assert.Equal(expected.Count, law.Count);
            for (var i = 0; i < law.Count; i++)
                Assert.Equal(expected.Outcome(i).ToArray(), law.Outcome(i).ToArray());
            Assert.Equal(expected.Probabilities.ToArray(), law.Probabilities.ToArray());
            Assert.Equal(problem.Observed is null ? null : expected.ObservedIndex, law.ObservedIndex);
        }
    }

    [Fact]
    public void C47AnOffsetTiltsTheLaw()
    {
        // The offset multiplies the weight of a table by 3 for each count in the first cell and by 1/2 for each in the last.
        double[] offset = [Math.Log(3), 0, 0, 0, 0, 0, 0, -Math.Log(2)];
        var spec = Model(Cube, "B AC");
        var tilted = LogLinearSpec.Create(Cube, GeneratorSet.Maximal(Generator.Of(Cube.Axes[1]),
            Generator.Of(Cube.Axes[0], Cube.Axes[2])), SamplingPlan.Poisson, Offset.Fixed<double>(offset));
        var law = Law(ConditionalProblem.Create(tilted));
        var tables = Tables(Cube.Counts.ToArray(), _ => true, Margins(Cube, "B AC"));
        // Multiply by 2⁵, because the last cell has at most five counts.
        var weights = tables.ConvertAll(table =>
            Arrangements(table) * BigInteger.Pow(3, (int)table[0]) * BigInteger.Pow(2, 5 - (int)table[7]));
        var total = weights.Aggregate(BigInteger.Zero, (sum, weight) => sum + weight);
        Assert.Equal(28, law.Count);
        for (var i = 0; i < law.Count; i++)
            Assert.Equal(Ratio(weights[i], total), law.Probabilities[i], 1e-12);

        for (var i = 0; i < tables.Count; i++)
        {
            var problem = ConditionalProblem.Create(CountTable.Create([.. Cube.Axes], tables[i]),
                Combine(IntegerStatistics.FromMargin(Cube, Cube.Axes[1]), IntegerStatistics.FromMargin(Cube, Cube.Axes[0], Cube.Axes[2])),
                Offset.Fixed<double>(offset));
            var test = Test(problem, TableOrdering.Probability);
            var tail = weights.Where(weight => weight <= weights[i]).Aggregate(BigInteger.Zero, (sum, weight) => sum + weight);
            var ties = weights.Where(weight => weight == weights[i]).Aggregate(-weights[i], (sum, weight) => sum + weight);
            Assert.Equal(Ratio(tail, total), test.PValue, 1e-12);
            Assert.Equal(Ratio(weights[i], total), test.ObservedProbability, 1e-12);
            // Rounded logs cannot prove a tie.
            Assert.Equal(Ratio(ties, total), test.UnresolvedProbability, 1e-12);
        }

        // An offset for the levels of B multiplies every weight by the same number.
        double[] same = [.. Enumerable.Range(0, 8).Select(cell => cell / 2 % 2 == 0 ? 0.3 : -1.7)];
        var expected = Law(ConditionalProblem.Create(spec));
        var shifted = Law(ConditionalProblem.Create(Cube,
            Combine(IntegerStatistics.FromMargin(Cube, Cube.Axes[1]), IntegerStatistics.FromMargin(Cube, Cube.Axes[0], Cube.Axes[2])),
            Offset.Fixed<double>(same)));
        for (var i = 0; i < law.Count; i++)
            Assert.Equal(expected.Probabilities[i], shifted.Probabilities[i], 1e-12);
    }

    [Fact]
    public void AnOffsetOfZeroKeepsTheTestExact()
    {
        var spec = LogLinearSpec.Create(Cube, GeneratorSet.Maximal([.. Cube.Axes.Select(axis => Generator.Of(axis))]),
            SamplingPlan.Poisson, Offset.Fixed<double>(new double[8]));
        foreach (var ordering in Enum.GetValues<TableOrdering>())
            Assert.Equal(Test(ConditionalProblem.Create(Model(Cube, "A B C")), ordering), Test(ConditionalProblem.Create(spec), ordering));
    }

    [Fact]
    public void RandomTablesAgreeWithEveryWayToShareTheObservations()
    {
        var random = new Random(1057);
        (int[] Levels, string Model, int Total)[] shapes =
        [
            ([2, 2, 2], "AB AC BC", 14), ([2, 3], "A B", 12), ([3, 3], "A B", 9), ([2, 2, 2], "A B C", 10), ([2, 2, 2], "AB C", 10),
            ([2, 2, 2], "AB BC", 12), ([2, 3, 2], "AB AC BC", 7), ([2, 3, 2], "AC BC", 6), ([2, 2, 2], "A BC", 9), ([2, 2, 3], "ABC", 6),
        ];
        foreach (var (levels, model, total) in shapes)
        {
            for (var run = 0; run < 12; run++)
            {
                var size = levels.Aggregate(1, (product, count) => product * count);
                // From the second run on, some cells are impossible.
                var possible = Enumerable.Range(0, size).Select(_ => run == 0 || random.Next(8) > 0).ToArray();
                possible[random.Next(size)] = true;
                var open = Enumerable.Range(0, size).Where(cell => possible[cell]).ToArray();
                var counts = new long[size];
                for (var i = 0; i < total; i++)
                    counts[open[random.Next(open.Length)]]++;

                var table = CountTable.Create(Axes(levels), counts, CellMask.Create(possible));
                var problem = ConditionalProblem.Create(Model(table, model));
                var tables = Tables(counts, cell => possible[cell], Margins(table, model));
                CheckLaw(Law(problem), tables, counts);
                var observed = Arrangements(counts);
                var test = Test(problem, TableOrdering.Probability);
                Assert.Equal(Ratio(Sum(tables.Where(other => Arrangements(other) <= observed)), Sum(tables)), test.PValue, 1e-12);
            }
        }
    }

    [Fact]
    public void TheObservedStatisticsAreThoseOfTheFit()
    {
        var table = CountTable.Create(Axes(2, 3, 2), [4, 1, 0, 2, 3, 1, 1, 2, 2, 0, 1, 5]);
        foreach (var model in new[] { "A B C", "AB C", "AB BC", "AC BC" })
        {
            var spec = Model(table, model);
            var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec, new LogLinearOptions(), Token)).Fit;
            var problem = ConditionalProblem.Create(spec);
            LogLinearTests.Near(fit.Pearson, Test(problem, TableOrdering.Pearson).Statistic!.Value);
            LogLinearTests.Near(fit.Deviance, Test(problem, TableOrdering.Deviance).Statistic!.Value);
        }
    }

    [Fact]
    public void ATrendIsAFixedSumWithScoresAsWeights()
    {
        // Seven observations at the scores 0 to 4, with their total and the sum of their scores fixed.
        long[] counts = [2, 1, 0, 3, 1];
        var table = CountTable.Create(Axes(5), counts);
        var tables = Tables(counts, _ => true, other => other.Select((count, score) => count * score).Sum());
        CheckLaw(Law(ConditionalProblem.Create(table, IntegerStatistics.Create(5, [1, 1, 1, 1, 1, 0, 1, 2, 3, 4]))), tables, counts);
        // Scores from −2 to 2 fix the same sums, and so do scores in steps of 1/6 from 1/3.
        CheckLaw(Law(ConditionalProblem.Create(table, IntegerStatistics.Create(5, [1, 1, 1, 1, 1, -2, -1, 0, 1, 2]))), tables, counts);
        var ratios = IntegerStatistics.FromRatios(5, [1, 1, 1, 1, 1, 1, 1, 2, 5, 1], [1, 1, 1, 1, 1, 3, 2, 3, 6, 1]);
        CheckLaw(Law(ConditionalProblem.Create(table, ratios)), tables, counts);
    }

    [Fact]
    public void ACombinationOfSumsCanProveThatTheTablesAreFinite()
    {
        // Neither x − y = 1 nor −x + 2y = 2 limits x or y. Three times the first plus twice the second gives x + y = 7.
        var table = CountTable.Create(Axes(2), [4, 3]);
        var law = Law(ConditionalProblem.Create(table, IntegerStatistics.Create(2, [1, -1, -1, 2])));
        Assert.Equal([4, 3], law.Outcome(0).ToArray());
        Assert.Equal([1], law.Probabilities.ToArray());

        // The first cell has a limit of its own. The other two need it: y + z = 5 + x.
        table = CountTable.Create(Axes(3), [2, 4, 3]);
        law = Law(ConditionalProblem.Create(table, IntegerStatistics.Create(3, [1, 0, 0, -1, 1, 1])));
        CheckLaw(law, [.. Enumerable.Range(0, 8).Select(y => new long[] { 2, y, 7 - y })], [2, 4, 3]);
    }

    [Fact]
    public void ASlowSequenceOfLimitsStillEndsAtTheOnlyTable()
    {
        // Each pass over the two sums lowers a limit by about a thousandth of its distance from 5,000.
        var table = CountTable.Create(Axes(2), [5000, 5000]);
        var result = ExactConditional.Enumerate(ConditionalProblem.Create(table, IntegerStatistics.Create(2, [1000, -999, -999, 1000])),
            cancellationToken: Token);
        Assert.Equal([5000, 5000], Assert.IsType<EnumerationResult.Complete>(result).Distribution.Outcome(0).ToArray());
        Assert.Equal(1, result.TableCount);
        Assert.True(result.VisitedStates > 1);
    }

    [Fact]
    public void LargeCountsUseLogsAndAgreeWithTheHypergeometricTest()
    {
        foreach (var counts in new[] { new[] { 10_120, 9_880, 9_870, 10_130 }, [30_000, 40, 20, 9_000], [2_000_000_000, 7, 100_000_000, 3] })
        {
            var expected = FisherExact.Test(TwoWayTable.Analyze(counts, 2, 2), ExactTail.ProbabilityOrder);
            var table = CountTable.Create(Axes(2, 2), Array.ConvertAll(counts, count => (long)count));
            var problem = ConditionalProblem.Create(Model(table, "A B"));
            var test = Test(problem, TableOrdering.Probability);
            Assert.Equal(expected.PValue, test.PValue, 1e-9);
            Assert.Equal(expected.ObservedProbability, test.ObservedProbability, 1e-9);
            // The fitted counts are still fractions, so these orders leave nothing open.
            Assert.Equal(0, Test(problem, TableOrdering.Pearson).UnresolvedProbability);
            Assert.Equal(0, Test(problem, TableOrdering.Deviance).UnresolvedProbability);
        }
    }

    [Fact]
    public void HugeCountsStillHaveAnOrder()
    {
        // One observation is in the second row, and one in a hundred is in the second column. The first of the two tables is
        // the less likely one, and the more extreme one in every order.
        var table = CountTable.Create(Axes(2, 2), [990_000_000_000_000, 9_999_999_999_999, 0, 1]);
        var problem = ConditionalProblem.Create(Model(table, "A B"));
        foreach (var ordering in Enum.GetValues<TableOrdering>())
        {
            var test = Test(problem, ordering);
            Assert.Equal((0.01, 0, 2), (test.PValue, test.UnresolvedProbability, test.OutcomeCount));
        }

        // The other table is in the tail of both.
        problem = ConditionalProblem.Create(Model(CountTable.Create(Axes(2, 2), [989_999_999_999_999, 10_000_000_000_000, 1, 0]), "A B"));
        foreach (var ordering in Enum.GetValues<TableOrdering>())
            Assert.Equal((1, 0), (Test(problem, ordering).PValue, Test(problem, ordering).UnresolvedProbability));
    }

    [Fact]
    public void HugeCountsKeepTheirSmallDifferencesFromTheMeans()
    {
        // The means are N + 1/2 twice and 1/2 twice. The first two terms are below 1e-15.
        const long N = 1_000_000_000_000_000;
        var problem = ConditionalProblem.Create(Model(CountTable.Create(Axes(2, 2), [N + 1, N, 0, 1]), "A B"));
        Assert.Equal(2 * Math.Log(2), Test(problem, TableOrdering.Deviance).Statistic!.Value, 1e-14);
        Assert.Equal(1, Test(problem, TableOrdering.Pearson).Statistic!.Value, 1e-14);

        // Every mean is 2⁶⁰, and every count is d away from it. As doubles, these counts are up to 64 away from themselves. The
        // Pearson statistic is 4d²/2⁶⁰, and the deviance differs from it by a factor of about 1 + d²/2¹²¹.
        const long D = (1L << 30) + 1;
        const long M = 1L << 60;
        var spec = Model(CountTable.Create(Axes(2, 2), [M + D, M - D, M - D, M + D]), "A B");
        var search = new TableSearch(ConditionalProblem.Create(spec), new EnumerationBudget(), Token);
        foreach (var isPearson in new[] { true, false })
        {
            var statistic = TableStatistic.Create(spec, ModelGraph.Analyze(spec), isPearson, search, Token)!;
            Assert.Equal(4 + Math.ScaleB(1, -27) + Math.ScaleB(1, -58), statistic.Observed(), 1e-14);
        }
    }

    [Fact]
    public void EachPearsonComparisonOfHugeCountsIsExact()
    {
        // All the means are 2⁶⁰, so the order is that of the squared distances from it. The two distances here differ by one.
        const long D = 1L << 30;
        const long M = 1L << 60;
        var spec = Model(CountTable.Create(Axes(2, 2), [M + D, M - D, M - D, M + D]), "A B");
        var search = new TableSearch(ConditionalProblem.Create(spec), new EnumerationBudget(), Token);
        foreach (var isPearson in new[] { true, false })
        {
            var statistic = TableStatistic.Create(spec, ModelGraph.Analyze(spec), isPearson, search, Token)!;
            Assert.Equal(1, statistic.Compare([M + D + 1, M - D - 1, M - D - 1, M + D + 1]));
            Assert.Equal(-1, statistic.Compare([M + D - 1, M - D + 1, M - D + 1, M + D - 1]));
            Assert.Equal(0, statistic.Compare([M - D, M + D, M + D, M - D]));
            Assert.Equal(1, statistic.Compare([M - D - 1, M + D + 1, M + D + 1, M - D - 1]));
            Assert.Equal(-1, statistic.Compare([M - D + 1, M + D - 1, M + D - 1, M - D + 1]));
        }
    }

    private static IntegerStatistics Combine(params IntegerStatistics[] parts) => IntegerStatistics.Create(parts[0].CellCount,
        [.. parts.SelectMany(part => Enumerable.Range(0, part.Count).SelectMany(i => part.Coefficients(i).ToArray()))]);

    private static ConditionalDistribution Law(ConditionalProblem problem) =>
        Assert.IsType<EnumerationResult.Complete>(ExactConditional.Enumerate(problem, cancellationToken: Token)).Distribution;

    private static ConditionalTest Test(ConditionalProblem problem, TableOrdering ordering) =>
        Assert.IsType<ExactResult.Complete>(ExactConditional.Test(problem, ordering, cancellationToken: Token)).Test;

    private static void CheckLaw(ConditionalDistribution law, List<long[]> tables, ReadOnlySpan<long> observed)
    {
        Assert.Equal(tables.Count, law.Count);
        var total = Sum(tables);
        for (var i = 0; i < law.Count; i++)
        {
            Assert.Equal(tables[i], law.Outcome(i).ToArray());
            Assert.Equal(Ratio(Arrangements(tables[i]), total), law.Probabilities[i], 1e-12);
        }

        Assert.Equal(1, law.Probabilities.ToArray().Sum(), 1e-12);
        Assert.True(law.Outcome(law.ObservedIndex!.Value).SequenceEqual(observed));
    }

    private static BigInteger Sum(IEnumerable<long[]> tables) =>
        tables.Aggregate(BigInteger.Zero, (sum, table) => sum + Arrangements(table));

    private static double Ratio(BigInteger part, BigInteger total) => (double)part / (double)total;

    private static int Compare((BigInteger Numerator, BigInteger Denominator) left, (BigInteger Numerator, BigInteger Denominator) right) =>
        (left.Numerator * right.Denominator).CompareTo(right.Numerator * left.Denominator);
}
