// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Categorical.Tests.MatrixIpfTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class MatrixIpfFailureTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1, -1, MatrixFitError.IncompatibleTargets)]
    [InlineData(1, 0, MatrixFitError.BoundaryTarget)]
    [InlineData(-3, 0, MatrixFitError.BoundaryTarget)]
    [InlineData(-3, 1, MatrixFitError.IncompatibleTargets)]
    [InlineData(0, 1, MatrixFitError.IncompatibleTargets)]
    public void AColumnOfOneSignNeedsATotalOfThatSign(double value, double target, MatrixFitError error)
    {
        var problem = SufficientStatistics.Create(Design([[1, 0], [0, value]]), [3, target]);
        var failure = Failure(MatrixIpf.Fit(problem), error);
        Assert.Equal(1, failure.Column);
        Assert.Null(failure.Diagnostics);
    }

    [Fact]
    public void ALooseStoppingToleranceDoesNotAllowContradictoryScores()
    {
        var design = Design([[-1, 0, 1], [2, 0, -2]]);
        var problem = SufficientStatistics.Create(design, [1, -2.01]);
        var failure = Failure(MatrixIpf.Fit(problem, new IpfOptions { Tolerance = 0.1 }, Token),
            MatrixFitError.IncompatibleTargets);
        Assert.Null(failure.Diagnostics);
    }

    [Fact]
    public void ALargeUnrelatedTotalCannotHideConflictingConstraints()
    {
        var design = Design([[1, 0], [0, 1], [0, 1]]);
        var options = new IpfOptions { Tolerance = 0.05 };
        var problem = SufficientStatistics.Create(design, [1e14, 100, 101]);
        var failure = Failure(MatrixIpf.Fit(problem, options, Token), MatrixFitError.IncompatibleTargets);
        Assert.Null(failure.Diagnostics);

        var consistent = SufficientStatistics.Create(design, [1e14, 100, 100]);
        Check([1e14, 100], RegularFit(MatrixIpf.Fit(consistent)).FittedCounts);
    }

    [Theory]
    [InlineData(1e14)]
    [InlineData(-1e20)]
    public void ACommonOffsetCannotHideAnInvalidStartingRatio(double shift)
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var offset = Offset.Fixed([shift, shift]);
        var invalid = SufficientStatistics.Create(design, [4], offset, [1, 3]);
        Failure(MatrixIpf.Fit(invalid), MatrixFitError.InvalidStart);

        var valid = SufficientStatistics.Create(design, [4], offset, [3, 3]);
        Check([2, 2], RegularFit(MatrixIpf.Fit(valid)).FittedCounts);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1040)]
    [InlineData(1021)]
    public void RoundingAThirdCannotTurnAForcedZeroIntoAPositiveFit(int exponent)
    {
        // The equations fix the first mean at six and the first plus three times the second at six.
        var unit = Math.ScaleB(1, exponent);
        var design = Design([[1, 0], [unit, 3 * unit]]);
        var problem = SufficientStatistics.Create(design, [6, 6 * unit], Offset.Fixed([0, -37]));
        var failure = Failure(MatrixIpf.Fit(problem, new IpfOptions { MaxSweeps = 3 }, Token), MatrixFitError.NotConverged);
        var last = Assert.IsType<SweepDiagnostics>(failure.Diagnostics);
        Assert.True(last.SmallestFittedCount > 0);
        Assert.True(last.LargestCorrection >= last.SmallestFittedCount);
    }

    [Fact]
    public void AScoreProductBelowTheSmallestDoubleCannotHideAForcedZero()
    {
        // The first mean is one. Adding half the second mean must still give one.
        var design = Design([[1, 0], [1, 0.5]]);
        var problem = SufficientStatistics.Create(design, [1, 1], Offset.Fixed([0, Math.Log(double.Epsilon)]));
        Failure(MatrixIpf.Fit(problem, new IpfOptions { MaxSweeps = 2 }, Token), MatrixFitError.NumericalFailure);
    }

    [Fact]
    public void AScoreProductRoundedToASubnormalCannotHideAForcedZero()
    {
        // Subtracting the first equation from the second gives 0.4 times the last two means equal to zero.
        var design = Design([[1, 0.6, -1], [1, 1, -0.6]]);
        var log = Math.Log(double.Epsilon);
        var problem = SufficientStatistics.Create(design, [1, 1], Offset.Fixed([0, log, log]));
        Failure(MatrixIpf.Fit(problem, new IpfOptions { MaxSweeps = 2 }, Token), MatrixFitError.NumericalFailure);

        // Exact opposites can cancel without rounding, even at this scale.
        var balanced = Design([[1, 1, -1], [1, -1, 1]]);
        var feasible = SufficientStatistics.Create(balanced, [1, 1], Offset.Fixed([0, log, log]));
        Assert.IsType<MatrixFitResult.Regular>(MatrixIpf.Fit(feasible, new IpfOptions(), Token));
    }

    [Fact]
    public void AScoreAtItsUpperBoundCannotGiveAFiniteFitEvenWhenTheErrorsAreSmall()
    {
        // A total of ten and a score of ten force the first count to zero.
        var problem = SufficientStatistics.Create(Design([[-1, 1]], intercept: true), [10, 10]);
        var options = new IpfOptions { MaxSweeps = 100, Tolerance = 0.05 };
        var failure = Failure(MatrixIpf.Fit(problem, options, Token), MatrixFitError.NotConverged);
        var last = Assert.IsType<SweepDiagnostics>(failure.Diagnostics);
        Assert.Equal(options.MaxSweeps, last.Sweeps);
        Assert.True(last.MaximumScaledMarginError < options.Tolerance);
        Assert.True(last.SmallestFittedCount <= last.LargestCorrection);
        Assert.Equal(last.ScaledErrors[^1], last.MaximumScaledMarginError);
    }

    [Fact]
    public void StartingCountsMustIncludeTheOffsetAndStayInTheModel()
    {
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var exposure = Offset.LogExposure([1, 3]);
        var wrong = SufficientStatistics.Create(design, [8], exposure, [4, 4]);
        Failure(MatrixIpf.Fit(wrong), MatrixFitError.InvalidStart);

        double[] targets = [8];
        double[] initial = [5, 15];
        var problem = SufficientStatistics.Create(design, targets, exposure, initial);
        targets[0] = -1;
        initial[0] = 0;
        Assert.Same(design, problem.Design);
        Assert.Same(exposure, problem.Offset);
        Assert.Equal(8, problem.Targets[0]);
        Assert.Equal(5, problem.InitialCounts[0]);
        Check([2, 6], RegularFit(MatrixIpf.Fit(problem)).FittedCounts);
    }

    [Fact]
    public void AZeroOrNonfiniteMeanOutsideTheDesignCannotPassTheChecks()
    {
        var design = Design([[1, 0]]);
        var problem = SufficientStatistics.Create(design, [2], Offset.Fixed([0, 1000]));
        Failure(MatrixIpf.Fit(problem), MatrixFitError.NumericalFailure);
        problem = SufficientStatistics.Create(design, [2], Offset.Fixed([0, -1000]));
        Failure(MatrixIpf.Fit(problem, new IpfOptions { MaxSweeps = 2 }, Token), MatrixFitError.NotConverged);
        problem = SufficientStatistics.Create(design, [2], Offset.Fixed([1e20, 1e20]));
        Failure(MatrixIpf.Fit(problem), MatrixFitError.NumericalFailure);
    }

    [Fact]
    public void TheBudgetIncludesRedundantColumnsAndAdmitsTheExactEstimate()
    {
        var problem = SufficientStatistics.Create(Design([[1, 1], [2, 2], [1, 1]]), [5, 10, 5]);
        var fit = RegularFit(MatrixIpf.Fit(problem));
        var options = new IpfOptions { MaxWorkspaceBytes = fit.EstimatedWorkspaceBytes };
        Check([2.5, 2.5], RegularFit(MatrixIpf.Fit(problem, options, Token)).FittedCounts);
        var tooSmall = options with { MaxWorkspaceBytes = options.MaxWorkspaceBytes - 1 };
        var failure = Failure(MatrixIpf.Fit(problem, tooSmall, Token), MatrixFitError.WorkspaceLimit);
        Assert.Equal(options.MaxWorkspaceBytes, failure.EstimatedWorkspaceBytes);
        Assert.Same(tooSmall, failure.Options);
        Assert.Null(failure.Diagnostics);
    }

    [Fact]
    public void InputDimensionsAndEveryEntryAreChecked()
    {
        var design = Design([[0, 1]]);
        Assert.Throws<ArgumentNullException>("design", () => SufficientStatistics.Create(null!, [1]));
        Assert.Throws<ArgumentException>("targets", () => SufficientStatistics.Create(design, [1, 2]));
        Assert.Throws<ArgumentException>("targets", () => SufficientStatistics.Create(design, [double.PositiveInfinity]));
        Assert.Throws<ArgumentException>("design", () => SufficientStatistics.Create(Design([[double.NaN, 0]]), [1]));
        Assert.Throws<ArgumentException>("offset", () => SufficientStatistics.Create(design, [1], Offset.Fixed([1])));
        Assert.Throws<ArgumentException>("offset", () => SufficientStatistics.Create(design, [1], Offset.Fixed([1, double.NaN])));
        foreach (var counts in new double[][] { [1], [0, 1], [-1, 1], [1, double.NaN], [double.PositiveInfinity, 1] })
        {
            Assert.Throws<ArgumentException>("initialCounts", () =>
                SufficientStatistics.Create(design, [1], initialCounts: counts));
        }
    }

    [Fact]
    public void CancellationAndInvalidControlsStopBeforeTheFirstSweep()
    {
        var problem = SufficientStatistics.Create(Design([[1, 1]]), [2]);
        Assert.Throws<ArgumentNullException>("problem", () => MatrixIpf.Fit(null!));
        Assert.Throws<ArgumentNullException>("options", () => MatrixIpf.Fit(problem, null!, Token));
        Assert.Throws<ArgumentOutOfRangeException>("MaxSweeps", () =>
            MatrixIpf.Fit(problem, new IpfOptions { MaxSweeps = 0 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("Tolerance", () =>
            MatrixIpf.Fit(problem, new IpfOptions { Tolerance = double.NaN }, Token));
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => MatrixIpf.Fit(problem, new IpfOptions(), source.Token));
    }
}
