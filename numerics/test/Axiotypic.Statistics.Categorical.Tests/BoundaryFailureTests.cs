// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.BoundaryFitTests;
using static Axiotypic.Statistics.Categorical.Tests.IpfTests;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;
using static Axiotypic.Statistics.Categorical.Tests.SupportAnalysisTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class BoundaryFailureTests
{
    private const string Pairs = "AB AC BC";

    private static readonly LogLinearOptions Extend = new() { BoundaryHandling = BoundaryHandling.Extend };
    private static readonly IpfOptions ExtendMargins = new() { BoundaryHandling = BoundaryHandling.Extend };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OnlyAnExplicitPolicyUsesTheFace()
    {
        var (fits, margins) = (new LogLinearOptions(), new IpfOptions());
        Assert.Equal((BoundaryHandling.Reject, BoundaryHandling.Reject), (fits.BoundaryHandling, margins.BoundaryHandling));
        Assert.Equal((new SupportOptions(), new SupportOptions()), (fits.Support, margins.Support));

        var table = Corners();
        Assert.Null(Fail(table, fits, TableFitError.Separated).Support);
        Assert.Null(FailMargins(table, Pairs, margins, MarginFitError.NotConverged).Support);
        Extended(LogLinear.Fit(Model(table, Pairs, SamplingPlan.Poisson), Extend, Token));
        Assert.IsType<MarginFitResult.Extended>(Ipf.Fit(Problem(table, Pairs), ExtendMargins, Token));

        // A total of zero with possible cells is a failure for the first policy and an ordinary face for the second.
        table = CountTable.Create(Axes(2, 2), [3, 0, 5, 0]);
        Assert.Equal((1, 1), FailMargins(table, "A B", margins, MarginFitError.EmptySlice) is var empty
            ? (empty.Margin, empty.Cell) : default);
        var fit = Assert.IsType<MarginFitResult.Extended>(Ipf.Fit(Problem(table, "A B"), ExtendMargins, Token)).Fit;
        AllNear([3, 0, 5, 0], fit.FittedCounts);
        Assert.Equal((1, 0), (fit.NominalDegreesOfFreedom, fit.FaceDegreesOfFreedom));
        AllNear([1, 0, 1, 0], fit.ConditionalProbabilities(fit.Problem.Axes[1]));
        AllNear([0, 0], fit.ConditionalProbabilities(fit.Problem.Axes[1], 1));
    }

    [Fact]
    public void AStoppedSearchIsNeitherABoundaryNorAFit()
    {
        var table = Corners();
        foreach (var (limits, error) in new[]
        {
            (new SupportOptions { MaxCells = 7 }, SupportError.CellLimit),
            (new SupportOptions { MaxConstraints = 1 }, SupportError.ConstraintLimit),
            (new SupportOptions { MaxPivots = 1 }, SupportError.PivotLimit),
        })
        {
            var failure = Fail(table, Extend with { Support = limits }, TableFitError.SupportIndeterminate);
            var stopped = Assert.IsType<SupportResult.Indeterminate>(failure.Support);
            Assert.Equal(error, stopped.Error);
            Assert.True(stopped.Requested > stopped.Limit);
            Assert.Null(failure.Basis);
            Assert.Null(failure.Record);

            var margins = FailMargins(table, Pairs, ExtendMargins with { Support = limits }, MarginFitError.SupportIndeterminate);
            Assert.Equal(error, Assert.IsType<SupportResult.Indeterminate>(margins.Support).Error);
            Assert.Null(margins.Diagnostics);
        }

        // Positive counts need no search, so its limits do not matter. Margins alone do not show whether a count was zero.
        var full = CountTable.Create(Axes(2, 2, 2), [1, 9, 14, 6, 11, 8, 5, 2]);
        var small = new SupportOptions { MaxCells = 1 };
        Regular(LogLinear.Fit(Model(full, Pairs, SamplingPlan.Poisson), Extend with { Support = small }, Token));
        FailMargins(full, Pairs, ExtendMargins with { Support = small }, MarginFitError.SupportIndeterminate);
        Regular(Ipf.Fit(Problem(full, Pairs), ExtendMargins, Token));
    }

    [Fact]
    public void BothDesignsAndTheSearchShareTheWorkspace()
    {
        var table = Corners();
        var spec = Model(table, Pairs, SamplingPlan.Poisson);
        var bytes = Extended(LogLinear.Fit(spec, Extend, Token)).EstimatedWorkspaceBytes;
        Assert.True(bytes > Fail(table, new LogLinearOptions(), TableFitError.Separated).EstimatedWorkspaceBytes);
        Assert.Equal(bytes, Extended(LogLinear.Fit(spec, Extend with { MaxWorkspaceBytes = bytes }, Token)).EstimatedWorkspaceBytes);
        var failure = Fail(table, Extend with { MaxWorkspaceBytes = bytes - 1 }, TableFitError.WorkspaceLimit);
        Assert.Equal(bytes, failure.EstimatedWorkspaceBytes);
        Assert.Equal([0, 7], Assert.IsType<SupportResult.Found>(failure.Support).ForcedZeros.ToArray());

        var problem = Problem(table, Pairs);
        bytes = Assert.IsType<MarginFitResult.Extended>(Ipf.Fit(problem, ExtendMargins, Token)).Fit.EstimatedWorkspaceBytes;
        Assert.IsType<MarginFitResult.Extended>(Ipf.Fit(problem, ExtendMargins with { MaxWorkspaceBytes = bytes }, Token));
        var margins = FailMargins(table, Pairs, ExtendMargins with { MaxWorkspaceBytes = bytes - 1 }, MarginFitError.WorkspaceLimit);
        Assert.Equal(bytes, margins.EstimatedWorkspaceBytes);
        Assert.IsType<SupportResult.Found>(margins.Support);

        // In this table the search needs more than the fit. Its own budget would allow that, but the budget of the fit does not.
        var axes = Axes(16, 16);
        var counts = Enumerable.Repeat(1L, 256).ToArray();
        counts[17] = 0;
        table = CountTable.Create(axes, counts);
        problem = Problem(table, "A B");
        var search = Assert.IsType<SupportResult.Indeterminate>(
            SupportAnalysis.Find(problem, new SupportOptions { MaxWorkspaceBytes = 1 }, Token)).Requested!.Value;
        Assert.True(search > Regular(Ipf.Fit(problem, ExtendMargins, Token)).EstimatedWorkspaceBytes);
        margins = FailMargins(table, "A B", ExtendMargins with { MaxWorkspaceBytes = search - 1 }, MarginFitError.SupportIndeterminate);
        var stopped = Assert.IsType<SupportResult.Indeterminate>(margins.Support);
        Assert.Equal((SupportError.WorkspaceLimit, search - 1, search), (stopped.Error, stopped.Limit, stopped.Requested));
    }

    [Fact]
    public void AFitThatStopsEarlyKeepsTheProof()
    {
        var table = Melanoma();
        const string model = "ABC AD CD";
        var once = Extend with { Counts = new CountFitOptions { MaxIterations = 1 } };
        var failure = Fail(table, once, TableFitError.NotConverged, model);
        Assert.Equal(9, Assert.IsType<SupportResult.Found>(failure.Support).ForcedZeros.Length);
        Assert.Equal((63, 33), (failure.Basis!.Matrix.RowCount, failure.Basis.ColumnRank.Rank));
        Assert.Equal(1, failure.Record!.Iterations);
        Assert.IsType<NotConverged>(failure.Rejection!.Value.Value);
        Assert.Equal(72, failure.Spec.Sample.ActiveCells.Length);

        var margins = FailMargins(table, model, ExtendMargins with { MaxSweeps = 1 }, MarginFitError.NotConverged);
        Assert.Equal(9, Assert.IsType<SupportResult.Found>(margins.Support).ForcedZeros.Length);
        Assert.Equal(1, margins.Diagnostics!.Sweeps);
        Assert.Equal(72, margins.Problem.PossibleCells);

        // The proof can also say that a finite fit exists, so more iterations would find it.
        table = CountTable.Create(Axes(2, 2, 2), [0, 9, 14, 6, 11, 8, 5, 1]);
        failure = Fail(table, once, TableFitError.NotConverged);
        Assert.True(Assert.IsType<SupportResult.Found>(failure.Support).ForcedZeros.IsEmpty);
        margins = FailMargins(table, Pairs, ExtendMargins with { MaxSweeps = 1 }, MarginFitError.NotConverged);
        Assert.True(Assert.IsType<SupportResult.Found>(margins.Support).ForcedZeros.IsEmpty);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.2)]
    [InlineData(0.9)]
    public void ARankToleranceCannotContradictTheProof(double tolerance)
    {
        // The means are all one on the face, so any rank from one gives the right counts and margins.
        var table = CountTable.Create(Axes(2, 2, 2), [0, 1, 1, 1, 1, 1, 1, 0]);
        var failure = Fail(table, WithTolerance(tolerance), TableFitError.RankDeficient);
        Assert.Equal([0, 7], Assert.IsType<SupportResult.Found>(failure.Support).ForcedZeros.ToArray());
        Assert.InRange(Assert.NotNull(failure.Cell), 0, 7);
        Assert.Equal(6, Assert.IsType<TableBasis>(failure.Basis).Matrix.RowCount);
        Assert.Null(failure.Record);

        // A tolerance that finds the ranks changes nothing.
        var fit = Extended(LogLinear.Fit(Model(table, Pairs, SamplingPlan.FixedTotal), WithTolerance(0.05), Token));
        Assert.Equal((7, 6), (fit.NominalBasis.ColumnRank.Rank, fit.FaceBasis.ColumnRank.Rank));
        Assert.Equal(BoundaryEstimateStatus.Divergent, fit.Estimate(fit.NominalBasis.Contrast([0], [1]))[0].Status);

        static LogLinearOptions WithTolerance(double tolerance) =>
            new() { BoundaryHandling = BoundaryHandling.Extend, Counts = new CountFitOptions { RankTolerance = tolerance } };
    }

    [Fact]
    public void ContradictoryMarginsAreNotABoundary()
    {
        // Every pair of margins agrees. A differs from B twice, and B from C twice, so A and C cannot differ 18 times.
        var axes = Axes(2, 2, 2);
        CountTable Pair(int left, int right, params long[] totals) => CountTable.Create([axes[left], axes[right]], totals);
        CountTable[] margins = [Pair(0, 1, 9, 1, 1, 9), Pair(1, 2, 9, 1, 1, 9), Pair(0, 2, 1, 9, 9, 1)];
        var problem = MarginProblem.Create(axes, margins);
        var failure = Failure(Ipf.Fit(problem, ExtendMargins, Token), MarginFitError.ContradictoryMargins);
        SupportProof.Check(Assert.IsType<SupportResult.Infeasible>(failure.Support), axes, [.. Enumerable.Range(0, 8)], margins);
        Assert.Null(failure.Conflict);
        Assert.Null(failure.Diagnostics);
        // Without the search the same margins only fail to converge.
        Assert.Null(Failure(Ipf.Fit(problem, new IpfOptions(), Token), MarginFitError.NotConverged).Support);

        // The cheaper checks come first. They name the total at fault, and need no search.
        margins[2] = Pair(0, 2, 9, 1, 2, 8);
        failure = Failure(Ipf.Fit(MarginProblem.Create(axes, margins), ExtendMargins, Token), MarginFitError.IncompatibleMargins);
        Assert.NotNull(failure.Conflict);
        Assert.Null(failure.Support);
        margins = [Pair(0, 1, 5, 5, 5, 5), Pair(0, 2, 0, 10, 10, 0), Pair(1, 2, 10, 0, 0, 10)];
        failure = Failure(Ipf.Fit(MarginProblem.Create(axes, margins), ExtendMargins, Token), MarginFitError.ImpossibleTotal);
        Assert.Equal((0, 0), (failure.Margin, failure.Cell));
        Assert.Null(failure.Support);
    }

    [Fact]
    public void ATableOfZerosHasNoFace()
    {
        var table = CountTable.Create(Axes(2, 3), new long[6]);
        var failure = Fail(table, Extend, TableFitError.EmptySupport, "A B");
        Assert.Equal(6, Assert.IsType<SupportResult.Found>(failure.Support).ForcedZeros.Length);
        Assert.Null(failure.Basis);
        var margins = FailMargins(table, "A B", ExtendMargins, MarginFitError.EmptySupport);
        Assert.Equal(6, Assert.IsType<SupportResult.Found>(margins.Support).ForcedZeros.Length);

        // If the design fixed those totals at zero, no cell was ever in question.
        var idle = Assert.IsType<TableFitResult.Failure>(
            LogLinear.Fit(Model(table, "A B", SamplingPlan.FixedBy(table.Axes[0])), Extend, Token));
        Assert.Equal(TableFitError.EmptySupport, idle.Error);
        Assert.Null(idle.Support);
    }

    [Fact]
    public void ACountBeyondThePoissonRangeStopsBeforeTheSearch()
    {
        var table = CountTable.Create(Axes(2, 2, 2), [0, 9, 14, 6, 11, 8, (long)int.MaxValue + 1, 0]);
        var failure = Fail(table, Extend, TableFitError.CountOverflow);
        Assert.Equal(6, failure.Cell);
        Assert.Null(failure.Support);

        // The margin solver has no such limit.
        var fit = Assert.IsType<MarginFitResult.Extended>(Ipf.Fit(Problem(table, Pairs), ExtendMargins, Token)).Fit;
        AllNear([0, 9, 14, 6, 11, 8, 2147483648, 0], fit.FittedCounts);
    }

    [Fact]
    public void ADesignWithoutMarginsHasNoBoundaryPolicy()
    {
        // The same options without the policy give a fit.
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, 1, 2]).Build();
        var problem = SufficientStatistics.Create(design, [9, 8]);
        Assert.IsType<MatrixFitResult.Regular>(MatrixIpf.Fit(problem, new IpfOptions(), Token));
        Assert.Throws<ArgumentException>("options", () => MatrixIpf.Fit(problem, ExtendMargins, Token));

        // Weighted least squares needs the log of every count, so it refuses a zero under either policy.
        var spec = Model(Corners(), Pairs, SamplingPlan.Poisson);
        Assert.Throws<ArgumentException>("spec", () => CategoricalWls.Fit(spec, Extend, Token));
    }

    [Fact]
    public void ScoresCanForceZerosThatTheMarginsDoNot()
    {
        // The margins allow a positive number in every cell. The scores also fix the count of the last cell at zero.
        var table = CountTable.Create(Axes(2, 2), [1, 2, 3, 0]);
        var both = ScoreTerms.LinearByLinear(table.Axes[0], [0, 1], table.Axes[1], [0, 1]);
        var failure = Assert.IsType<TableFitResult.Failure>(
            LogLinear.FitScored(Model(table, "A B", SamplingPlan.Poisson), [both], Extend, Token));
        Assert.Equal(TableFitError.Separated, failure.Error);
        Assert.Empty(Assert.IsType<SupportResult.Found>(failure.Support).ForcedZeros.ToArray());
        Assert.Null(failure.SupportFailure);

        // Here the margins prove the two zeros of the empty row, and the scores force the last cell as well.
        table = CountTable.Create(Axes(3, 2), [0, 0, 5, 15, 10, 0]);
        both = ScoreTerms.LinearByLinear(table.Axes[0], [0, 1, 2], table.Axes[1], [0, 1]);
        var spec = Model(table, "A B", SamplingPlan.Poisson);
        failure = Assert.IsType<TableFitResult.Failure>(LogLinear.FitScored(spec, [both], Extend, Token));
        Assert.Equal(TableFitError.Separated, failure.Error);
        Assert.Equal([0, 1], Assert.IsType<SupportResult.Found>(failure.Support).ForcedZeros.ToArray());
        Assert.Same(spec, failure.Spec);
    }

    [Fact]
    public void ArgumentErrorsAndCancellationComeBeforeAnyWork()
    {
        var spec = Model(Corners(), Pairs, SamplingPlan.Poisson);
        var problem = Problem(Corners(), Pairs);
        const BoundaryHandling unknown = (BoundaryHandling)2;
        Assert.Throws<ArgumentOutOfRangeException>("BoundaryHandling", () => LogLinear.Fit(spec, Extend with { BoundaryHandling = unknown }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("BoundaryHandling", () => Ipf.Fit(problem, ExtendMargins with { BoundaryHandling = unknown }, Token));
        Assert.Throws<ArgumentNullException>("Support", () => LogLinear.Fit(spec, Extend with { Support = null! }, Token));
        Assert.Throws<ArgumentNullException>("Support", () => Ipf.Fit(problem, ExtendMargins with { Support = null! }, Token));
        var none = new SupportOptions { MaxCells = 0 };
        Assert.Throws<ArgumentOutOfRangeException>("MaxCells", () => LogLinear.Fit(spec, Extend with { Support = none }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("MaxCells", () => Ipf.Fit(problem, ExtendMargins with { Support = none }, Token));

        var canceled = new CancellationToken(canceled: true);
        Assert.Throws<OperationCanceledException>(() => LogLinear.Fit(spec, Extend, canceled));
        Assert.Throws<OperationCanceledException>(() => Ipf.Fit(problem, ExtendMargins, canceled));
    }

    private static CountTable Corners() => CountTable.Create(Axes(2, 2, 2), [0, 9, 14, 6, 11, 8, 5, 0]);

    private static MarginProblem Problem(CountTable table, string model) =>
        MarginProblem.Create([.. table.Axes], Margins(table, model), table.Support);

    private static TableFitResult.Failure Fail(CountTable table, LogLinearOptions options, TableFitError error, string model = Pairs)
    {
        var spec = Model(table, model, SamplingPlan.Poisson);
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(spec, options, Token));
        Assert.Equal(error, failure.Error);
        Assert.Same(spec, failure.Spec);
        Assert.Same(options, failure.Options);
        return failure;
    }

    private static MarginFitResult.Failure FailMargins(CountTable table, string model, IpfOptions options, MarginFitError error)
    {
        var problem = Problem(table, model);
        var failure = Failure(Ipf.Fit(problem, options, Token), error);
        Assert.Same(problem, failure.Problem);
        Assert.Same(options, failure.Options);
        return failure;
    }
}
