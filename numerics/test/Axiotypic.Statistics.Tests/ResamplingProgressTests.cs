// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics;

[Collection(nameof(SeededResamplingTests))]
public sealed class ResamplingProgressTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ExactCountsUseAssignmentsAndSampledCountsUseTheBudget(int workers)
    {
        double[] x = [1, 2];
        double[] y = [3, 4];
        static double Difference(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => Stats.Mean(a) - Stats.Mean(b);
        static double Product(ReadOnlySpan<double> a, ReadOnlySpan<double> b) => a[0] * b[0] + a[1] * b[1];

        // Six choices for the first group, four choices of swaps and two orders of y.
        foreach (var budget in new[] { 1, 100 })
        {
            var groups = new ResamplingProgress();
            var swaps = new ResamplingProgress();
            var orders = new ResamplingProgress();
            var independent = PermutationTest.TwoSample(x, y, Difference, groups, budget, 42, workers,
                cancellationToken: Token);
            var paired = PermutationTest.Paired(x, y, Difference, swaps, budget, 42, workers, cancellationToken: Token);
            var pairings = PermutationTest.Pairings(x, y, Product, orders, budget, 42, workers, cancellationToken: Token);
            Check(independent, groups, 6);
            Check(paired, swaps, 4);
            Check(pairings, orders, 2);
            Assert.Equal(PermutationTest.TwoSample(x, y, Difference, budget, 42, 1, cancellationToken: Token), independent);
            Assert.Equal(PermutationTest.Paired(x, y, Difference, budget, 42, 1, cancellationToken: Token), paired);
            Assert.Equal(PermutationTest.Pairings(x, y, Product, budget, 42, 1, cancellationToken: Token), pairings);

            // The observed difference is the smallest. Only one exact assignment reaches each extreme.
            Assert.Equal(budget == 1 ? 1 : 2.0 / 6, independent.PValue);
            Assert.Equal(budget == 1 ? 1 : 2.0 / 4, paired.PValue);

            void Check(PermutationTestResult result, ResamplingProgress progress, int assignments)
            {
                var count = Math.Min(budget, assignments);
                Assert.Equal(budget >= assignments, result.IsExact);
                Assert.Equal(count, result.Permutations);
                Assert.Equal(new ResamplingSnapshot(count, count, false), progress.Read());
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void BootstrapCountsExcludeTheEstimateAndDeleteOneValues(int workers)
    {
        double[] sample = [3, 1, -5, 3, 12, 2, 9, 17, 39];
        const int Draws = 101;
        var means = new ResamplingProgress();
        Assert.Equal(Bootstrap.Mean(sample, Draws, 7, 1, Token), Bootstrap.Mean(sample, means, Draws, 7, workers, Token));
        Assert.Equal(new ResamplingSnapshot(Draws, Draws, false), means.Read());

        foreach (var method in Enum.GetValues<BootstrapIntervalMethod>())
        {
            var progress = new ResamplingProgress();
            var omitted = 0;
            double Statistic(ReadOnlySpan<double> values)
            {
                if (values.Length < sample.Length)
                {
                    Assert.Equal(new ResamplingSnapshot(Draws, Draws, true), progress.Read());
                    Interlocked.Increment(ref omitted);
                }

                return Stats.Mean(values);
            }

            var expected = Bootstrap.ConfidenceInterval(sample, Stats.Mean, Draws, 7, 1, method: method,
                cancellationToken: Token);
            var result = Bootstrap.ConfidenceInterval(sample, Statistic, progress, Draws, 7, workers, method: method,
                cancellationToken: Token);
            Assert.Equal(expected, result);
            Assert.Equal(method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated ? sample.Length : 0, omitted);
            Assert.Equal(new ResamplingSnapshot(Draws, Draws, true), progress.Read());
        }
    }

    [Fact]
    public async Task AReaderCanSkipUpdatesWhileOneReplicateWaits()
    {
        var token = Token;
        double[] sample = [1, 3, 7, 19];
        const int Draws = 1_000;
        var progress = new ResamplingProgress();
        ResamplingSnapshot? early = null;
        using var resume = new ManualResetEventSlim();
        var calls = 0;
        double Statistic(ReadOnlySpan<double> values)
        {
            var call = Interlocked.Increment(ref calls);
            if (call == 1)
            {
                Assert.True(resume.Wait(TimeSpan.FromSeconds(30), token));
            }
            else if (call == 3)
            {
                // This worker has finished one replicate, even though the first one to start is still running.
                early = progress.Read();
                resume.Set();
            }

            return Stats.Mean(values);
        }

        // The second worker needs a thread from the pool. Give it the thread of this test: run the first worker on a
        // thread outside the pool, and await the result.
        var result = await Task.Factory.StartNew(
            () => Bootstrap.Replicates(sample, Statistic, progress, Draws, 811, 2, token), token,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(true);
        Assert.Equal(new ResamplingSnapshot(1, Draws, false), early);
        Assert.Equal(Bootstrap.Replicates(sample, Stats.Mean, Draws, 811, 1, token), result);
        Assert.Equal(new ResamplingSnapshot(Draws, Draws, false), progress.Read());
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(1, 100)]
    [InlineData(3, 4)]
    [InlineData(3, 100)]
    public void CancellationCountsEveryReturnedValueAndWaitsForWorkers(int workers, int stop)
    {
        double[] sample = [1, 3, 7];
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new ResamplingProgress();
        var calls = 0;
        var active = 0;
        double Statistic(ReadOnlySpan<double> values)
        {
            Interlocked.Increment(ref active);
            try
            {
                if (Interlocked.Increment(ref calls) == stop)
                {
                    source.Cancel();
                }

                return values[0];
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        }

        var error = Assert.Throws<OperationCanceledException>(() =>
            Bootstrap.Replicates(sample, Statistic, progress, 100, 7, workers, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(0, active);
        Assert.InRange(calls, stop, workers == 1 ? stop : 100);
        Assert.Equal(new ResamplingSnapshot(calls, 100, false), progress.Read());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void TheLastAssignmentCanCancelAnExactTest(int workers)
    {
        double[] x = [1, 2];
        double[] y = [3, 4];
        var progress = new ResamplingProgress();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var calls = 0;
        double Difference(ReadOnlySpan<double> a, ReadOnlySpan<double> b)
        {
            // One observed statistic and four assignments. The last assignment throws before it returns a value.
            if (Interlocked.Increment(ref calls) == 5)
            {
                source.Cancel();
                source.Token.ThrowIfCancellationRequested();
            }

            return Stats.Mean(a) - Stats.Mean(b);
        }

        var error = Assert.Throws<OperationCanceledException>(() =>
            PermutationTest.Paired(x, y, Difference, progress, 100, 42, workers, cancellationToken: source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal(new ResamplingSnapshot(3, 4, false), progress.Read());
    }

    [Fact]
    public async Task AnEarlierReplicateCheckingTheTokenCannotHideAnotherWorkersFailure()
    {
        double[] sample = [0.3, 8.1, 1.7, 5.2, 2.9, -1.4, 11.6, 7.3, 6.8, 3.5, 17.1];
        var first = Bootstrap.Replicates(sample, Stats.Mean, 1, 7, 1, Token)[0];
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var both = new Barrier(2);
        var failure = new FormatException("Failed to compute the statistic.");
        var active = 0;
        double Statistic(ReadOnlySpan<double> values)
        {
            Interlocked.Increment(ref active);
            try
            {
                if (!both.SignalAndWait(TimeSpan.FromSeconds(30), Token))
                {
                    throw new TimeoutException();
                }

                source.Cancel();
                if (Stats.Mean(values) == first)
                {
                    source.Token.ThrowIfCancellationRequested();
                }

                throw failure;
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        }

        var progress = new ResamplingProgress();

        // Give the thread of this test to the second worker, as above.
        var error = await Assert.ThrowsAsync<FormatException>(() => Task.Factory.StartNew(
            () => Bootstrap.Replicates(sample, Statistic, progress, 600, 7, 2, source.Token), Token,
            TaskCreationOptions.LongRunning, TaskScheduler.Default)).ConfigureAwait(true);
        Assert.Same(failure, error);
        Assert.Equal(0, active);
        Assert.Equal(new ResamplingSnapshot(0, 600, false), progress.Read());
    }

    [Fact]
    public void FailedValidationLeavesTheMonitorAvailableAndZeroDrawsUseIt()
    {
        double[] sample = [1, 2, 3];
        var progress = new ResamplingProgress();
        Assert.Throws<ArgumentOutOfRangeException>(() => Bootstrap.Mean(sample, progress, -1, 7, 2, Token));
        Assert.Throws<OperationCanceledException>(() =>
            Bootstrap.Mean(sample, progress, 10, 7, 2, new CancellationToken(true)));
        Assert.Equal(default, progress.Read());
        Assert.Empty(Bootstrap.Mean(sample, progress, 0, 7, 2, Token));
        Assert.Equal(new ResamplingSnapshot(0, 0, false), progress.Read());
        Assert.Throws<InvalidOperationException>(() =>
            Bootstrap.Replicates(sample, _ => throw new FormatException(), progress, 1, 7, 2, Token));
    }

    [Fact]
    public void TensorAndSeriesCallsPassThroughTheMonitor()
    {
        double[] values = [1, 9, 2, 7, 3, 8];
        var tensor = new ReadOnlyTensorSpan<double>(values, [3], [2]);
        var series = Series.Create(new double[] { 1, 2, 3 });
        var draws = new ResamplingProgress();
        var permutations = new ResamplingProgress();
        Assert.Equal(Bootstrap.Replicates(series, Stats.Mean, 20, 7, 1, Token),
            Bootstrap.Replicates(tensor, Stats.Mean, draws, 20, 7, 2, Token));
        Assert.Equal(new ResamplingSnapshot(20, 20, false), draws.Read());
        var result = PermutationTest.Pairings(series, series, Stats.PearsonCorrelation, permutations, 20, 7, 2,
            cancellationToken: Token);
        Assert.True(result.IsExact);
        Assert.Equal(new ResamplingSnapshot(6, 6, false), permutations.Read());
    }
}
