// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class IntegerSimplexTests
{
    private static readonly SupportOptions Options = new();
    private static readonly long[][] Pairs = FeasibilityReference.Columns([2, 2, 2], [0, 1], [0, 2], [1, 2]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1, 32)]
    [InlineData(2, 5)]
    public void ArbitraryTotalsAgreeWithEveryCornerOfTheSolutions(int seed, int largest)
    {
        // Totals of a table with some negative numbers. The margins agree with each other but can still have no solution.
        var random = new Philox(seed);
        int solved = 0, impossible = 0, hidden = 0;
        while (solved + impossible < 400)
        {
            var counts = Enumerable.Range(0, 8).Select(_ => random.NextInt64(-largest / 3, largest)).ToArray();
            var targets = FeasibilityReference.Totals(Pairs, counts);
            if (targets.Any(value => value < 0))
                continue;

            var expected = FeasibilityReference.Solve(Pairs, targets);
            Assert.Equal(expected, Check(FeasibilityReference.Problem(Pairs, targets)));
            solved += expected is null ? 0 : 1;
            impossible += expected is null ? 1 : 0;
            hidden += expected is not null and not 255 && targets.All(value => value > 0) ? 1 : 0;
        }

        Assert.True(solved > 100, $"Seed {seed} gave {solved} problems with a solution.");
        Assert.True(impossible > 10, $"Seed {seed} gave {impossible} contradictions.");
        Assert.True(hidden > 0, $"Seed {seed} gave no forced zero behind positive totals.");
    }

    [Fact]
    public void ScaledRepeatedAndReorderedEquationsGiveTheSameCells()
    {
        long[] corners = [0, 1, 1, 1, 1, 1, 1, 0], raised = [0, 1, 1, 1, 1, 1, 1, 1];
        long[] factors = [7, 1, 1_000_000, 3, -2, 5, 1, 12, 1, 4, 9, -1];
        foreach (var (counts, expected) in new[] { (corners, 0b0111_1110), (raised, 0b1111_1111) })
        {
            var scaled = Array.ConvertAll(Pairs, column => column.Select((value, row) => factors[row] * value)
                .Concat(column).Append(column[0] + (2 * column[5])).Reverse().ToArray());
            Assert.Equal(expected, Check(FeasibilityReference.Problem(scaled, FeasibilityReference.Totals(scaled, counts))));
        }
    }

    [Fact]
    public void ACellThatNothingLimitsIsPositive()
    {
        // The first two cells are equal, so both can grow without end. The third plus the fourth is zero.
        long[][] columns = [[1, 0], [-1, 0], [0, 1], [0, 1]];
        Assert.Equal(0b0011, Check(FeasibilityReference.Problem(columns, [0, 0])));
        // The difference of the first two is now three. Only the first is positive at the first solution found.
        Assert.Equal(0b1111, Check(FeasibilityReference.Problem(columns, [3, 2])));
    }

    [Fact]
    public void ProblemsWithoutCellsOrEquationsHaveAnswers()
    {
        Assert.Equal(0, Check(new FeasibilityProblem([], [])));
        Assert.Equal(0, Check(new FeasibilityProblem([], [0, 0])));
        Assert.Null(Check(new FeasibilityProblem([], [0, 4])));
        Assert.Null(Check(new FeasibilityProblem([[(0, 1)]], [-1])));
        Assert.Equal(1, Check(new FeasibilityProblem([[]], [])));
    }

    [Fact]
    public void BothNumberTypesTakeTheSameSteps()
    {
        var random = new Philox(3);
        var columns = FeasibilityReference.Columns([3, 3, 3], [0, 1], [0, 2], [1, 2]);
        for (var i = 0; i < 40; i++)
        {
            var counts = Enumerable.Range(0, 27).Select(_ => Math.Max(0, random.NextInt64(-3, 4))).ToArray();
            var problem = FeasibilityReference.Problem(columns, FeasibilityReference.Totals(columns, counts));
            int narrow = 0, wide = 0;
            var expected = IntegerSimplex.Solve<BigInteger>(problem, Options, ref wide, Token);
            var actual = IntegerSimplex.Solve<long>(problem, Options, ref narrow, Token);
            Assert.Equal(wide, narrow);
            Assert.Equal(expected.Witness, actual.Witness);
            Assert.Equal(expected.Scale, actual.Scale);
            Assert.Equal(expected.Weights, actual.Weights);
        }
    }

    [Fact]
    public void SixtyFourBitsGiveTheExactAnswerOrStop()
    {
        // Weighted totals make the multiplier larger than one, so each product can be too large in a different step.
        var random = new Philox(4);
        int exact = 0, stopped = 0;
        for (var i = 0; i < 3000; i++)
        {
            var columns = Array.ConvertAll(Pairs, column =>
                new[] { random.NextInt64(0, 5), random.NextInt64(0, 5) }.Concat(column).ToArray());
            // Some numbers are negative, so that some of the totals contradict each other. Then fill the range, or a part of it.
            var totals = FeasibilityReference.Totals(columns, Array.ConvertAll(Pairs, _ => random.NextInt64(-2, 12)));
            var factor = Math.Max(1, (long.MaxValue / Math.Max(1, totals.Max(Math.Abs))) >> (i % 3 == 0 ? i % 50 : i % 3));
            var problem = FeasibilityReference.Problem(columns, Array.ConvertAll(totals, total => total * factor));
            int narrow = 0, wide = 0;
            var expected = IntegerSimplex.Solve<BigInteger>(problem, Options, ref wide, Token);
            FeasibilityAnswer actual;
            try
            {
                actual = IntegerSimplex.Solve<long>(problem, Options, ref narrow, Token);
            }
            catch (OverflowException)
            {
                stopped++;
                continue;
            }

            exact++;
            Assert.Equal(wide, narrow);
            Assert.Equal(expected.Witness, actual.Witness);
            Assert.Equal(expected.Scale, actual.Scale);
            Assert.Equal(expected.Weights, actual.Weights);
        }

        Assert.True(exact > 500, $"Only {exact} problems fit in 64 bits.");
        Assert.True(stopped > 100, $"Only {stopped} problems did not fit in 64 bits.");
    }

    [Fact]
    public void TotalsNearTheEndOfTheRangeContinueWithLongerNumbers()
    {
        const long large = long.MaxValue / 8;
        long[] counts = [0, large, large - 1, large, large, large - 2, large, 0];
        // Two weighted sums of the totals make the coefficients larger than one.
        var columns = Array.ConvertAll(Pairs, column => new[] { column[0] + (2 * column[7]), (3 * column[0]) + column[7] }
            .Concat(column).ToArray());
        var problem = FeasibilityReference.Problem(columns, FeasibilityReference.Totals(columns, counts));
        var pivots = 0;
        Assert.Throws<OverflowException>(() => IntegerSimplex.Solve<long>(problem, Options, ref pivots, Token));
        Assert.Equal(0b0111_1110, Check(problem));
        // The restart does not reset the count.
        var restarted = new IntegerSimplex().Solve(problem, Options, Token).Pivots;
        var wide = 0;
        IntegerSimplex.Solve<BigInteger>(problem, Options, ref wide, Token);
        Assert.Equal(pivots + wide, restarted);
        Assert.True(pivots > 0);
    }

    [Fact]
    public void TheSearchStopsAtTheLimitAndNotBefore()
    {
        // A 3 by 3 by 3 table with eight zero cells, six of them forced. The pair totals give 19 independent equations,
        // so a search that needs more than 20 pivots has work left after it selects them.
        var columns = FeasibilityReference.Columns([3, 3, 3], [0, 1], [0, 2], [1, 2]);
        long[] counts = [4, 4, 4, 3, 0, 1, 4, 3, 0, 2, 2, 1, 4, 3, 2, 0, 1, 0, 0, 0, 1, 0, 0, 2, 3, 2, 3];
        var problem = FeasibilityReference.Problem(columns, FeasibilityReference.Totals(columns, counts));
        var solver = new IntegerSimplex();
        var needed = solver.Solve(problem, Options, Token).Pivots;
        Assert.True(needed > 20);
        for (var limit = 1; limit < needed; limit++)
        {
            var stopped = solver.Solve(problem, Options with { MaxPivots = limit }, Token);
            Assert.Equal(SupportError.PivotLimit, stopped.Stopped);
            Assert.Equal(limit, stopped.Pivots);
            Assert.Null(stopped.Weights);
            if (stopped.Witness is not null)
                Assert.True(FeasibilityProof.IsWitness(problem, stopped.Witness, stopped.Scale));
        }

        Assert.Null(solver.Solve(problem, Options with { MaxPivots = needed }, Token).Stopped);

        Assert.Null(solver.Solve(problem, Options with { MaxConstraints = 19 }, Token).Stopped);
        var narrow = solver.Solve(problem, Options with { MaxConstraints = 18 }, Token);
        Assert.Equal(SupportError.ConstraintLimit, narrow.Stopped);
        Assert.Null(narrow.Weights);
        Assert.Equal(18, narrow.Pivots);
    }

    // Get the cells of the witness as bits, or null for a contradiction, after checking the proof.
    private static int? Check(FeasibilityProblem problem)
    {
        var answer = new IntegerSimplex().Solve(problem, Options, Token);
        Assert.Null(answer.Stopped);
        Assert.NotNull(answer.Weights);
        if (answer.Witness is null)
        {
            Assert.Equal(-1, FeasibilityProof.Sign(problem, answer.Weights));
            return null;
        }

        Assert.True(FeasibilityProof.IsWitness(problem, answer.Witness, answer.Scale));
        Assert.Equal(0, FeasibilityProof.Sign(problem, answer.Weights));
        var sums = FeasibilityProof.CellSums(problem, answer.Weights);
        var cells = 0;
        for (var cell = 0; cell < problem.CellCount; cell++)
        {
            Assert.NotEqual(sums[cell].IsZero, answer.Witness[cell].IsZero);
            cells |= answer.Witness[cell].IsZero ? 0 : 1 << cell;
        }

        return cells;
    }
}
