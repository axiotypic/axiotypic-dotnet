// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class PairedComparisonTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C30AllTwentyOnePairsGiveTheSameOddsAndConditionalLikelihoodInBothFits()
    {
        var items = TableAxis.Create<string>("winner", ["A", "B", "C", "D", "E", "F", "G"]);
        // Moving two wins around A > B > C > A preserves every pair total and every item's wins.
        PairedComparison[] pairs =
        [
            new(0, 1, 4, 2), new(0, 2, 0, 8), new(0, 3, 2, 8), new(0, 4, 2, 10), new(0, 5, 2, 12), new(0, 6, 2, 14),
            new(1, 2, 6, 4), new(1, 3, 4, 8), new(1, 4, 4, 10), new(1, 5, 4, 12), new(1, 6, 4, 14),
            new(2, 3, 6, 8), new(2, 4, 6, 10), new(2, 5, 6, 12), new(2, 6, 6, 14),
            new(3, 4, 8, 10), new(3, 5, 8, 12), new(3, 6, 8, 14),
            new(4, 5, 10, 12), new(4, 6, 10, 14), new(5, 6, 12, 14)
        ];
        var fit = PairedComparison.BradleyTerry(items, pairs, cancellationToken: Token).GetFitOrThrow();
        var spec = SplitCategories.PairWinner(items, pairs);
        var table = spec.Table;
        Assert.Same(items, table.Axes[1]);
        Assert.Same(table.Axes[0], Assert.Single(spec.Sample.FixedAxes));
        Assert.Equal((21, 147, 42), (table.Axes[0].LevelCount, table.Counts.Length, spec.Sample.ActiveCells.Length));
        var other = Regular(LogLinear.Fit(spec, new LogLinearOptions(), Token));
        Assert.Equal((6, 15), (fit.Rank, fit.DegreesOfFreedom));
        Assert.Equal((27, 6, 15), (other.Rank, other.ParameterCount, other.DegreesOfFreedom));
        Near(-34.801597315610685, fit.LogLikelihood);
        Near(8.99736231390093, fit.Deviance);
        Near(fit.LogLikelihood, other.LogLikelihood);
        Near(fit.Deviance, other.Deviance);

        for (var item = 1; item < 7; item++)
        {
            Near(Math.Log(item + 1), fit.Coefficients[item - 1]);
            Near(fit.Coefficients[item - 1], other.Poisson.Coefficients[20 + item]);
        }

        for (var row = 0; row < pairs.Length; row++)
        {
            var pair = pairs[row];
            var i = pair.First;
            var j = pair.Second;
            Assert.Equal((i, j), table.Axes[0].Levels<(int, int)>().Keys[row]);
            Assert.Equal(2 * (i + j + 2), spec.Sample.FixedTotals[row]);
            for (var item = 0; item < 7; item++)
            {
                var cell = row * 7 + item;
                Assert.Equal(item == i || item == j, table.Support[cell]);
                Assert.Equal(item == i ? pair.FirstWins : item == j ? pair.SecondWins : 0, table.Counts[cell]);
                Near(item == i || item == j ? 2 * (item + 1) : 0, other.FittedCounts[cell]);
                if (item > 0)
                    Assert.Equal(item == i ? 1 : item == j ? -1 : 0, fit.Specification.Design[row, item - 1]);
            }

            var p = fit.FittedValues[row];
            Near((i + 1.0) / (j + 1), p / (1 - p));
            Near(p, other.FittedCounts[row * 7 + i] / spec.Sample.FixedTotals[row]);
        }
    }

    [Fact]
    public void ChangingTheReferenceOrCenteringScoresPreservesTheOdds()
    {
        var items = TableAxis.Create<string>("winner", ["A", "B", "C"]);
        PairedComparison[] pairs = [new(2, 0, 4, 1), new(1, 2, 2, 4), new(0, 1, 1, 2)];
        var middle = PairedComparison.BradleyTerry(items, pairs, Coding.Treatment("B"), Token).GetFitOrThrow();
        var sum = PairedComparison.BradleyTerry(items, pairs, Coding.Sum(), Token).GetFitOrThrow();
        Near(-Math.Log(2), middle.Coefficients[0]);
        Near(Math.Log(2), middle.Coefficients[1]);
        Near(-Math.Log(2), sum.Coefficients[0]);
        Near(0, sum.Coefficients[1]);
        Assert.Equal([-2.0, -1], sum.Specification.Design.RowSpan(0).ToArray());
        Near(0.8, sum.FittedValues[0]);
        for (var i = 0; i < pairs.Length; i++)
            Near(middle.FittedValues[i], sum.FittedValues[i]);
        Near(middle.LogLikelihood, sum.LogLikelihood);
    }

    [Fact]
    public void ReversingTheOrderKeepsTheWinnerButSwappingOnlyTheWinsReversesTheOdds()
    {
        var items = TableAxis.Create<string>("pair", ["red", "blue"]);
        PairedComparison[] forward = [new(0, 1, 3, 1)];
        PairedComparison[] reverse = [new(1, 0, 1, 3)];
        PairedComparison[] swapped = [new(0, 1, 1, 3)];
        var fit = PairedComparison.BradleyTerry(items, forward, cancellationToken: Token).GetFitOrThrow();
        var reversed = PairedComparison.BradleyTerry(items, reverse, cancellationToken: Token).GetFitOrThrow();
        var wrong = PairedComparison.BradleyTerry(items, swapped, cancellationToken: Token).GetFitOrThrow();
        Near(-Math.Log(3), fit.Coefficients[0]);
        Near(fit.Coefficients[0], reversed.Coefficients[0]);
        Near(Math.Log(3), wrong.Coefficients[0]);
        Near(0.75, fit.FittedValues[0]);
        Near(0.25, reversed.FittedValues[0]);
        Assert.Equal([3L, 1], SplitCategories.PairWinner(items, reverse).Table.Counts.ToArray());
        Assert.Equal([1L, 3], SplitCategories.PairWinner(items, swapped).Table.Counts.ToArray());
    }

    [Fact]
    public void AOneWayCycleHasAFiniteFitEvenWithoutAnyReturnMatch()
    {
        var items = TableAxis.Create<int>("winner", [10, 20, 30, 40]);
        PairedComparison[] pairs = [new(0, 1, 3, 0), new(0, 2, 0, 0), new(1, 2, 3, 0), new(2, 3, 3, 0), new(3, 0, 3, 0)];
        var fit = PairedComparison.BradleyTerry(items, pairs, cancellationToken: Token).GetFitOrThrow();
        Assert.Equal((4, 3, 1), (fit.ObservationCount, fit.Rank, fit.DegreesOfFreedom));
        foreach (var value in fit.FittedValues)
            Near(0.5, value);
        var spec = SplitCategories.PairWinner(items, pairs);
        Assert.True(spec.Sample.IsEmptyStratum(1));
        Assert.Equal(8, spec.Sample.ActiveCells.Length);
        Near(fit.LogLikelihood, Regular(LogLinear.Fit(spec)).LogLikelihood);
    }

    [Fact]
    public void UnplayedPairsUseNoRowsInTheDenseFit()
    {
        var items = TableAxis.Create("winner", Enumerable.Range(0, 180).ToArray());
        var played = Enumerable.Range(1, 179).Select(j => new PairedComparison(0, j, 1, 1)).ToArray();
        // Interleave 15,931 unplayed pairs with the 179 comparisons against item zero.
        var all = (from j in Enumerable.Range(1, 179)
                   from i in Enumerable.Range(0, j)
                   select i == 0 ? played[j - 1] : new PairedComparison(i, j, 0, 0)).ToArray();
        var sparse = PairedComparison.BradleyTerry(items, played, cancellationToken: Token).GetFitOrThrow();
        var fit = PairedComparison.BradleyTerry(items, all, cancellationToken: Token).GetFitOrThrow();
        Assert.Equal((179, 179), (fit.ObservationCount, fit.Rank));
        Near(sparse.LogLikelihood, fit.LogLikelihood);
        for (var row = 0; row < played.Length; row++)
        {
            Assert.Equal(-1, fit.Specification.Design[row, row]);
            Near(0.5, fit.FittedValues[row]);
            Near(sparse.FittedValues[row], fit.FittedValues[row]);
        }
    }

    [Fact]
    public void AnEmptyPairCannotConnectTwoGroupsAndAOneWayBridgeSeparatesThem()
    {
        var items = TableAxis.Create<int>("winner", [1, 2, 3, 4]);
        PairedComparison[] pairs = [new(0, 1, 3, 2), new(2, 3, 1, 2), new(1, 2, 0, 0)];
        Assert.IsType<RankDeficient>(Fit());
        // Every item wins and loses. Only one group ever beats the other.
        pairs[2] = new(1, 2, 2, 0);
        Assert.Equal(new Separated(0), Fit());
        var spec = SplitCategories.PairWinner(items, pairs);
        var extend = new LogLinearOptions { BoundaryHandling = BoundaryHandling.Extend };
        var boundary = BoundaryFitTests.Extended(LogLinear.Fit(spec, extend, Token));
        Assert.Equal([10], boundary.Support.ForcedZeros.ToArray());
        pairs[2] = new(1, 2, 0, 2);
        Assert.Equal(new Separated(0), Fit());
        pairs[2] = new(1, 2, 1, 1);
        Assert.IsType<BinomialFit>(Fit());

        object? Fit() => PairedComparison.BradleyTerry(items, pairs, cancellationToken: Token).Value;
    }

    [Fact]
    public void BothRepresentationsRejectTiesAndInvalidPairs()
    {
        var items = TableAxis.Create<int>("winner", [1, 2, 3]);
        PairedComparison[] tied = [new(1, 0, 2, 4, Ties: 1)];
        Assert.Throws<NotSupportedException>(() => PairedComparison.BradleyTerry(items, tied, cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() => SplitCategories.PairWinner(items, tied));
        Invalid([]);
        Invalid([new(0, 0, 1, 2)]);
        Invalid([new(-1, 0, 1, 2)]);
        Invalid([new(0, 3, 1, 2)]);
        Invalid([new(1, 0, 1, -1)]);
        Invalid([new(1, 0, 1, 2, -1)]);
        Invalid([new(1, 0, int.MaxValue, 1)]);
        Invalid([new(1, 0, 1, 2), new(0, 1, 1, 2)]);
        Invalid([new(1, 0, 0, 0), new(0, 1, 1, 2)]);

        void Invalid(PairedComparison[] pairs)
        {
            Assert.Throws<ArgumentException>(nameof(pairs), () =>
                PairedComparison.BradleyTerry(items, pairs, cancellationToken: Token));
            Assert.Throws<ArgumentException>(nameof(pairs), () => SplitCategories.PairWinner(items, pairs));
        }
    }

    [Fact]
    public void CodingSizeAndCancellationAreCheckedBeforeFitting()
    {
        var items = TableAxis.Create<int>("winner", [10, 20, 30]);
        PairedComparison[] pairs = [new(0, 1, 1, 1), new(1, 2, 1, 1)];
        Assert.Throws<ArgumentException>("coding", () => PairedComparison.BradleyTerry(items, pairs, Coding.Treatment(1), Token));
        Assert.Throws<ArgumentException>("coding", () => PairedComparison.BradleyTerry(items, pairs, Coding.Indicators(), Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxCells", () => SplitCategories.PairWinner(items, pairs, maxCells: 5));
        Assert.Throws<ArgumentOutOfRangeException>("maxColumns", () => SplitCategories.PairWinner(items, pairs, maxColumns: 3));
        Assert.Throws<OperationCanceledException>(() =>
            PairedComparison.BradleyTerry(items, pairs, cancellationToken: new CancellationToken(true)));
    }

    [Fact]
    public void ALongChainExceedsTheDenseFitBudget()
    {
        var items = TableAxis.Create("winner", Enumerable.Range(0, 2001).ToArray());
        var chain = Enumerable.Range(0, 2000).Select(i => new PairedComparison(i, i + 1, 1, 1)).ToArray();
        Assert.Throws<ArgumentException>("pairs", () => PairedComparison.BradleyTerry(items, chain, cancellationToken: Token));
    }
}
