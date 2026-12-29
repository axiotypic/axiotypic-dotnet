// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

public sealed class ShapProgressTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0, 1, 28)]
    [InlineData(7, 1, 116)]
    [InlineData(7, 3, 116)]
    public void CountsMatchThePredictorAndObservationPreservesEveryBit(int pairs, int workers, long batches)
    {
        var reference = Tensor.Create<double>([0, 0, 0, 0, 1, 2, 3, 4, -1, 2, 1, -2], [3, 4]);
        var rows = Tensor.Create<double>([2, 4, -1, 3, -2, 1, 4, 2], [2, 4]);
        int[][] groups = [[0, 1], [2], [3]];
        var progress = new ShapProgress();
        var expected = Run(null, workers);
        var result = Run(progress, workers);

        Assert.Equal(new ShapSnapshot(batches, batches, 2 * pairs, 2 * pairs), progress.Read());
        Assert.Equal(expected.EvaluationCount, result.EvaluationCount);
        Assert.Equal(expected.BatchCount, result.BatchCount);
        Assert.Equal(BitConverter.DoubleToInt64Bits(expected.BaseValue), BitConverter.DoubleToInt64Bits(result.BaseValue));
        SameBits(expected.Predictions, result.Predictions);
        for (var row = 0; row < 2; row++)
        {
            SameBits(expected.GetValues(row), result.GetValues(row));
            SameBits(expected.GetStandardErrors(row), result.GetStandardErrors(row));
        }

        ShapResult Run(ShapProgress? monitor, int parallelism)
        {
            var model = new TestRegressor(4, x => (x[0] - x[1]) * x[2] * x[3]);
            var limits = new ShapLimits { MaxBatchRows = 2, Progress = monitor };
            var run = pairs == 0
                ? Shap.Exact(model, reference, rows, groups, limits, Token)
                : Shap.Permutation(model, reference, rows, pairs, 42, groups, limits, parallelism, Token);
            Assert.Equal(batches, model.Batches.Count);
            Assert.Equal(batches, run.BatchCount);
            Assert.Equal(run.EvaluationCount, model.Batches.Sum());
            Assert.All(model.Batches, size => Assert.InRange(size, 1, 2));
            return run;
        }
    }

    [Fact]
    public async Task ASlowReaderCanSkipFromTheFirstPairToTheFinalCounts()
    {
        var token = Token;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        var x = Tensor.Create<double>([1, 2, 3], [1, 3]);
        var progress = new ShapProgress();
        var limits = new ShapLimits { Progress = progress };
        var calls = 0;
        var model = new TestRegressor(3, row =>
        {
            // The reference and query take two calls. Each pair takes four more.
            if (++calls == 7)
            {
                entered.SetResult();
                Assert.True(resume.Wait(TimeSpan.FromSeconds(30), token));
            }

            return row[0];
        });

        var work = Task.Run(() => Shap.Permutation(model, x, x, 1000, 42, limits: limits, cancellationToken: token), token);
        ShapSnapshot early;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), token).ConfigureAwait(true);
            early = progress.Read();
        }
        finally
        {
            resume.Set();
        }

        var result = await work.ConfigureAwait(true);
        Assert.Equal(new ShapSnapshot(6, 4002, 1, 1000), early);
        Assert.Equal(new ShapSnapshot(4002, 4002, 1000, 1000), progress.Read());
        Assert.Equal(result.BatchCount, progress.Read().CompletedBatches);
        Assert.Throws<InvalidOperationException>(() => Shap.Exact(model, x, x, limits: limits, cancellationToken: Token));
        Assert.Equal(4002, calls);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(5, 1)]
    [InlineData(5, 3)]
    public void CancellationInsidePredictionStopsEachWorkerAndKeepsOnlyCompletedBatches(int pairs, int workers)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new ShapProgress();
        var limits = new ShapLimits { Progress = progress };
        var x = Tensor.Create<double>([1, 2, 3], [1, 3]);
        var calls = 0;
        var stopping = new HashSet<int>();
        var model = new TestRegressor(3, row =>
        {
            if (Interlocked.Increment(ref calls) > 2)
            {
                lock (stopping)
                {
                    Assert.True(stopping.Add(Environment.CurrentManagedThreadId));
                }

                source.Cancel();
            }

            return row[0];
        });

        var error = Assert.Throws<OperationCanceledException>(() => pairs == 0
            ? Shap.Exact(model, x, x, limits: limits, cancellationToken: source.Token)
            : Shap.Permutation(model, x, x, pairs, 42, limits: limits, maxDegreeOfParallelism: workers,
                cancellationToken: source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.InRange(calls, 3, 2 + workers);
        Assert.Equal(calls, model.Batches.Count);
        Assert.Equal(new ShapSnapshot(2, pairs == 0 ? 8 : 22, 0, pairs), progress.Read());
    }

    [Fact]
    public void ARejectedRequestLeavesTheMonitorUnusedAndAFailedPredictionDoesNotCount()
    {
        var x = Tensor.Create<double>([1, 2], [1, 2]);
        var progress = new ShapProgress();
        var limits = new ShapLimits { Progress = progress };
        var calls = 0;
        var model = new TestRegressor(2, row =>
            Interlocked.Increment(ref calls) == 3 ? throw new InvalidDataException() : row[0]);
        Assert.Throws<OperationCanceledException>(() =>
            Shap.Exact(model, x, x, limits: limits, cancellationToken: new CancellationToken(true)));
        Assert.Throws<NotSupportedException>(() =>
            Shap.Exact(model, x, x, limits: limits with { MaxEvaluations = 3 }, cancellationToken: Token));
        Assert.Equal(default, progress.Read());
        Assert.Empty(model.Batches);
        Assert.Throws<InvalidDataException>(() =>
            Shap.Permutation(model, x, x, 4, 42, limits: limits, maxDegreeOfParallelism: 2, cancellationToken: Token));
        Assert.Equal(calls - 1, progress.Read().CompletedBatches);
        Assert.Equal(10, progress.Read().TotalBatches);
    }

    [Fact]
    public void OneInputResolvesEveryPairForEachQueryWithoutExtraCalls()
    {
        var x = Tensor.Create<double>([1, 2, 3, 4], [2, 2]);
        var progress = new ShapProgress();
        var model = new TestRegressor(2, row => row[0]);
        var limits = new ShapLimits { Progress = progress, MaxEvaluations = 4 };
        Shap.Permutation(model, x, x, int.MaxValue, 42, [[0, 1]], limits, 3, Token);
        Assert.Equal([2, 1, 1], model.Batches);
        Assert.Equal(new ShapSnapshot(3, 3, 2L * int.MaxValue, 2L * int.MaxValue), progress.Read());
    }

    private static void SameBits(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(BitConverter.DoubleToInt64Bits(expected[i]), BitConverter.DoubleToInt64Bits(actual[i]));
        }
    }
}
