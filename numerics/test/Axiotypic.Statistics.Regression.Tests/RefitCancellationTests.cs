// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// Some of these tests need two workers at once. Parallel.For adds a second worker only when the thread pool has one
// free, so they must not share the pool with other tests.
[Collection(nameof(RefitCancellationTests))]
[CollectionDefinition(nameof(RefitCancellationTests), DisableParallelization = true)]
public sealed class RefitCancellationTests
{
    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void AStopDuringReducedFitsJoinsTheWorkersWithoutStartingFullFits(int workers, bool record)
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 0, 0, 1, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Poisson([3, 5, 4, 7, 6, 8]), Link.Log);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), token).GetFitOrThrow();
        var full = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
        const int replicates = 16;
        var small = record ? BootstrapRefits.Resolve(reduced, RefitPolicy.LibraryDefaults, null, replicates) : null;
        var large = record ? BootstrapRefits.Resolve(full, RefitPolicy.LibraryDefaults, null, replicates) : null;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        // Hold each first trial until all workers are inside their reduced fits.
        using var ready = new Barrier(workers, _ => stop.Cancel());
        var started = 0;
        var exited = 0;
        void Start(FitTrial trial)
        {
            if (Interlocked.Increment(ref started) <= workers)
            {
                Assert.Equal(FitTrial.Count, trial);
                Assert.True(ready.SignalAndWait(TimeSpan.FromSeconds(30), token));
                Interlocked.Increment(ref exited);
            }
        }

        var error = Assert.Throws<OperationCanceledException>(() => ParametricBootstrapTest.CompareCore(
            reduced, full, replicates, 14, workers, small, large, stop.Token, Start));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(workers, exited);
        Assert.Equal(workers, started);
        if (record)
        {
            Assert.All(small!.Replicates, Assert.Null);
            Assert.All(large!.Replicates, Assert.Null);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedRefitsObserveTheOuterTokenBeforePublishingARecord(bool record)
    {
        var fit = MixedFitExamples.All["binomial"]();
        var spec = fit.Specification;
        var capture = record ? BootstrapRefits.Resolve(fit, RefitPolicy.LibraryDefaults, null, 1) : null;
        var canceled = new CancellationToken(canceled: true);
        var error = Assert.Throws<OperationCanceledException>(() =>
            ParametricBootstrapTest.Refit(fit, spec.Response, spec.Offset, capture, 0, canceled));
        Assert.Equal(canceled, error.CancellationToken);
        Assert.Null(capture?.Replicates[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStopInsideAPairsOrDeleteOneFitLeavesItsRecordEmpty(bool deleteOne)
    {
        var fit = FitExamples.All["binomial offset"]();
        const int replicates = 4;
        var capture = BootstrapRefits.Resolve(fit, RefitPolicy.LibraryDefaults, null, replicates, fit.ObservationCount);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var trials = 0;
        void Start(FitTrial trial)
        {
            // The delete-one loop runs only after the last resampled fit has published its record.
            if (!deleteOne || capture.Replicates[^1] is not null)
            {
                trials++;
                stop.Cancel();
            }
        }

        var error = Assert.Throws<OperationCanceledException>(() => PairsBootstrap.ConfidenceIntervalsCore(
            fit, replicates, 55, null, 0.95, BootstrapIntervalMethod.BiasCorrectedAndAccelerated,
            AlternativeHypothesis.TwoSided, 1, capture, stop.Token, Start));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(1, trials);
        Assert.Equal(deleteOne ? replicates : 0, capture.Replicates.Count(r => r is not null));
        Assert.All(capture.Jackknife, Assert.Null);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AStopInsideARefitToBlocksStartsNoOtherRefit(int workers)
    {
        var fit = FitExamples.All["binomial offset"]();
        var months = CosineErrorTests.Months(fit.ObservationCount);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        // Hold each first trial until all workers are inside a refit.
        using var ready = new Barrier(workers, _ => stop.Cancel());
        var trials = 0;
        void Start(FitTrial trial)
        {
            Interlocked.Increment(ref trials);
            Assert.True(ready.SignalAndWait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        }

        var error = Assert.Throws<OperationCanceledException>(() => BlockBootstrap.ConfidenceIntervalsCore(
            fit, months, 2, 16, 55, null, 0.95, BootstrapIntervalMethod.Percentile, AlternativeHypothesis.TwoSided,
            workers, stop.Token, Start));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(workers, trials);

        var canceled = new CancellationToken(canceled: true);
        var before = Assert.Throws<OperationCanceledException>(
            () => BlockBootstrap.ConfidenceIntervals(fit, months, 2, 16, 55, cancellationToken: canceled));
        Assert.Equal(canceled, before.CancellationToken);
    }

    [Theory]
    [InlineData(65_536, 256, 1)]
    [InlineData(1_024, 2, 2)]
    [InlineData(1_024, 1_024, 1)]
    public void AStopAfterTheFirstSwapSkipsThe256thSwapAcrossBlocks(int rows, int width, int workers)
    {
        var blocks = Enumerable.Range(0, rows).Select(i => i / width).ToArray();
        AssertShuffleStops(blocks, workers, requestAt: 1, expectedSwaps: 255);
    }

    [Fact]
    public void AStopAfterTheLastSwapPreventsEvaluationOfAnExactPermutation() =>
        AssertShuffleStops([0, 0, 1, 1, 2, 2], 1, requestAt: 3, expectedSwaps: 3);

    private static void AssertShuffleStops(int[] blocks, int workers, int requestAt, int expectedSwaps)
    {
        var token = TestContext.Current.CancellationToken;
        // The Gaussian example in benchmarks/RefitCancellation/Cases.cs.
        var x = new double[blocks.Length];
        var y = new double[blocks.Length];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = (i % 5 - 2) / 4d;
            y[i] = Math.Round(4 * Math.Exp(0.4 * x[i] + 0.9 * Math.Sin(1.7 * (i / 5)) + 0.3 * Math.Cos(3.5 * i)));
        }

        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity);
        var reduced = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), token).GetFitOrThrow();
        const int permutations = 8;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var ready = new Barrier(workers, _ => stop.Cancel());
        var swaps = new int[permutations];
        void Observe(int index, PermutationStep step)
        {
            Assert.Equal(PermutationStep.Swapped, step);
            // Each permutation writes its own slot. Request a stop with all workers inside their first shuffle.
            if (++swaps[index] == requestAt)
            {
                Assert.True(ready.SignalAndWait(TimeSpan.FromSeconds(30), token));
            }
        }

        var canceled = new CancellationToken(canceled: true);
        var before = Assert.Throws<OperationCanceledException>(() =>
            RegressionPermutationTest.Compare(reduced, spec, permutations, 17, blocks,
                maxDegreeOfParallelism: workers, cancellationToken: canceled));
        Assert.Equal(canceled, before.CancellationToken);

        var during = Assert.Throws<OperationCanceledException>(() =>
            RegressionPermutationTest.CompareCore(reduced, spec, permutations, 17, blocks,
                PermutationScheme.ExchangeableResponses, workers, stop.Token, observe: Observe));
        Assert.Equal(stop.Token, during.CancellationToken);
        Assert.Equal(Enumerable.Repeat(expectedSwaps, workers), swaps.Where(count => count > 0));
    }

    [Theory]
    [InlineData(PermutationScheme.ExchangeableResponses)]
    [InlineData(PermutationScheme.FreedmanLane)]
    public void AStopDuringTheReducedPermutationSolvePreventsTheFullSolve(PermutationScheme scheme)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 0, 0, 1, 1, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1, 2, 3, 4, 5, 6]), Link.Identity);
        var reduced = GeneralizedLinearModel.FitGaussian(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var solves = 0;
        var error = Assert.Throws<OperationCanceledException>(() =>
            RegressionPermutationTest.CompareCore(reduced, spec, 720, 17, default, scheme, 1, stop.Token, () =>
            {
                solves++;
                stop.Cancel();
            }));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(1, solves);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(-1)]
    public void AFailureThatNoReplicateHandlesReachesTheCallerUnwrapped(int workers)
    {
        // A replicate handles errors of arithmetic. A lack of memory says nothing about the data, so it stops the run.
        static void Fail() => throw new InsufficientMemoryException();
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0d, 0, 0, 1, 1, 1]).Build();
        var counts = new RegressionSpec(design, Response.Poisson([3, 5, 4, 7, 6, 8]), Link.Log);
        var full = GeneralizedLinearModel.Fit(counts, token).GetFitOrThrow();
        var reduced = GeneralizedLinearModel.Fit(counts.Without(design.Schema.Term("x")), token).GetFitOrThrow();
        Assert.Throws<InsufficientMemoryException>(() => ParametricBootstrapTest.CompareCore(
            reduced, full, 16, 14, workers, null, null, token, _ => Fail()));
        Assert.Throws<InsufficientMemoryException>(() => PairsBootstrap.ConfidenceIntervalsCore(
            full, 16, 14, null, 0.95, BootstrapIntervalMethod.Percentile, AlternativeHypothesis.TwoSided, workers, null,
            token, _ => Fail()));
        Assert.Throws<InsufficientMemoryException>(() => BlockBootstrap.ConfidenceIntervalsCore(
            full, CosineErrorTests.Months(6), 2, 16, 14, null, 0.95, BootstrapIntervalMethod.Percentile,
            AlternativeHypothesis.TwoSided, workers, token, _ => Fail()));

        var values = new RegressionSpec(design, Response.Gaussian([1, 2, 3, 4, 5, 6]), Link.Identity);
        var line = GeneralizedLinearModel.FitGaussian(values.Without(design.Schema.Term("x"))).GetFitOrThrow();
        Assert.Throws<InsufficientMemoryException>(() => RegressionPermutationTest.CompareCore(
            line, values, 720, 17, default, PermutationScheme.ExchangeableResponses, workers, token, Fail));
    }
}
