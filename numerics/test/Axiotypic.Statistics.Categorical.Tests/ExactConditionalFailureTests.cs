// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.TableReference;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class ExactConditionalFailureTests
{
    private static readonly CountTable Cube = CountTable.Create(Axes(2, 2, 2), [1, 1, 1, 2, 2, 1, 1, 1]);
    private static readonly ConditionalProblem Problem = ConditionalProblem.Create(Model(Cube, "B AC"));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C47EveryStateLimitThatIsTooSmallGivesNoAnswer()
    {
        var complete = ExactConditional.Test(Problem, TableOrdering.Probability, cancellationToken: Token);
        Assert.IsType<ExactResult.Complete>(complete);
        // One state for the start, and at least one for each of the 28 tables.
        Assert.InRange(complete.VisitedStates, 29, 100);
        for (var limit = 1L; limit < complete.VisitedStates; limit++)
        {
            var budget = new EnumerationBudget { MaxStates = limit };
            var test = Assert.IsType<ExactResult.Failure>(ExactConditional.Test(Problem, TableOrdering.Pearson, budget, Token));
            Assert.Equal((EnumerationError.StateLimit, limit, limit + 1), (test.Error, test.Limit!.Value, test.Requested!.Value));
            Assert.Equal(limit, test.VisitedStates);
            Assert.InRange(test.TableCount, 0, 28);
            var law = Assert.IsType<EnumerationResult.Failure>(ExactConditional.Enumerate(Problem, budget, Token));
            Assert.Equal((test.Error, test.VisitedStates, test.TableCount), (law.Error, law.VisitedStates, law.TableCount));
        }

        var enough = new EnumerationBudget { MaxStates = complete.VisitedStates };
        Assert.IsType<ExactResult.Complete>(ExactConditional.Test(Problem, TableOrdering.Probability, enough, Token));
        Assert.IsType<EnumerationResult.Complete>(ExactConditional.Enumerate(Problem, enough, Token));
    }

    [Fact]
    public void TheDefaultStateLimitIsAMillion()
    {
        Assert.Equal(1_000_000, new EnumerationBudget().MaxStates);
        // There are 2,000,001 ways to share out two million observations between two cells.
        var table = CountTable.Create(Axes(2), [1_000_000, 1_000_000]);
        var problem = ConditionalProblem.Create(table, IntegerStatistics.Create(2, [1, 1]));
        var result = Assert.IsType<ExactResult.Failure>(ExactConditional.Test(problem, TableOrdering.Probability, cancellationToken: Token));
        Assert.Equal((EnumerationError.StateLimit, 1_000_000, 1_000_001), (result.Error, result.Limit!.Value, result.Requested!.Value));
        Assert.Equal((1_000_000, 999_999), (result.VisitedStates, result.TableCount));
    }

    [Fact]
    public void TheByteBudgetIsSeparateFromTheStateLimit()
    {
        var law = Smallest(budget => ExactConditional.Enumerate(Problem, budget, Token) is EnumerationResult.Failure failure
            ? (failure.Error, failure.Limit, failure.Requested, failure.VisitedStates) : null);
        var test = Smallest(budget => ExactConditional.Test(Problem, TableOrdering.Probability, budget, Token) is ExactResult.Failure failure
            ? (failure.Error, failure.Limit, failure.Requested, failure.VisitedStates) : null);
        // A list holds 28 tables of eight counts. A test holds none.
        Assert.True(law >= test + (28 * 8 * sizeof(long)));

        // Raise the budget to what the last search asked for, until the search has enough. Every step before that must fail.
        static long Smallest(Func<EnumerationBudget, (EnumerationError, long?, long?, long)?> run)
        {
            long bytes = 1, visited = 0;
            while (run(new EnumerationBudget { MaxWorkspaceBytes = bytes }) is var (error, limit, requested, states))
            {
                Assert.Equal((EnumerationError.WorkspaceLimit, bytes), (error, limit!.Value));
                Assert.True(requested > bytes);
                Assert.True(states >= visited);
                // One byte less than it asked for is still too little.
                Assert.NotNull(run(new EnumerationBudget { MaxWorkspaceBytes = requested.Value - 1 }));
                (bytes, visited) = (requested.Value, states);
            }

            return bytes;
        }
    }

    [Fact]
    public void AHugeRangeOfCountsFailsBeforeItIsStored()
    {
        // With an offset, each of the two cells would need a log for every count up to four billion.
        var table = CountTable.Create(Axes(2), [2_000_000_000, 2_000_000_000]);
        var problem = ConditionalProblem.Create(table, IntegerStatistics.Create(2, [1, 1]), Offset.Fixed<double>([0.1, 0]));
        var result = Assert.IsType<ExactResult.Failure>(ExactConditional.Test(problem, TableOrdering.Probability, cancellationToken: Token));
        Assert.Equal(EnumerationError.WorkspaceLimit, result.Error);
        Assert.Equal((1, 0), (result.VisitedStates, result.TableCount));
        Assert.True(result.Requested > 2 * 4_000_000_000L * 16);
    }

    [Fact]
    public void WholeNumbersForTiesCountTowardTheByteBudget()
    {
        // The second row has one observation. There is one table for each of the 100 columns, and its Pearson statistic is
        // N over the total of that column. The first two totals are equal. To prove the tie takes whole numbers with the digits
        // of all the other totals, which are different primes.
        const int Columns = 100;
        var totals = Primes(1 << 24).Take(Columns - 1).ToArray();
        totals = [totals[0], .. totals];
        long[] counts = [totals[0] - 1, .. totals[1..], 1, .. new long[Columns - 1]];
        var problem = ConditionalProblem.Create(Model(CountTable.Create(Axes(2, Columns), counts), "A B"));
        var test = Assert.IsType<ExactResult.Complete>(ExactConditional.Test(problem, TableOrdering.Pearson, cancellationToken: Token)).Test;
        Assert.Equal(2.0 * totals[0] / totals.Sum(), test.PValue, 1e-12);
        Assert.Equal((Columns, 0), (test.OutcomeCount, test.UnresolvedProbability));

        // The product of the primes has 24 binary digits for each of them, and there is a number like it for each cell. The
        // deviance needs none of this.
        var least = Smallest(TableOrdering.Deviance);
        Assert.InRange(Smallest(TableOrdering.Pearson) - least, 2 * Columns * (Columns - 1) * 3, 2 * Columns * ((Columns * 3) + 100));
        var result = Assert.IsType<ExactResult.Failure>(Run(TableOrdering.Pearson, least));
        Assert.Equal((EnumerationError.WorkspaceLimit, least), (result.Error, result.Limit!.Value));
        Assert.True(result.Requested > least);
        Assert.True(result.TableCount > 0);

        ExactResult Run(TableOrdering ordering, long bytes) =>
            ExactConditional.Test(problem, ordering, new EnumerationBudget { MaxWorkspaceBytes = bytes }, Token);

        long Smallest(TableOrdering ordering)
        {
            var (low, high) = (0L, EnumerationBudget.DefaultMaxWorkspaceBytes);
            while (high - low > 1)
            {
                var middle = (low + high) / 2;
                if (Run(ordering, middle) is ExactResult.Complete)
                    high = middle;
                else
                    low = middle;
            }

            return high;
        }

        static IEnumerable<long> Primes(long start)
        {
            for (var number = start + 1; ; number += 2)
            {
                var isPrime = true;
                for (var divisor = 3; isPrime && (long)divisor * divisor <= number; divisor += 2)
                    isPrime = number % divisor != 0;
                if (isPrime)
                    yield return number;
            }
        }
    }

    [Fact]
    public void FittedCountsCountTowardTheByteBudget()
    {
        var search = new TableSearch(Problem, new EnumerationBudget { MaxWorkspaceBytes = Problem.EstimateBytes() }, Token);
        Assert.Null(search.Error);
        Assert.Null(TableStatistic.Create(Problem.Spec!, ModelGraph.Analyze(Problem.Spec!), true, search, Token));
        Assert.Equal(EnumerationError.WorkspaceLimit, search.Error);
    }

    [Fact]
    public void CancellationStopsEveryStep()
    {
        // The totals leave one table, so the search has nothing to do after its start.
        var spec = Model(CountTable.Create(Axes(3), [4, 5, 6]), "A");
        var problem = ConditionalProblem.Create(spec);
        using var source = new CancellationTokenSource();
        var before = new TableSearch(problem, new EnumerationBudget(), source.Token);
        var after = new TableSearch(problem, new EnumerationBudget(), source.Token);
        Assert.True(before.Start() && after.Start() && after.MoveNext());
        source.Cancel();
        // Neither the only table nor the end of the search counts as an answer now.
        Throws(() => before.MoveNext());
        Throws(() => after.MoveNext());
        Throws(() => TableStatistic.Create(spec, ModelGraph.Analyze(spec), true, before, source.Token));

        // Counts with an offset need a table of logs.
        var pair = ConditionalProblem.Create(CountTable.Create(Axes(2), [3, 4]), IntegerStatistics.Create(2, [1, 1]),
            Offset.Fixed<double>([0.1, 0]));
        var weighed = new TableSearch(pair, new EnumerationBudget(), Token);
        Assert.True(weighed.Start());
        Throws(() => TableWeights.Create(pair, weighed, source.Token));
        Throws(() => LogSums.Compare([4, 1, 1], [2, 2, 2], source.Token));

        void Throws(Action step) => Assert.Equal(source.Token, Assert.Throws<OperationCanceledException>(step).CancellationToken);
    }

    [Fact]
    public void CancellationThrowsAndIsNoResult()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => ExactConditional.Enumerate(Problem, cancellationToken: source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Throws<OperationCanceledException>(() => ExactConditional.Test(Problem, TableOrdering.Deviance, cancellationToken: source.Token));

        // This search would take years, so only the token can end it.
        var table = CountTable.Create(Axes(6, 6), [.. Enumerable.Repeat(9L, 36)]);
        using var later = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        error = Assert.Throws<OperationCanceledException>(() => ExactConditional.Test(ConditionalProblem.Create(Model(table, "A B")),
            TableOrdering.Probability, new EnumerationBudget { MaxStates = long.MaxValue }, later.Token));
        Assert.Equal(later.Token, error.CancellationToken);
    }

    [Fact]
    public void C47MarginsWithoutATableHaveNoLaw()
    {
        var axes = Axes(2, 2);
        CountTable Row(params long[] counts) => CountTable.Create([axes[0]], counts);
        CountTable Column(params long[] counts) => CountTable.Create([axes[1]], counts);
        // The totals differ.
        Check(MarginProblem.Create(axes, [Row(2, 1), Column(2, 2)]));
        // The only cell of the first row is in a column with too small a total.
        Check(MarginProblem.Create(axes, [Row(2, 1), Column(1, 2)], CellMask.Create([true, false, true, true])));
        // No cell is possible, but the totals are positive.
        Check(MarginProblem.Create(axes, [Row(1, 0), Column(1, 0)], CellMask.Create([false, false, false, false])));

        void Check(MarginProblem margins)
        {
            var result = Assert.IsType<EnumerationResult.Failure>(ExactConditional.Enumerate(ConditionalProblem.Create(margins),
                cancellationToken: Token));
            Assert.Equal((EnumerationError.NoTable, null, null), (result.Error, result.Limit, result.Requested));
            Assert.Equal(0, result.TableCount);
        }
    }

    [Fact]
    public void MarginsThatOnlyFractionsSatisfyHaveNoTable()
    {
        // Every total counts none, two or four of these 16 cells, and is half of that number. The only solution has a half in
        // each cell. A separate script found the cells by elimination in fractions.
        int[] cells = [0, 1, 4, 5, 6, 8, 9, 11, 12, 14, 19, 20, 21, 22, 24, 26];
        var axes = Axes(3, 3, 3);
        var ones = CountTable.Create(axes, [.. Enumerable.Range(0, 27).Select(cell => cells.Contains(cell) ? 1L : 0)]);
        CountTable[] margins = [.. new[] { (0, 1), (0, 2), (1, 2) }.Select(pair => ones.Project(axes[pair.Item1], axes[pair.Item2]))
            .Select(margin => CountTable.Create([.. margin.Axes], [.. margin.Counts.ToArray().Select(total => total / 2)]))];
        var problem = MarginProblem.Create(axes, margins, CellMask.Create([.. ones.Counts.ToArray().Select(count => count > 0)]));
        Assert.Equal(2, Assert.IsType<SupportResult.Found>(SupportAnalysis.Find(problem)).WitnessScale);
        var result = Assert.IsType<EnumerationResult.Failure>(ExactConditional.Enumerate(ConditionalProblem.Create(problem),
            cancellationToken: Token));
        Assert.Equal(EnumerationError.NoTable, result.Error);
    }

    [Fact]
    public void SumsThatNarrowSlowlyGiveNoWrongTable()
    {
        // The second cell equals the third, and exceeds it by the first. So the first is zero. For any other count there, the
        // two sums push the limits of the others up by a few counts at a time, and the search stops waiting for the end. The
        // fourth cell takes the rest of the total.
        for (var total = 1; total <= 400; total++)
        {
            var table = CountTable.Create(Axes(4), [0, 0, 0, total]);
            foreach (var weights in new long[][] { [-1, 1, -1, 0, 0, 1, -1, 0, 1, 1, 1, 1], [0, 1, -1, 0, -1, 1, -1, 0, 1, 1, 1, 1] })
            {
                var result = ExactConditional.Enumerate(ConditionalProblem.Create(table, IntegerStatistics.Create(4, weights)),
                    cancellationToken: Token);
                var law = Assert.IsType<EnumerationResult.Complete>(result).Distribution;
                Assert.Equal((total / 2) + 1, law.Count);
                for (var i = 0; i < law.Count; i++)
                    Assert.Equal([0, i, i, total - (2 * i)], law.Outcome(i).ToArray());
            }
        }
    }

    [Fact]
    public void TheNumberOfTablesMustBeFinite()
    {
        // Adding one to both cells keeps their difference.
        var table = CountTable.Create(Axes(2), [3, 1]);
        Fail(EnumerationError.InfiniteSupport, table, [1, -1]);
        // The last cell is in no sum.
        Fail(EnumerationError.InfiniteSupport, CountTable.Create(Axes(3), [3, 1, 2]), [1, 1, 0]);
        // The first sum limits two cells. The other two can still grow together.
        Fail(EnumerationError.InfiniteSupport, CountTable.Create(Axes(4), [3, 1, 2, 2]), [1, 1, 0, 0, 0, -1, 1, -1]);
        // The proof takes at most 256 cells that have no limit from a single sum.
        long[] signs = [.. Enumerable.Range(0, 257).Select(cell => cell % 2 == 0 ? 1L : -1)];
        Fail(EnumerationError.UnprovenSupport, CountTable.Create(Axes(257), new long[257]), signs);
        Fail(EnumerationError.InfiniteSupport, CountTable.Create(Axes(256), new long[256]), signs[1..]);
        // It also takes at most 128 independent sums. Here each cell equals the next, so all can grow together.
        Fail(EnumerationError.InfiniteSupport, CountTable.Create(Axes(129), new long[129]), Differences(129));
        Fail(EnumerationError.UnprovenSupport, CountTable.Create(Axes(130), new long[130]), Differences(130));

        static long[] Differences(int cells) => [.. Enumerable.Range(0, (cells - 1) * cells)
            .Select(i => ((i % cells) - (i / cells)) switch { 0 => 1L, 1 => -1, _ => 0 })];

        static void Fail(EnumerationError error, CountTable table, long[] weights)
        {
            var problem = ConditionalProblem.Create(table, IntegerStatistics.Create(table.Counts.Length, weights));
            var test = Assert.IsType<ExactResult.Failure>(ExactConditional.Test(problem, TableOrdering.Probability, cancellationToken: Token));
            Assert.Equal((error, null, null, 1, 0), (test.Error, test.Limit, test.Requested, test.VisitedStates, test.TableCount));
            Assert.Equal(error, Assert.IsType<EnumerationResult.Failure>(ExactConditional.Enumerate(problem, cancellationToken: Token)).Error);
        }
    }

    [Fact]
    public void SumsBeyondInt64Throw()
    {
        var table = CountTable.Create(Axes(2), [long.MaxValue / 2, long.MaxValue / 2]);
        var problem = ConditionalProblem.Create(table, IntegerStatistics.Create(2, [1, 1]));
        Assert.Throws<OverflowException>(() => ExactConditional.Enumerate(problem, cancellationToken: Token));
        problem = ConditionalProblem.Create(table, IntegerStatistics.Create(2, [2, 2]));
        Assert.Throws<OverflowException>(() => ExactConditional.Enumerate(problem, cancellationToken: Token));
    }

    [Theory]
    [InlineData(1e12)]
    [InlineData(1e308)]
    public void AnOffsetTooLargeForAccurateWeightsThrows(double offset)
    {
        var table = CountTable.Create(Axes(2), [1, 1]);
        var problem = ConditionalProblem.Create(table, IntegerStatistics.Create(2, [1, 1]), Offset.Fixed<double>([offset, -offset]));
        Assert.Throws<OverflowException>(() => ExactConditional.Enumerate(problem, cancellationToken: Token));
        Assert.Throws<OverflowException>(() => ExactConditional.Test(problem, TableOrdering.Probability, cancellationToken: Token));
    }

    [Fact]
    public void AnOrderThatNeedsFittedCountsRefusesProblemsWithoutThem()
    {
        var offset = Offset.Fixed<double>([1, 0, 0, 0, 0, 0, 0, 0]);
        var support = CellMask.Create([true, true, true, true, true, true, true, false]);
        var bounded = CountTable.Create(Axes(2, 2, 2), [1, 1, 1, 2, 2, 1, 1, 0], support);
        ConditionalProblem[] refused =
        [
            ConditionalProblem.Create(Model(Cube, "AB AC BC")),
            ConditionalProblem.Create(Model(bounded, "A B C")),
            ConditionalProblem.Create(LogLinearSpec.Create(Cube, GeneratorSet.Maximal([.. Cube.Axes.Select(axis => Generator.Of(axis))]),
                SamplingPlan.Poisson, offset)),
            ConditionalProblem.Create(Cube, IntegerStatistics.FromMargin(Cube, Cube.Axes[0])),
        ];
        foreach (var problem in refused)
        {
            Assert.Throws<ArgumentException>("problem", () => ExactConditional.Test(problem, TableOrdering.Pearson, cancellationToken: Token));
            Assert.Throws<ArgumentException>("problem", () => ExactConditional.Test(problem, TableOrdering.Deviance, cancellationToken: Token));
            Assert.IsType<ExactResult.Complete>(ExactConditional.Test(problem, TableOrdering.Probability, cancellationToken: Token));
        }
    }

    [Fact]
    public void ATestNeedsAnObservedTable()
    {
        var problem = ConditionalProblem.Create(MarginProblem.Create([.. Cube.Axes], [Cube.Project(Cube.Axes[0], Cube.Axes[1], Cube.Axes[2])]));
        Assert.Null(problem.Observed);
        Assert.Throws<ArgumentException>("problem", () => ExactConditional.Test(problem, TableOrdering.Probability, cancellationToken: Token));
        Assert.IsType<EnumerationResult.Complete>(ExactConditional.Enumerate(problem, cancellationToken: Token));
    }

    [Fact]
    public void InvalidArgumentsThrow()
    {
        var statistics = IntegerStatistics.FromMargin(Cube, Cube.Axes[0]);
        Assert.Throws<ArgumentNullException>("spec", () => ConditionalProblem.Create((LogLinearSpec)null!));
        Assert.Throws<ArgumentNullException>("margins", () => ConditionalProblem.Create((MarginProblem)null!));
        Assert.Throws<ArgumentNullException>("table", () => ConditionalProblem.Create(null!, statistics));
        Assert.Throws<ArgumentNullException>("statistics", () => ConditionalProblem.Create(Cube, null!));
        Assert.Throws<ArgumentException>("statistics", () => ConditionalProblem.Create(Cube, IntegerStatistics.Create(4, [1, 1, 1, 1])));
        Assert.Throws<ArgumentOutOfRangeException>("offset", () => ConditionalProblem.Create(Cube, statistics, Offset.Fixed<double>([1])));
        Assert.Throws<ArgumentException>("offset",
            () => ConditionalProblem.Create(Cube, statistics, Offset.Fixed<double>([0, 0, 0, double.NaN, 0, 0, 0, 0])));
        Assert.Throws<ArgumentNullException>("problem", () => ExactConditional.Enumerate(null!, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("problem", () => ExactConditional.Test(null!, TableOrdering.Probability, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("ordering", () => ExactConditional.Test(Problem, (TableOrdering)3, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("ordering", () => ExactConditional.Test(Problem, (TableOrdering)(-1), cancellationToken: Token));
        foreach (var budget in new[] { new EnumerationBudget { MaxStates = 0 }, new EnumerationBudget { MaxWorkspaceBytes = 0 } })
            Assert.Throws<ArgumentOutOfRangeException>(() => ExactConditional.Enumerate(Problem, budget, Token));
        var law = Assert.IsType<EnumerationResult.Complete>(ExactConditional.Enumerate(Problem, cancellationToken: Token)).Distribution;
        Assert.Throws<ArgumentOutOfRangeException>("index", () => law.Outcome(-1).Length);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => law.Outcome(28).Length);
    }
}
