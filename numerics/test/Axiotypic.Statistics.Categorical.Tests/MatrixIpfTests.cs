// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class MatrixIpfTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C09TwelveIndicatorColumnsReproduceTheFirstSweepAndTheGroupedFit()
    {
        var (axes, margins) = IpfTests.Injury();
        var problem = Pairs(axes, margins);
        var failure = Failure(MatrixIpf.Fit(problem, new IpfOptions { MaxSweeps = 1 }, Token), MatrixFitError.NotConverged);
        Assert.Equal(MatrixIpfMethod.IndicatorUpdates, failure.Method);
        var last = Assert.IsType<SweepDiagnostics>(failure.Diagnostics);
        Assert.Equal(1, last.Sweeps);
        Assert.Equal(2, last.WorstMargin);
        Near(3783285825.0 / 1578054197, last.MaximumMarginError);
        Near(3783285825.0 / 1578054197 / 51, last.MaximumScaledMarginError);
        Near(848540.0 / 72431, last.SmallestFittedCount);

        var fit = RegularFit(MatrixIpf.Fit(problem));
        Assert.Same(problem, fit.Problem);
        Assert.Equal(MatrixIpfMethod.IndicatorUpdates, fit.Method);
        Assert.Equal(7, fit.Rank);
        Assert.Equal(1, fit.DegreesOfFreedom);
        Check([44, 11, 36, 27, 34, 17, 26, 39], fit.FittedCounts);
        var grouped = IpfTests.Regular(Ipf.Fit(MarginProblem.Create(axes, margins)));
        Check(grouped.FittedCounts, fit.FittedCounts);
        Check(grouped.Diagnostics.ScaledErrors, fit.Diagnostics.ScaledErrors);
        double[] severe = [0.2, 3.0 / 7, 1.0 / 3, 0.6];
        for (var i = 0; i < 4; i++)
            Near(severe[i], fit.FittedCounts[(2 * i) + 1] / margins[0].Counts[i]);
    }

    [Fact]
    public void C12TheSamePairTotalsDetermineTheSameFitForBothCompletions()
    {
        var (axes, margins, expected, completions) = IpfTests.Completions();
        var problem = Pairs(axes, margins);
        var fit = RegularFit(MatrixIpf.Fit(problem));
        Assert.Equal(14, fit.Rank);
        Check(expected, fit.FittedCounts);
        foreach (var (counts, _) in completions)
        {
            for (var j = 0; j < problem.Targets.Length; j++)
            {
                var total = 0.0;
                for (var i = 0; i < counts.Length; i++)
                    total += counts[i] * problem.Design[i, j];
                Assert.Equal(problem.Targets[j], total);
            }
        }

        var inconsistent = problem.Targets.ToArray();
        inconsistent[0]++;
        inconsistent[1]--;
        Failure(MatrixIpf.Fit(SufficientStatistics.Create(problem.Design, inconsistent)), MatrixFitError.IncompatibleTargets);
    }

    [Fact]
    public void C35TheUniformAssociationScoreMatchesPoissonScoringInAnyUnits()
    {
        // The means are 4 × 2^(row score × column score). Two opposite second differences leave every total unchanged.
        double[] expected = [8, 4, 2, 1, 4, 4, 4, 4, 2, 4, 8, 16];
        int[] counts = [9, 2, 3, 1, 3, 6, 3, 4, 2, 4, 8, 16];
        var terms = new double[][]
        {
            [1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0],
            [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1],
            [1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0],
            [0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0],
            [0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0],
            [1, 0, -1, -2, 0, 0, 0, 0, -1, 0, 1, 2]
        };
        double[] totals = [15, 30, 14, 12, 14, 42];
        var spec = new RegressionSpec(Design(terms, intercept: true), Response.Poisson(counts), Link.Log);
        var poisson = GeneralizedLinearModel.FitPoisson(spec, Token).GetFitOrThrow();
        Check(expected, poisson.FittedValues);

        foreach (var scale in new[] { 1, -3, 1e-250, -1e250 })
        {
            int[] order = scale == 1 ? [0, 1, 2, 3, 4, 5] : [5, 4, 3, 2, 1, 0, 5];
            var columns = order.Select(j => j == 5 ? terms[j].Select(x => x * scale).ToArray() : terms[j]).ToArray();
            var design = Design(columns, intercept: true);
            double[] targets = [61, .. order.Select(j => j == 5 ? totals[j] * scale : totals[j])];
            var fit = RegularFit(MatrixIpf.Fit(SufficientStatistics.Create(design, targets)));
            Assert.Equal(MatrixIpfMethod.CoordinateSolve, fit.Method);
            Assert.Equal(7, fit.Rank);
            Check(poisson.FittedValues, fit.FittedCounts);
            Check(expected, fit.FittedCounts);
        }
    }

    [Fact]
    public void C35AllPairsHaveRankTenWithEitherIndicatorsOrSignedContrasts()
    {
        TableAxis[] axes = [IpfTests.Axis("a", 2), IpfTests.Axis("b", 3), IpfTests.Axis("c", 2)];
        // Outer product of (1, 2), (1, 2, 3) and (2, 3). Add alternating ones on the first two levels of b.
        double[] expected = [2, 3, 4, 6, 6, 9, 4, 6, 8, 12, 12, 18];
        var cells = CountTable.Create(axes, [3, 2, 3, 7, 6, 9, 3, 7, 9, 11, 12, 18]);
        var problem = Pairs(axes, [cells.Project(axes[0], axes[1]), cells.Project(axes[0], axes[2]),
            cells.Project(axes[1], axes[2])]);
        var indicators = RegularFit(MatrixIpf.Fit(problem));
        Assert.Equal(10, indicators.Rank);
        Check(expected, indicators.FittedCounts);

        var design = new DesignMatrixBuilder(12).Intercept()
            .Continuous<double>("a", [-1, -1, -1, -1, -1, -1, 1, 1, 1, 1, 1, 1])
            .Continuous<double>("b1", [1, 1, 0, 0, -1, -1, 1, 1, 0, 0, -1, -1])
            .Continuous<double>("b2", [0, 0, 1, 1, -1, -1, 0, 0, 1, 1, -1, -1])
            .Continuous<double>("c", [-1, 1, -1, 1, -1, 1, -1, 1, -1, 1, -1, 1])
            .Interaction("a", "b1").Interaction("a", "b2").Interaction("a", "c")
            .Interaction("b1", "c").Interaction("b2", "c").Build();
        var signed = RegularFit(MatrixIpf.Fit(SufficientStatistics.Create(design, [90, 30, -30, -15, 18, -10, -5, 6, -6, -3])));
        Assert.Equal(10, signed.Rank);
        Check(expected, signed.FittedCounts);
    }

    [Fact]
    public void C35UnorderedPairsCountBothRatingsAndUseTwiceTheExposureOffTheDiagonal()
    {
        // With independent ratings in proportions 1:2:3, 36 pairs give 12, 24 and 36 occurrences of each level.
        var design = Design([[2, 1, 1, 0, 0, 0], [0, 1, 0, 2, 1, 0], [0, 0, 1, 0, 1, 2]]);
        var offset = Offset.LogExposure([1, 2, 2, 1, 2, 1]);
        var fit = RegularFit(MatrixIpf.Fit(SufficientStatistics.Create(design, [12, 24, 36], offset)));
        Assert.Equal(MatrixIpfMethod.CoordinateSolve, fit.Method);
        Assert.Equal(3, fit.Rank);
        Check([1, 4, 6, 4, 12, 9], fit.FittedCounts);
    }

    [Theory]
    [InlineData(-2, -1000)]
    [InlineData(0, 1000)]
    [InlineData(2, 0)]
    public void AContrastCanHaveEitherSignOrZeroAndTheOffsetCanExceedTheExponentialRange(double target, double shift)
    {
        var design = Design([[-1, 1]]);
        var problem = SufficientStatistics.Create(design, [target], Offset.Fixed([-shift, shift]));
        var fit = RegularFit(MatrixIpf.Fit(problem));
        // The product is one and the difference is the target.
        var half = target / 2;
        Check([Math.Sqrt(1 + (half * half)) - half, Math.Sqrt(1 + (half * half)) + half], fit.FittedCounts);
    }

    [Fact]
    public void ARedundantContrastWithAZeroTotalLeavesTheFitUnchanged()
    {
        double[] a = [0, 1, -1];
        double[] b = [1, 3, -4];
        var independent = SufficientStatistics.Create(Design([a, b], intercept: true), [3, 0, 0]);
        var design = Design([a, b, [1, 4, -5]], intercept: true);
        var redundant = SufficientStatistics.Create(design, [3, 0, 0, 0]);
        var expected = RegularFit(MatrixIpf.Fit(independent));
        Check([1, 1, 1], expected.FittedCounts);
        var fit = RegularFit(MatrixIpf.Fit(redundant));
        Assert.Equal(3, fit.Rank);
        Check(expected.FittedCounts, fit.FittedCounts);

        // The last column is a + b. A large intercept total cannot excuse a discrepancy in this relation.
        var conflicting = SufficientStatistics.Create(design, [1e30, 0, 0, 0.001]);
        Failure(MatrixIpf.Fit(conflicting), MatrixFitError.IncompatibleTargets);
    }

    [Theory]
    [InlineData(62, 56, 3, 59)]
    [InlineData(62, -56, 59, 3)]
    [InlineData(34, 32, 1, 33)]
    public void AStalledNewtonStepStillMatchesTheSumAndDifference(double total, double difference, double first, double second)
    {
        var design = Design([[-1, 1]], intercept: true);
        var problem = SufficientStatistics.Create(design, [total, difference]);
        Check([first, second], RegularFit(MatrixIpf.Fit(problem)).FittedCounts);
    }

    [Theory]
    [InlineData(1e20)]
    [InlineData(-1e20)]
    public void ALargeOffsetAlongAColumnPreservesTheRelationBetweenMeans(double shift)
    {
        // The offset is a multiple of column two. Both totals are two and the first mean is the product of the others.
        var design = Design([[1, 1, 0], [1, 0, 1]]);
        var offset = Offset.Fixed([shift, 0, shift]);
        var explicitStart = SufficientStatistics.Create(design, [2, 2], offset, [1, 1, 1]);
        var expected = RegularFit(MatrixIpf.Fit(explicitStart));
        Check([1, 1, 1], expected.FittedCounts);
        var problem = SufficientStatistics.Create(design, [2, 2], offset);
        Check(expected.FittedCounts, RegularFit(MatrixIpf.Fit(problem)).FittedCounts);

        // A component outside the design must survive removal of the large shift.
        var exposure = Offset.Fixed([shift, Math.Log(2), shift]);
        var shifted = SufficientStatistics.Create(design, [3, 2], exposure);
        Check([1, 2, 1], RegularFit(MatrixIpf.Fit(shifted)).FittedCounts);
    }

    [Fact]
    public void FiniteLogUpdatesRecoverAfterAnIntermediateCountOverflows()
    {
        // Both contrasts force equality. Their sums are zero, so the product of the three means stays one.
        var design = Design([[1, -1, 0], [1, 0, -1]]);
        var problem = SufficientStatistics.Create(design, [0, 0], Offset.Fixed([1000, 1000, -2000]));
        var fit = RegularFit(MatrixIpf.Fit(problem));
        Check([1, 1, 1], fit.FittedCounts);
        Assert.True(double.IsPositiveInfinity(fit.Diagnostics.ScaledErrors[0]));
        Assert.True(double.IsFinite(fit.Diagnostics.ScaledErrors[1]));
        var capped = Failure(MatrixIpf.Fit(problem, new IpfOptions { MaxSweeps = 1 }, Token), MatrixFitError.NumericalFailure);
        Assert.Equal(1, capped.Diagnostics!.Sweeps);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ALongColumnPreservesAnAlreadySolvedTotal(double score)
    {
        // After removing the largest log exposure, the sum is 1 + 100,000 × 0.1.
        var exposures = Enumerable.Repeat(1.0, 100_001).ToArray();
        exposures[0] = 10;
        var design = Design([[.. Enumerable.Repeat(score, exposures.Length)]]);
        var problem = SufficientStatistics.Create(design, [100_010 * score], Offset.LogExposure(exposures));
        var fit = RegularFit(MatrixIpf.Fit(problem, new IpfOptions { MaxSweeps = 1 }, Token));
        Assert.Equal(1, fit.Diagnostics.Sweeps);
        Near(10, fit.FittedCounts[0]);
        Near(1, fit.FittedCounts[^1]);
    }

    [Fact]
    public void AFlatInitialScoreUsesTheBracketWhenNewtonWouldOvershoot()
    {
        // The first row supplies one unit of the target but almost no slope. The second needs a step of 1000.
        var design = Design([[1e-300, 1]]);
        var problem = SufficientStatistics.Create(design, [2], Offset.Fixed([Math.Log(1e300), -1000]));
        var fit = RegularFit(MatrixIpf.Fit(problem));
        Assert.Equal(1, fit.Diagnostics.Sweeps);
        Check([1e300, 1], fit.FittedCounts);
    }

    [Fact]
    public void AZeroColumnHasNoEffectAndTheOffsetFixesRowsOutsideEveryColumn()
    {
        var design = Design([[0, 0, 0], [1, 1, 0]]);
        var problem = SufficientStatistics.Create(design, [0, 8], Offset.Fixed([2000, 2000, Math.Log(7)]));
        var fit = RegularFit(MatrixIpf.Fit(problem));
        Assert.Equal(1, fit.Rank);
        Check([4, 4, 7], fit.FittedCounts);
        var empty = RegularFit(MatrixIpf.Fit(SufficientStatistics.Create(Design([[0, 0]]), [0])));
        Assert.Equal(0, empty.Rank);
        Check([1, 1], empty.FittedCounts);
    }

    private static SufficientStatistics Pairs(TableAxis[] axes, CountTable[] margins)
    {
        var problem = MarginProblem.Create(axes, margins);
        var rows = Enumerable.Range(0, problem.PossibleCells);
        var columns = new List<double[]>();
        var totals = new List<double>();
        for (var m = 0; m < margins.Length; m++)
        {
            for (var cell = 0; cell < margins[m].Counts.Length; cell++)
            {
                columns.Add([.. rows.Select(row => problem.Locate(m, row) == cell ? 1.0 : 0.0)]);
                totals.Add(margins[m].Counts[cell]);
            }
        }

        return SufficientStatistics.Create(Design([.. columns]), [.. totals]);
    }

    internal static DesignMatrix Design(double[][] columns, bool intercept = false)
    {
        var builder = new DesignMatrixBuilder(columns[0].Length);
        if (intercept)
            builder.Intercept();
        for (var j = 0; j < columns.Length; j++)
            builder.Continuous<double>($"x{j}", columns[j]);
        return builder.Build();
    }

    internal static MatrixFitResult.Regular RegularFit(MatrixFitResult result)
    {
        var fit = Assert.IsType<MatrixFitResult.Regular>(result);
        var diagnostics = fit.Diagnostics;
        Assert.InRange(diagnostics.MaximumScaledMarginError, 0, fit.Options.Tolerance);
        Assert.Equal(diagnostics.MaximumScaledMarginError, diagnostics.ScaledErrors[^1]);
        Assert.True(diagnostics.SmallestFittedCount > diagnostics.LargestCorrection);
        return fit;
    }

    internal static MatrixFitResult.Failure Failure(MatrixFitResult result, MatrixFitError error)
    {
        var failure = Assert.IsType<MatrixFitResult.Failure>(result);
        Assert.Equal(error, failure.Error);
        return failure;
    }

    internal static void Check(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
            Near(expected[i], actual[i]);
    }
}
