// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using static Axiotypic.Statistics.Categorical.Tests.IpfTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class IpfFailureTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C12MarginsThatDisagreeNameTheSharedTotal()
    {
        // The first margin has 118 cases without a rollover, and the second has 119. The grand totals agree.
        var (axes, margins) = Injury();
        margins[1] = CountTable.Create([axes[2], axes[0]], [80, 60, 39, 55]);
        var conflict = Failure(Ipf.Fit(MarginProblem.Create(axes, margins)), MarginFitError.IncompatibleMargins).Conflict!;
        Assert.Equal(0, conflict.First);
        Assert.Equal(1, conflict.Second);
        Assert.Same(axes[0], Assert.Single(conflict.Axes));
        Assert.Equal(0, Assert.Single(conflict.Levels));
        Assert.Equal(118, conflict.FirstTotal);
        Assert.Equal(119, conflict.SecondTotal);
    }

    [Fact]
    public void AConflictOnTwoSharedAxesGivesBothLevels()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("b", 3), Axis("c", 2), Axis("d", 2)];
        CountTable[] margins =
        [
            CountTable.Create([axes[2], axes[1], axes[0]], [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1]),
            CountTable.Create([axes[0], axes[1], axes[3]], [1, 1, 1, 1, 1, 1, 1, 1, 1, 2, 1, 0])
        ];
        var conflict = Failure(Ipf.Fit(MarginProblem.Create(axes, margins)), MarginFitError.IncompatibleMargins).Conflict!;
        Assert.Equal([axes[0], axes[1]], conflict.Axes);
        Assert.Equal([1, 1], conflict.Levels);
        Assert.Equal(2, conflict.FirstTotal);
        Assert.Equal(3, conflict.SecondTotal);
    }

    [Fact]
    public void SeparateMarginsNeedOneGrandTotal()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2)];
        CountTable[] margins = [CountTable.Create([axes[0]], [4, 6]), CountTable.Create([axes[1]], [5, 6])];
        var conflict = Failure(Ipf.Fit(MarginProblem.Create(axes, margins)), MarginFitError.IncompatibleMargins).Conflict!;
        Assert.Empty(conflict.Axes);
        Assert.Empty(conflict.Levels);
        Assert.Equal(10, conflict.FirstTotal);
        Assert.Equal(11, conflict.SecondTotal);
    }

    [Fact]
    public void APositiveTotalNeedsACellThatCanBePositive()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2)];
        CountTable[] margins = [CountTable.Create([axes[0]], [4, 6]), CountTable.Create([axes[1]], [5, 5])];
        var support = CellMask.Create([true, true, false, false]);
        var failure = Failure(Ipf.Fit(MarginProblem.Create(axes, margins, support)), MarginFitError.ImpossibleTotal);
        Assert.Equal(0, failure.Margin);
        Assert.Equal(1, failure.Cell);

        // Five cases have a = 0 and b = 0. With c = 0 they would add to a second total of zero, and with c = 1 to a third.
        TableAxis[] three = [Axis("a", 2), Axis("b", 2), Axis("c", 2)];
        CountTable[] pairs =
        [
            CountTable.Create([three[0], three[1]], [5, 5, 5, 5]),
            CountTable.Create([three[0], three[2]], [0, 10, 10, 0]),
            CountTable.Create([three[1], three[2]], [10, 0, 0, 10])
        ];
        var hidden = Failure(Ipf.Fit(MarginProblem.Create(three, pairs)), MarginFitError.ImpossibleTotal);
        Assert.Equal(0, hidden.Margin);
        Assert.Equal(0, hidden.Cell);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1_000_000)]
    public void OppositeZerosAreNotAFitEvenWhenTheMarginsAreClose(long scale)
    {
        // Every pair total is positive, but only the table with zeros in two opposite corners has them.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2), Axis("c", 2)];
        var table = CountTable.Create(axes, [0, scale, scale, scale, scale, scale, scale, 0]);
        CountTable[] margins = [table.Project(axes[0], axes[1]), table.Project(axes[0], axes[2]), table.Project(axes[1], axes[2])];
        var options = new IpfOptions { Tolerance = 1e-2, MaxSweeps = 3000 };
        var diagnostics = Failure(Ipf.Fit(MarginProblem.Create(axes, margins), options, Token),
            MarginFitError.NotConverged).Diagnostics!;
        Assert.Equal(3000, diagnostics.Sweeps);
        Assert.True(diagnostics.MaximumScaledMarginError < options.Tolerance);
        Assert.InRange(diagnostics.SmallestFittedCount, 1e-5 * scale, diagnostics.LargestCorrection);
    }

    [Fact]
    public void AForcedZeroNextToAnImpossibleCellIsNotAFit()
    {
        // The three cases in the second row must all be in the first column, which has only three.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2)];
        CountTable[] margins = [CountTable.Create([axes[0]], [5, 3]), CountTable.Create([axes[1]], [3, 5])];
        var problem = MarginProblem.Create(axes, margins, CellMask.Create([true, true, true, false]));
        var options = new IpfOptions { Tolerance = 1e-2, MaxSweeps = 3000 };
        var diagnostics = Failure(Ipf.Fit(problem, options, Token), MarginFitError.NotConverged).Diagnostics!;
        Assert.True(diagnostics.MaximumScaledMarginError < options.Tolerance);
        Assert.True(diagnostics.SmallestFittedCount <= diagnostics.LargestCorrection);
    }

    [Fact]
    public void ACountBelowTheRoundingOfItsMarginCanStillBeAForcedZero()
    {
        // The last row and column each need the whole of the opposite total. Nothing remains for cell zero.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2)];
        CountTable[] margins = [CountTable.Create([axes[0]], [1, 1]), CountTable.Create([axes[1]], [1, 1])];
        var problem = MarginProblem.Create(axes, margins, CellMask.Create([true, true, true, false]),
            Offset.Fixed([-50, 0, 0, 0]));
        var diagnostics = Failure(Ipf.Fit(problem, new IpfOptions { MaxSweeps = 2 }, Token),
            MarginFitError.NotConverged).Diagnostics!;
        Assert.True(diagnostics.SmallestFittedCount > 0);
        Assert.True(diagnostics.SmallestFittedCount <= diagnostics.LargestCorrection);
    }

    [Fact]
    public void CancellationInAMarginCannotHideAForcedZero()
    {
        // The second row needs the whole first column. Its three fitted counts round to a total of one,
        // but the first cell must still be zero.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2), Axis("c", 3)];
        CountTable[] margins = [CountTable.Create([axes[0]], [1, 1]), CountTable.Create([axes[1]], [1, 1])];
        var mask = CellMask.Create([true, false, false, true, true, true, true, true, true, false, false, false]);
        var offset = Offset.Fixed([-100, 0, 0, 0, 0, Math.Log(11), 0, 0, Math.Log(11), 0, 0, 0]);
        var problem = MarginProblem.Create(axes, margins, mask, offset);
        var diagnostics = Failure(Ipf.Fit(problem, new IpfOptions { MaxSweeps = 2 }, Token),
            MarginFitError.NotConverged).Diagnostics!;
        Assert.True(diagnostics.SmallestFittedCount > 0);
        Assert.True(diagnostics.LargestCorrection >= diagnostics.SmallestFittedCount);
    }

    [Theory]
    [InlineData(100, 0.05)]
    [InlineData(2_000_000_000_000, IpfOptions.DefaultTolerance)]
    [InlineData(1_000_000_000_000_000_000, IpfOptions.DefaultTolerance)]
    public void ASharedCellCannotHaveTwoDifferentTotals(long count, double tolerance)
    {
        // The grand totals agree, but only the diagonal is possible. Its first cell must equal both count and count + 1.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2)];
        CountTable[] margins = [CountTable.Create([axes[0]], [count, count]), CountTable.Create([axes[1]], [count + 1, count - 1])];
        var support = CellMask.Create([true, false, false, true]);
        var options = new IpfOptions { Tolerance = tolerance, MaxSweeps = 2 };
        var failure = Failure(Ipf.Fit(MarginProblem.Create(axes, margins, support), options, Token), MarginFitError.NotConverged);
        Assert.True(failure.Diagnostics!.MaximumScaledMarginError <= tolerance);

        margins[1] = CountTable.Create([axes[1]], [count, count]);
        Assert.Equal(2, Regular(Ipf.Fit(MarginProblem.Create(axes, margins, support), options, Token)).Rank);
    }

    [Fact]
    public void DependentMarginsCanNeedMoreThanSixtyFourBits()
    {
        // The first three binary axes have an even number of ones. The fourth repeats the first, so their totals agree.
        // The first three margins give a determinant of two. Twice the last margin's first total exceeds Int64.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2), Axis("c", 2), Axis("d", 2)];
        var support = CellMask.Create([.. Enumerable.Range(0, 16).Select(i => i is 0 or 6 or 11 or 13)]);
        const long unit = 1_000_000_000_000_000_000;
        CountTable[] margins =
        [
            CountTable.Create([axes[0]], [6 * unit, 2 * unit]),
            CountTable.Create([axes[1]], [4 * unit, 4 * unit]),
            CountTable.Create([axes[2]], [4 * unit, 4 * unit]),
            CountTable.Create([axes[3]], [6 * unit, 2 * unit])
        ];
        var options = new IpfOptions { MaxSweeps = 2 };
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins, support), options, Token));
        Assert.Equal(4, fit.Rank);

        margins[3] = CountTable.Create([axes[3]], [(6 * unit) + 1, (2 * unit) - 1]);
        var failure = Failure(Ipf.Fit(MarginProblem.Create(axes, margins, support), options, Token), MarginFitError.NotConverged);
        Assert.True(double.IsPositiveInfinity(failure.Diagnostics!.LargestCorrection));
    }

    [Fact]
    public void ACountBelowTheRoundingOfTheTotalsIsNotResolved()
    {
        // The exact fit has a count of one next to a total of 3e18. A double cannot hold that total to within one.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2)];
        CountTable[] margins =
        [
            CountTable.Create([axes[0]], [3_000_000_000_000_000_000, 1_000_000_000_000_000_000]),
            CountTable.Create([axes[1]], [3_999_999_999_999_999_996, 4])
        ];
        var options = new IpfOptions { MaxSweeps = 100 };
        var diagnostics = Failure(Ipf.Fit(MarginProblem.Create(axes, margins), options, Token),
            MarginFitError.NotConverged).Diagnostics!;
        Assert.True(diagnostics.MaximumScaledMarginError <= options.Tolerance);
        Assert.True(diagnostics.SmallestFittedCount <= diagnostics.LargestCorrection);
    }

    [Fact]
    public void MarginsThatAgreeInPairsCanStillHaveNoTable()
    {
        // a and b differ in 2 of 20 cases, and so do b and c. Then a and c can differ in at most 4, but the margin has 18.
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2), Axis("c", 2)];
        CountTable[] margins =
        [
            CountTable.Create([axes[0], axes[1]], [9, 1, 1, 9]),
            CountTable.Create([axes[1], axes[2]], [9, 1, 1, 9]),
            CountTable.Create([axes[0], axes[2]], [1, 9, 9, 1])
        ];
        var failure = Failure(Ipf.Fit(MarginProblem.Create(axes, margins), new IpfOptions { MaxSweeps = 500 }, Token),
            MarginFitError.NotConverged);
        Assert.Null(failure.Conflict);
        Assert.Equal(500, failure.Diagnostics!.ScaledErrors.Length);
        Assert.True(failure.Diagnostics.MaximumScaledMarginError > 0.1);
    }

    [Fact]
    public void ATableWithoutPossibleCellsHasNoFit()
    {
        TableAxis[] axes = [Axis("a", 2)];
        var problem = MarginProblem.Create(axes, [CountTable.Create(axes, [0, 0])], CellMask.Create([false, false]));
        Assert.Null(Failure(Ipf.Fit(problem), MarginFitError.EmptySupport).Margin);
    }

    [Fact]
    public void OnlyAnOffsetStillOutOfRangeAfterReductionStopsTheFit()
    {
        TableAxis[] axes = [Axis("a", 2), Axis("b", 2)];
        CountTable[] margins = [CountTable.Create([axes[0]], [4, 6]), CountTable.Create([axes[1]], [5, 5])];
        // The difference between the column shifts overflows a double but cancels in the second margin.
        var shifts = Offset.Fixed([1.5e308, -1.5e308, 1.5e308, -1.5e308]);
        var fit = Regular(Ipf.Fit(MarginProblem.Create(axes, margins, offset: shifts)));
        BoundaryFitTests.AllNear([2, 2, 3, 3], fit.FittedCounts);
        var budget = new IpfOptions { MaxWorkspaceBytes = fit.EstimatedWorkspaceBytes - 1 };
        Failure(Ipf.Fit(fit.Problem, budget, Token), MarginFitError.WorkspaceLimit);

        var offset = Offset.Fixed([1.5e308, -1.5e308, -1.5e308, 1.5e308]);
        var diagnostics = Failure(Ipf.Fit(MarginProblem.Create(axes, margins, offset: offset)),
            MarginFitError.NotConverged).Diagnostics!;
        Assert.Equal(1, diagnostics.Sweeps);
        Assert.True(double.IsNaN(diagnostics.MaximumScaledMarginError));
    }

    [Fact]
    public void TheByteCapAppliesToTheEstimateAndIncludesADesignOnlyForImpossibleCells()
    {
        var (axes, margins) = Injury();
        var complete = MarginProblem.Create(axes, margins);
        var bytes = Regular(Ipf.Fit(complete)).EstimatedWorkspaceBytes;
        var rejection = Failure(Ipf.Fit(complete, new IpfOptions { MaxWorkspaceBytes = bytes - 1 }, Token),
            MarginFitError.WorkspaceLimit);
        Assert.Equal(bytes, rejection.EstimatedWorkspaceBytes);
        Regular(Ipf.Fit(complete, new IpfOptions { MaxWorkspaceBytes = bytes }, Token));

        // A complete table of a million cells fits within the default. With one impossible cell it would need a design of 1,999
        // columns.
        TableAxis[] large = [Axis("a", 1000), Axis("b", 1000)];
        CountTable[] totals = [.. large.Select(axis => CountTable.Create([axis], [.. Enumerable.Repeat(1000L, 1000)]))];
        Assert.Equal(1999, Regular(Ipf.Fit(MarginProblem.Create(large, totals), new IpfOptions(), Token)).Rank);
        var mask = Enumerable.Repeat(true, 1_000_000).ToArray();
        mask[^1] = false;
        var rejected = Failure(Ipf.Fit(MarginProblem.Create(large, totals, CellMask.Create(mask))), MarginFitError.WorkspaceLimit);
        Assert.True(rejected.EstimatedWorkspaceBytes > rejected.Options.MaxWorkspaceBytes);
    }

    [Fact]
    public void InvalidControlsAreArgumentErrors()
    {
        var (axes, margins) = Injury();
        var problem = MarginProblem.Create(axes, margins);
        Assert.Equal(10_000, new IpfOptions().MaxSweeps);
        Assert.Throws<ArgumentOutOfRangeException>("MaxSweeps", () => Ipf.Fit(problem, new IpfOptions { MaxSweeps = 0 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("MaxWorkspaceBytes", () =>
            Ipf.Fit(problem, new IpfOptions { MaxWorkspaceBytes = 0 }, Token));
        foreach (var tolerance in new[] { 0, 1, -1, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("Tolerance", () =>
                Ipf.Fit(problem, new IpfOptions { Tolerance = tolerance }, Token));
        }

        Assert.Throws<ArgumentNullException>("problem", () => Ipf.Fit(null!));
        Assert.Throws<ArgumentNullException>("options", () => Ipf.Fit(problem, null!, Token));
        var fit = Regular(Ipf.Fit(problem));
        Assert.Throws<ArgumentException>("eventKey", () => fit.ConditionalProbabilities(axes[2], "unknown"));
        Assert.Throws<ArgumentException>("axis", () => fit.ConditionalProbabilities(Axis("x", 2)));
    }

    [Fact]
    public void CancellationKeepsTheCallerTokenAndReturnsNothing()
    {
        using var early = new CancellationTokenSource();
        early.Cancel();
        var (axes, margins) = Injury();
        var problem = MarginProblem.Create(axes, margins);
        var before = Assert.Throws<OperationCanceledException>(() =>
            Ipf.Fit(problem, new IpfOptions { MaxWorkspaceBytes = 1 }, early.Token));
        Assert.Equal(early.Token, before.CancellationToken);

        // Comparing the keys of two axes with the same name cancels the request from inside the fit, without a timer.
        using var active = new CancellationTokenSource();
        var armed = false;
        TableAxis Shared() => TableAxis.Create<Key>("a", [new(1, Compared), new(2, Compared)]);
        void Compared()
        {
            if (armed)
                active.Cancel();
        }

        TableAxis[] own = [Shared(), Axis("b", 2), Axis("c", 2)];
        CountTable[] pairs = [CountTable.Create([Shared(), own[1]], [1, 2, 3, 4]), CountTable.Create([own[0], own[2]], [2, 1, 4, 3])];
        var request = MarginProblem.Create(own, pairs);
        armed = true;
        var during = Assert.Throws<OperationCanceledException>(() => Ipf.Fit(request, new IpfOptions(), active.Token));
        Assert.Equal(active.Token, during.CancellationToken);

        var cycle = new MarginCycle(problem, [.. Enumerable.Range(0, 8)],
            [.. Enumerable.Range(0, 3).Select(m => Enumerable.Range(0, 8).Select(i => problem.Locate(m, i)).ToArray())]);
        Assert.Throws<OperationCanceledException>(() => cycle.Sweep(early.Token));
        Assert.Throws<OperationCanceledException>(() => cycle.Check(early.Token));
    }

    private sealed class Key(int value, Action compared) : IEquatable<Key>
    {
        private int Value { get; } = value;

        public bool Equals(Key? other)
        {
            compared();
            return other?.Value == Value;
        }

        public override bool Equals(object? obj) => Equals(obj as Key);

        public override int GetHashCode() => Value;
    }
}
