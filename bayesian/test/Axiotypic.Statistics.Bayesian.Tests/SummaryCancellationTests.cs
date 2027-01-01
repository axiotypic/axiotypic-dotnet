// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Statistics.Bayesian.SummaryPhase;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SummaryCancellationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheOriginalDefaultAndLevelCallsAgreeWithTheTokenOverloads()
    {
        var draws = Prior();
        var variable = draws["x"];
        Func<SummaryTable> all = draws.Summary;
        Func<SummaryTable> first = variable.Summaries;
        Func<double, SummaryTable> allAt = draws.Summary;
        Func<double, SummaryTable> firstAt = variable.Summaries;
        Assert.Equal<ElementSummary>(all(), draws.Summary(Token));
        Assert.Equal<ElementSummary>(first(), variable.Summaries(Token));
        Assert.Equal<ElementSummary>(allAt(0.7), draws.Summary(0.7, Token));
        Assert.Equal<ElementSummary>(firstAt(0.7), variable.Summaries(0.7, Token));
        Func<SummaryTable> selected = draws.Quantities.Summary;
        Func<double, SummaryTable> selectedAt = draws.Quantities.Summary;
        Assert.Equal<ElementSummary>(selected(), draws.Quantities.Summary(Token));
        Assert.Equal<ElementSummary>(selectedAt(0.7), draws.Quantities.Summary(level: 0.7, cancellationToken: Token));
        Assert.Equal(First(variable), variable.Summary(0, 0.9, Token));
        Assert.Equal(AtLevel(variable), variable.Summary(element: 0, level: 0.7, cancellationToken: Token));
        Assert.Equal(Second(variable), variable.Summary(1, 0.9, Token));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => InvalidLevel(variable));
    }

    // These calls must still bind to the overload with optional element and level.
    private static ElementSummary First(VariableDraws variable) => variable.Summary(default);
    private static ElementSummary AtLevel(VariableDraws variable) => variable.Summary(level: 0.7);
    private static ElementSummary Second(VariableDraws variable) => variable.Summary(1);
    private static ElementSummary InvalidLevel(VariableDraws variable) => variable.Summary(1, default);

    [Fact]
    public void PreCancellationStopsSummariesBeforeSetup()
    {
        var draws = Prior();
        var variable = draws["x"];
        var options = new SummaryOptions();
        var canceled = new CancellationToken(canceled: true);
        Check(() => draws.Summary(canceled));
        Check(() => draws.Summary(level: 0.8, cancellationToken: canceled));
        Check(() => draws.Summary(options: options, cancellationToken: canceled));
        Check(() => variable.Summaries(canceled));
        Check(() => variable.Summaries(level: 0.8, cancellationToken: canceled));
        Check(() => variable.Summaries(options: options, cancellationToken: canceled));
        var selection = new Unreadable();
        Check(() => selection.Summary(canceled));
        Check(() => selection.Summary(0.8, canceled));
        Check(() => selection.Summary(options, canceled));
        Check(() => variable.Summary(1, 0.8, canceled));
        var stop = new SummaryCancellation(canceled, _ => Assert.Fail("Setup began."));
        Check(() => draws.SummaryCore(options, stop));
        Check(() => variable.SummariesCore(options, stop));
        Check(() => variable.SummaryCore(1, 0.8, stop));
        Check(() => selection.SummaryCore(options, stop));

        Assert.Throws<ArgumentNullException>("options", () => draws.Summary(null!, canceled));
        Assert.Throws<ArgumentNullException>("options", () => variable.Summaries(null!, canceled));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => draws.Summary(double.NaN, canceled));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => variable.Summaries(0, canceled));
        Assert.Throws<ArgumentOutOfRangeException>("element", () => variable.Summary(-1, 0.8, canceled));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => variable.Summary(0, 1, canceled));
        Assert.Throws<ArgumentNullException>("options", () => selection.Summary(null!, canceled));

        void Check(Action call) =>
            Assert.Equal(canceled, Assert.Throws<OperationCanceledException>(call).CancellationToken);
    }

    [Theory]
    [InlineData(SummaryInterval.Central)]
    [InlineData(SummaryInterval.Shortest)]
    public void AStopInTheFirstQuantitySkipsTheRemainingElementsAndVariables(SummaryInterval interval)
    {
        var draws = Prior();
        var x = draws["x"];
        var options = new SummaryOptions(0.8, interval);
        var before = draws.Quantities.SelectMany(q => q.Draws()).ToArray();
        Func<SummaryOptions, SummaryTable> original = draws.Summary;
        Func<SummaryOptions, SummaryTable> first = x.Summaries;
        var expected = original(options);
        var expectedX = first(options);
        Assert.Equal(["x[B]", "x[A]", "y"], expected.Select(row => row.Name));
        SummaryPhase[] phases = [Setup, Quantity, Chains, PrepareRanks, SortRanks, LowerTail, UpperTail,
            Scores, Bulk, Fold, Folded, Moments, SummaryPhase.Interval];
        CheckStops(c => draws.SummaryCore(options, c), phases);
        CheckStops(c => x.SummariesCore(options, c), phases);
        CheckStops(c => draws.Quantities.SummaryCore(options, c), phases);

        var retry = draws.Summary(options: options, cancellationToken: Token);
        Assert.Same(options, retry.Options);
        Assert.Equal<ElementSummary>(expected, retry);
        Assert.Equal<ElementSummary>(expectedX, x.Summaries(options, Token));
        Assert.Equal(before, draws.Quantities.SelectMany(q => q.Draws()));
    }

    [Fact]
    public void OneDeepQuantityCanStopWithinDiagnosticsOrAtTheLastInterval()
    {
        var variable = RepeatedValues();
        var before = variable.Draws();
        var options = new SummaryOptions();
        var expected = variable.Summary(0, 0.9, Token);
        Assert.Equal("x", expected.Name);
        Assert.True(double.IsFinite(expected.RankNormalizedRHat));
        SummaryPhase[] phases = [Setup, Quantity, Chains, PrepareRanks, SortRanks, LowerTail, UpperTail,
            Scores, Bulk, Fold, Folded, Moments, SummaryPhase.Interval];
        CheckStops(c => variable.SummariesCore(options, c), phases);
        CheckStops(c => variable.SummaryCore(0, 0.9, c), phases);
        Assert.Equal(expected, variable.Summary(0, 0.9, Token));
        Assert.Equal(expected, Assert.Single(variable.Summaries(Token)));
        Assert.Equal(before, variable.Draws());
    }

    [Fact]
    public void ResampledChainsCanStopWhileRankingWithoutAnEffectiveSize()
    {
        var variable = RepeatedValues().WithEstimation(null, RowOrder.SelectedWithinChains);
        var options = new SummaryOptions();
        var expected = variable.Summary(0, 0.9, Token);
        Assert.True(double.IsNaN(expected.EffectiveSampleSize));
        Assert.True(double.IsFinite(expected.RankNormalizedRHat));
        CheckStops(c => variable.SummariesCore(options, c), [Setup, Quantity, Chains, PrepareRanks, SortRanks,
            Scores, Bulk, Fold, Folded, Moments, SummaryPhase.Interval]);
        Assert.Equal(expected, Assert.Single(variable.Summaries(0.9, Token)));
    }

    [Theory]
    [InlineData(SummaryInterval.Central)]
    [InlineData(SummaryInterval.Shortest)]
    public void AWeightedTableCanStopAfterEffectiveSizeAndOnBothSidesOfItsSort(SummaryInterval interval)
    {
        var draws = Prior().Reweight(d => d["y"] / 2, cancellationToken: Token);
        var variable = draws["y"];
        var values = variable.Draws();
        var weights = draws.Weights();
        var options = new SummaryOptions(0.8, interval);
        var expected = draws.Quantities.Summary(options, Token);
        SummaryPhase[] phases = [Setup, Quantity, Chains, Moments, SummaryPhase.Interval, SortInterval, ScanInterval];
        CheckStops(c => draws.SummaryCore(options, c), phases);
        CheckStops(c => variable.SummariesCore(options, c), phases);
        CheckStops(c => variable.SummaryCore(0, 0.8, c), phases);
        CheckStops(c => draws.Quantities.SummaryCore(options, c), phases);
        Assert.Equal<ElementSummary>(expected, draws.Summary(options, Token));
        Assert.Equal<ElementSummary>(expected, draws.Quantities.Summary(options, Token));
        Assert.Equal(expected[^1], Assert.Single(variable.Summaries(options, Token)));
        Assert.Equal(weights, draws.Weights());
        Assert.Equal(values, variable.Draws());
    }

    [Fact]
    public void AStopInTheLastCalculationDisposesTheIteratorWithoutRequestingAnotherItem()
    {
        var quantity = Prior().Quantities[0];
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var disposed = false;
        var cancellation = new SummaryCancellation(source.Token, phase =>
        {
            if (phase == SummaryPhase.Interval)
            {
                source.Cancel();
            }
        });
        var error = Assert.Throws<OperationCanceledException>(() =>
            Items().SummaryCore(new SummaryOptions(), cancellation));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.True(disposed);

        IEnumerable<ElementDraws> Items()
        {
            try
            {
                yield return quantity;
                Assert.Fail("Requested another item after cancellation.");
            }
            finally
            {
                disposed = true;
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStopInMoveNextDisposesTheIteratorEvenWhenItReturnsFalse(bool another)
    {
        var draws = Prior();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var disposed = false;
        var error = Assert.Throws<OperationCanceledException>(() => Items().Summary(source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.True(disposed);

        IEnumerable<ElementDraws> Items()
        {
            try
            {
                yield return draws.Quantities[0];
                source.Cancel();
                if (another)
                {
                    // Reading this item after a canceled MoveNext would report an argument error.
                    yield return null!;
                }
            }
            finally
            {
                disposed = true;
            }
        }
    }

    [Fact]
    public void AnUndefinedDiagnosticIsStillAnUndefinedValue()
    {
        var variable = new VariableDraws(2, 12, "constant", 1, null, null, derived: false);
        var row = Assert.Single(variable.Summaries(Token));
        Assert.Equal(variable.Summary(0, 0.9, Token), row);
        Assert.True(double.IsNaN(row.RankNormalizedRHat));
        Assert.True(double.IsNaN(row.EffectiveSampleSize));
    }

    // At each phase in turn request a stop once that phase has passed its check.
    // The next phase must not start, even when the next check is just before returning the table.
    internal static void CheckStops(Action<SummaryCancellation> run, SummaryPhase[] firstRow)
    {
        for (var i = 0; i < firstRow.Length; i++)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var started = new List<SummaryPhase>();
            var cancellation = new SummaryCancellation(stop.Token, phase =>
            {
                started.Add(phase);
                if (phase == firstRow[i])
                {
                    stop.Cancel();
                }
            });
            var error = Assert.Throws<OperationCanceledException>(() => run(cancellation));
            Assert.Equal(stop.Token, error.CancellationToken);
            Assert.Equal(firstRow[..(i + 1)], started);
        }
    }

    private sealed class Unreadable : IEnumerable<ElementDraws>
    {
        public IEnumerator<ElementDraws> GetEnumerator() => throw new InvalidOperationException("Started enumeration.");
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static PriorDraws Prior()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1), new Dimension("site", ["B", "A"]));
        model.Parameter("y", new Normal(0, 1));
        return model.SamplePrior(64, 42, Token);
    }

    private static VariableDraws RepeatedValues()
    {
        var variable = new VariableDraws(2, 4097, "x", 1, null, null, derived: false);
        for (var chain = 0; chain < variable.Chains; chain++)
        {
            for (var i = 0; i < variable.DrawsPerChain; i++)
            {
                variable.Store(chain, i, [(i + chain) % 17], ParameterTransform.Identity);
            }
        }

        return variable;
    }
}
