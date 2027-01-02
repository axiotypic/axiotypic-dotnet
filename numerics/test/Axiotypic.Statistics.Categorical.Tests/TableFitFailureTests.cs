// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableFitFailureTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void GetRegularFitOrThrowReturnsTheSameFitAndKeepsFailureDetails()
    {
        var regular = Assert.IsType<TableFitResult.Regular>(
            LogLinear.Fit(TableBasisTests.StructuralTable(), new LogLinearOptions(), Token));
        Assert.Same(regular.Fit, regular.GetRegularFitOrThrow());

        var spec = Pairs([0, 1, 1, 1, 1, 1, 1, 0]);
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(spec, new LogLinearOptions(), Token));
        var exception = Assert.Throws<InvalidOperationException>(failure.GetRegularFitOrThrow);
        Assert.Contains(nameof(TableFitError.Separated), exception.Message, StringComparison.Ordinal);
        Assert.Equal(spec, failure.Spec);
        Assert.Equal(TableFitError.Separated, failure.Error);
        Assert.NotNull(failure.Rejection);
    }

    [Fact]
    public void OppositeZerosReportSeparationEvenWithPositivePairMargins()
    {
        var spec = Pairs([0, 1, 1, 1, 1, 1, 1, 0]);
        var result = LogLinear.Fit(spec, new LogLinearOptions(), Token);
        var failure = Assert.IsType<TableFitResult.Failure>(result);
        Assert.Equal(TableFitError.Separated, failure.Error);
        Assert.Equal(FitStatus.Separated, failure.Record!.Status);
        Assert.Equal(7, failure.Basis!.ColumnRank.Rank);
        var reason = Assert.IsType<Separated>(failure.Rejection!.Value.Value);
        Assert.Equal(reason.Iterations, failure.Record.Iterations);
    }

    [Fact]
    public void StoppingEarlyDoesNotAssertSeparation()
    {
        var spec = Pairs([46, 9, 34, 29, 32, 19, 28, 37]);
        var options = new LogLinearOptions { Counts = new CountFitOptions { MaxIterations = 1 } };
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(spec, options, Token));
        Assert.Equal(TableFitError.NotConverged, failure.Error);
        Assert.Equal(FitStatus.NotConverged, failure.Record!.Status);
        Assert.Equal(1, failure.Record.Iterations);
        Assert.Equal(options.Counts, failure.Record.Count);
        Assert.Equal(1, Assert.IsType<NotConverged>(failure.Rejection!.Value.Value).Iterations);
    }

    [Fact]
    public void ARejectedCountOrEmptyExperimentHasNoSolverRecord()
    {
        var spec = Pairs([1, 2, 3, 4, 5, 6, 7, (long)int.MaxValue + 1]);
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(spec));
        Assert.Equal(TableFitError.CountOverflow, failure.Error);
        Assert.Equal(7, failure.Cell);
        Assert.Null(failure.Record);
        Assert.Null(failure.Basis);
        var axis = TableAxis.Create<int>("empty", [0, 1]);
        var empty = LogLinearSpec.Create(CountTable.Create([axis], [0, 0]),
            GeneratorSet.Maximal(), SamplingPlan.FixedBy(axis));
        var none = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(empty));
        Assert.Equal(TableFitError.EmptySupport, none.Error);
        Assert.Null(none.Record);
    }

    [Fact]
    public void TheByteCapAppliesBeforeBuildingTheDesign()
    {
        var a = TableAxis.Create<int>("a", Enumerable.Range(0, 128).ToArray());
        var b = TableAxis.Create<int>("b", Enumerable.Range(0, 512).ToArray());
        var table = CountTable.Create([a, b], new long[65536]);
        var large = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.Poisson);
        var rejected = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(large));
        Assert.Equal(TableFitError.WorkspaceLimit, rejected.Error);
        Assert.True(rejected.EstimatedWorkspaceBytes > LogLinearOptions.DefaultMaxWorkspaceBytes);
        Assert.Null(rejected.Basis);
        Assert.Null(rejected.Record);

        var spec = TableBasisTests.StructuralTable();
        var estimate = LogLinearTests.Regular(LogLinear.Fit(spec)).EstimatedWorkspaceBytes;
        var options = new LogLinearOptions { MaxWorkspaceBytes = estimate - 1 };
        var shortfall = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(spec, options, Token));
        Assert.Equal(estimate, shortfall.EstimatedWorkspaceBytes);
        Assert.Null(shortfall.Basis);
        foreach (var cap in new[] { estimate, estimate + 1 })
            Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec, options with { MaxWorkspaceBytes = cap }, Token));
    }

    [Fact]
    public void EmptyResultsAreContractViolationsAndRealSolverRejectionsKeepTheirIdentity()
    {
        // Valid tables cannot contain missing counts. Exercise the same adapter with recorded
        // rejections from Regression so a future solver change cannot silently erase their causes.
        var spec = TableBasisTests.StructuralTable();
        var options = new LogLinearOptions();
        var basis = new TableBasis(spec.Compile(), DesignRank.DefaultTolerance, Token);
        var bytes = TableWorkspace.Estimate(spec)!.Value;
        var predictor = Enumerable.Repeat(1.0, 14).ToArray();
        var response = Response.Poisson<long>(basis.Design.Counts);
        foreach (var missing in new[] { false, true })
        {
            if (missing)
                predictor[3] = double.NaN;
            var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", predictor).Build();
            var recorded = GeneralizedLinearModel.FitPoisson(new RegressionSpec(design, response, Link.Log), options.Counts, Token);
            var failure = Assert.IsType<TableFitResult.Failure>(
                LogLinear.Complete(basis, options, bytes, recorded.Result, recorded.Record, Token));
            Assert.Same(recorded.Record, failure.Record);
            Assert.Same(recorded.Result.Value, failure.Rejection!.Value.Value);
            Assert.Same(basis, failure.Basis);
            if (missing)
            {
                Assert.Equal(TableFitError.MissingData, failure.Error);
                Assert.Equal(4, failure.Cell);
                Assert.Equal("x", Assert.Single(Assert.IsType<MissingData>(recorded.Result.Value).Observations).Input);
            }
            else
            {
                Assert.Equal(TableFitError.RankDeficient, failure.Error);
                Assert.IsType<RankDeficient>(recorded.Result.Value);
            }

            Assert.Throws<InvalidOperationException>(() =>
                LogLinear.Complete(basis, options, bytes, default, recorded.Record, Token));
        }
    }

    [Fact]
    public void ALooseRankDecisionCannotHideAnUnsatisfiedMargin()
    {
        var spec = Pairs([46, 9, 34, 29, 32, 19, 28, 37]);
        var options = new LogLinearOptions { Counts = new CountFitOptions { RankTolerance = 0.9 } };
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(spec, options, Token));
        Assert.Equal(TableFitError.InvalidSolution, failure.Error);
        Assert.Equal(FitStatus.Success, failure.Record!.Status);
        Assert.True(failure.MaximumScaledMarginError > 1e-9);
        Assert.Null(failure.Rejection);
    }

    [Fact]
    public void MatchingTheFixedTotalsByChanceDoesNotReplaceTheirColumns()
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var table = CountTable.Create([a, b], [3, 7, 3, 7]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(b)), SamplingPlan.FixedBy(a));
        var options = new LogLinearOptions
        {
            Coding = CodingOptions.Treatment.With(b, Coding.Sum()),
            Counts = new CountFitOptions { RankTolerance = 0.5 }
        };

        // This tolerance drops the row indicator but keeps the column contrast. The fitted row totals agree
        // only because the two observed totals happen to be equal.
        var failure = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(spec, options, Token));
        Assert.Equal(TableFitError.RankDeficient, failure.Error);
        Assert.Equal([0, 2], failure.Basis!.BasisToCandidate.ToArray());
    }

    [Fact]
    public void InvalidControlsAreArgumentErrors()
    {
        var spec = TableBasisTests.StructuralTable();
        Assert.Throws<ArgumentOutOfRangeException>("MaxWorkspaceBytes", () =>
            LogLinear.Fit(spec, new LogLinearOptions { MaxWorkspaceBytes = 0 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("RankTolerance", () =>
            LogLinear.Fit(spec, new LogLinearOptions { Counts = new CountFitOptions { RankTolerance = 1 } }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("Tolerance", () =>
            LogLinear.Fit(spec, new LogLinearOptions { Counts = new CountFitOptions { Tolerance = double.NaN } }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("MaxIterations", () =>
            LogLinear.Fit(spec, new LogLinearOptions { Counts = new CountFitOptions { MaxIterations = 0 } }, Token));
        Assert.Throws<ArgumentNullException>("Counts", () =>
            LogLinear.Fit(spec, new LogLinearOptions { Counts = null! }, Token));
    }

    [Fact]
    public void CancellationBeforeBindingAndDuringAnActiveRequestKeepsTheCallerToken()
    {
        var spec = TableBasisTests.StructuralTable();
        using var early = new CancellationTokenSource();
        early.Cancel();
        var pre = Assert.Throws<OperationCanceledException>(() =>
            LogLinear.Fit(spec, new LogLinearOptions { MaxWorkspaceBytes = 1 }, early.Token));
        Assert.Equal(early.Token, pre.CancellationToken);

        // Bind equal keys on two independently created axes. Arm the comparison only after
        // constructing the model, so cancellation is synchronous and inside Fit on every machine.
        using var active = new CancellationTokenSource();
        var armed = false;
        void Compared()
        {
            if (armed)
                active.Cancel();
        }

        TableAxis Axis() => TableAxis.Create<Level>("a", [new(1, Compared), new(2, Compared)]);
        var axis = Axis();
        var table = CountTable.Create([axis], [10, 12]);
        var request = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(axis)), SamplingPlan.Poisson);
        var options = new LogLinearOptions { Coding = CodingOptions.Treatment.With(Axis(), Coding.Sum()) };
        armed = true;
        var mid = Assert.Throws<OperationCanceledException>(() => LogLinear.Fit(request, options, active.Token));
        Assert.Equal(active.Token, mid.CancellationToken);
    }

    [Fact]
    public void CancellationAfterTheCountSolveCannotReturnASuccess()
    {
        var spec = TableBasisTests.StructuralTable();
        var options = new LogLinearOptions();
        var basis = new TableBasis(spec.Compile(), DesignRank.DefaultTolerance, Token);
        var model = new RegressionSpec(basis.Matrix, Response.Poisson<long>(basis.Design.Counts), Link.Log);
        using var source = new CancellationTokenSource();
        var solve = GeneralizedLinearModel.FitPoisson(model, options.Counts, source.Token);
        Assert.IsType<PoissonFit>(solve.Result.Value);
        source.Cancel();
        var stopped = Assert.Throws<OperationCanceledException>(() =>
            LogLinear.Complete(basis, options, TableWorkspace.Estimate(spec)!.Value, solve.Result, solve.Record, source.Token));
        Assert.Equal(source.Token, stopped.CancellationToken);
    }

    private sealed class Level(int value, Action compared) : IEquatable<Level>
    {
        private int Value { get; } = value;

        public bool Equals(Level? other)
        {
            compared();
            return other?.Value == Value;
        }

        public override bool Equals(object? obj) => Equals(obj as Level);

        public override int GetHashCode() => Value;
    }

    private static LogLinearSpec Pairs(long[] cells)
    {
        var a = TableAxis.Create<int>("a", [0, 1]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var c = TableAxis.Create<int>("c", [0, 1]);
        var all = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c));
        return LogLinearSpec.Create(CountTable.Create([a, b, c], cells), all, SamplingPlan.Poisson);
    }
}
