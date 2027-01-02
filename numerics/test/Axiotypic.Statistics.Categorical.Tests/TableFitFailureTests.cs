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
    public void ARegularResultReturnsItsOwnFit()
    {
        var result = LogLinear.Fit(TableBasisTests.StructuralTable(), new LogLinearOptions(), Token);
        Assert.Same(Assert.IsType<TableFitResult.Regular>(result).Fit, result.GetRegularFitOrThrow());
    }

    [Fact]
    public void ARequestThatNeverReachesTheSolverThrowsItsReason()
    {
        // The workspace limit applies to the estimate of the request, which a fit within the limit also reports.
        var full = Pairs([46, 9, 34, 29, 32, 19, 28, 37]);
        var bytes = LogLinear.Fit(full, new LogLinearOptions(), Token).GetRegularFitOrThrow().EstimatedWorkspaceBytes;
        var failure = Throws(full, new LogLinearOptions { MaxWorkspaceBytes = bytes - 1 }, TableFitError.WorkspaceLimit,
            FormattableString.Invariant($"It needs about {bytes} bytes. MaxWorkspaceBytes is {bytes - 1}."));
        Assert.Equal(bytes, failure.EstimatedWorkspaceBytes);

        // A design of 46,342 rows and 46,342 columns has more than 2,147,483,591 numbers, the longest array.
        var wide = TableAxis.Create<int>("wide", Enumerable.Range(0, 46_342).ToArray());
        var large = LogLinearSpec.Create(CountTable.Create([wide], new long[46_342]), GeneratorSet.Maximal(Generator.Of(wide)),
            SamplingPlan.Poisson, maxColumns: 50_000);
        failure = Throws(large, new LogLinearOptions(), TableFitError.WorkspaceLimit,
            "It needs more than an array can hold. MaxWorkspaceBytes is 268435456.");
        Assert.Null(failure.EstimatedWorkspaceBytes);

        var axis = TableAxis.Create<int>("empty", [0, 1]);
        var empty = CountTable.Create([axis], [0, 0]);
        Throws(LogLinearSpec.Create(empty, GeneratorSet.Maximal(), SamplingPlan.FixedBy(axis)), new LogLinearOptions(),
            TableFitError.EmptySupport, "The table has no active cell.");
        Throws(LogLinearSpec.Create(empty, GeneratorSet.Maximal(Generator.Of(axis)), SamplingPlan.Poisson),
            new LogLinearOptions { Boundary = BoundaryPolicy.Extend }, TableFitError.EmptySupport,
            "Every active cell is a forced zero.");
        Throws(Pairs([1, 2, 3, 4, 5, 6, 7, (long)int.MaxValue + 1]), new LogLinearOptions(), TableFitError.CountOverflow,
            "The count in cell 7 is larger than 2147483647.");

        // The product of two scores is near 1e-300, but the product of the two differences is near 1e-330.
        var row = TableAxis.Create<int>("row", [0, 1]);
        var column = TableAxis.Create<int>("column", [0, 1]);
        double[] close = [1e-150, 1e-150 + 1e-165];
        var square = LogLinearSpec.Create(CountTable.Create([row, column], [4, 7, 9, 5]),
            GeneratorSet.Maximal(Generator.Of(row), Generator.Of(column)), SamplingPlan.Poisson);
        Assert.Equal("The model was not fitted (RankDeficient). A product of two differences between scores rounds to zero.",
            Message(LogLinear.FitScored(square, [ScoreTerms.LinearByLinear(row, close, column, close, center: false)],
                new LogLinearOptions(), Token)));
    }

    [Fact]
    public void ARejectedSolutionThrowsItsReason()
    {
        var full = Pairs([46, 9, 34, 29, 32, 19, 28, 37]);
        var failure = Throws(full, new LogLinearOptions { Counts = new CountFitOptions { MaxIterations = 1 } },
            TableFitError.NotConverged, "The solver did not converge. Iterations: 1.");
        Assert.IsType<NotConverged>(failure.Rejection!.Value.Value);
        var corners = Pairs([0, 1, 1, 1, 1, 1, 1, 0]);
        failure = Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(corners, new LogLinearOptions(), Token));
        var iterations = Assert.IsType<Separated>(failure.Rejection!.Value.Value).Iterations;
        Throws(corners, new LogLinearOptions(), TableFitError.Separated,
            FormattableString.Invariant($"The likelihood has no finite maximum. Iterations: {iterations}."));

        failure = Throws(full, new LogLinearOptions { Counts = new CountFitOptions { RankTolerance = 0.9 } },
            TableFitError.InvalidSolution, null);
        Assert.Contains(FormattableString.Invariant($"margin is {failure.MaximumScaledMarginError:G3}."), Message(failure),
            StringComparison.Ordinal);

        // The fitted count of the first cell is near 1e-318. Dividing it by the total of a million rounds to zero.
        var table = CountTable.Create([TableAxis.Create<int>("a", [0, 1])], [0, 1_000_000]);
        var stage = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson, Offset.Fixed(new[] { -746.0, 0 }));
        Assert.Equal("The model was not fitted (InvalidSolution). The fit failed a numerical check at cell 0.",
            Message(StageFit.Combine(RecursiveSpec.Create(stage), cancellationToken: Token).Rejection!));
    }

    [Fact]
    public void AStoppedSearchForForcedZerosThrowsItsLimit()
    {
        var corners = Pairs([0, 1, 1, 1, 1, 1, 1, 0]);
        foreach (var (limits, reason) in new[]
        {
            (new SupportOptions { MaxCells = 7 }, "It needs at least 8. MaxCells is 7."),
            (new SupportOptions { MaxConstraints = 1 }, "It needs at least 2. MaxConstraints is 1."),
            (new SupportOptions { MaxPivots = 1 }, "It needs at least 2. MaxPivots is 1."),
        })
        {
            var failure = Throws(corners, new LogLinearOptions { Boundary = BoundaryPolicy.Extend, Support = limits },
                TableFitError.SupportIndeterminate, "The search for forced zeros did not finish. " + reason);
            Assert.NotNull(failure.SupportFailure);
        }
    }

    [Fact]
    public void AStoppedSearchNamesTheWorkspaceSettingToRaise()
    {
        var axis = TableAxis.Create<int>("a", [0, 1]);
        var spec = LogLinearSpec.Create(CountTable.Create([axis], [1, 0]), GeneratorSet.Maximal(Generator.Of(axis)),
            SamplingPlan.Poisson);
        var bytes = Assert.IsType<SupportResult.Indeterminate>(
            SupportAnalysis.Find(spec, new SupportOptions { MaxWorkspaceBytes = 1 }, Token)).Requested!.Value;
        var extend = new LogLinearOptions { Boundary = BoundaryPolicy.Extend };
        var limit = bytes - 1;
        const string whole = "LogLinearOptions.MaxWorkspaceBytes", search = "LogLinearOptions.Support.MaxWorkspaceBytes";
        foreach (var (options, settings) in new[]
        {
            (extend with { MaxWorkspaceBytes = limit }, $"{whole} is"),
            (extend with { Support = new SupportOptions { MaxWorkspaceBytes = limit } }, $"{search} is"),
            (extend with { MaxWorkspaceBytes = limit, Support = new SupportOptions { MaxWorkspaceBytes = limit } },
                $"{whole} and {search} are both"),
        })
        {
            Throws(spec, options, TableFitError.SupportIndeterminate, FormattableString.Invariant(
                $"The search for forced zeros did not finish. It needs about {bytes} bytes. {settings} {limit}."));
        }
    }

    [Fact]
    public void ARankThatContradictsTheProofNamesTheCell()
    {
        var options = new LogLinearOptions
        {
            Boundary = BoundaryPolicy.Extend,
            Counts = new CountFitOptions { RankTolerance = 0.1 }
        };
        var failure = Throws(Pairs([0, 9, 14, 6, 11, 8, 5, 0]), options, TableFitError.RankDeficient,
            "The log mean of cell 2 contradicts the proof of the forced zeros. The rank tolerance can be too large.");
        Assert.Equal(2, failure.Cell);
        Assert.IsType<SupportResult.Found>(failure.Support);
    }

    [Fact]
    public void ABoundaryFitIsNotARegularFit()
    {
        var result = LogLinear.Fit(Pairs([0, 1, 1, 1, 1, 1, 1, 0]), new LogLinearOptions { Boundary = BoundaryPolicy.Extend }, Token);
        Assert.Equal([0, 7], Assert.IsType<TableFitResult.Extended>(result).Fit.Support.ForcedZeros.ToArray());
        Assert.Equal("The model has only a boundary fit, which the usual tests do not accept. Forced zeros: 2. " +
            "Match TableFitResult.Extended to use it.", Message(result));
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
            Assert.Equal(missing ? "The model was not fitted (MissingData). An input value for cell 4 is missing."
                : "The model was not fitted (RankDeficient). Too few independent columns are left, or not the right ones. " +
                    "The rank tolerance can be too large.", Message(failure));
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

    private static string Message(TableFitResult result) =>
        Assert.Throws<InvalidOperationException>(() => result.GetRegularFitOrThrow()).Message;

    // Checks the whole message unless the reason is null. The result must still have the request and its error.
    private static TableFitResult.Failure Throws(LogLinearSpec spec, LogLinearOptions options, TableFitError error, string? reason)
    {
        var result = LogLinear.Fit(spec, options, Token);
        var message = Message(result);
        var start = $"The model was not fitted ({error}). ";
        if (reason is null)
            Assert.StartsWith(start, message, StringComparison.Ordinal);
        else
            Assert.Equal(start + reason, message);
        var failure = Assert.IsType<TableFitResult.Failure>(result);
        Assert.Equal(error, failure.Error);
        Assert.Same(spec, failure.Spec);
        Assert.Same(options, failure.Options);
        return failure;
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
