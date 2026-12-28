// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Bayesian.Comparison;

namespace Axiotypic.Bayesian.Sampling;

[Collection(nameof(NutsSamplerTests))]
public sealed class SamplingOperationTests
{
    private static (Task<SamplingRun> Completion, Func<ProgressSnapshot> Read) Start(bool operation, ILogDensity target,
        NutsOptions options, double[][]? starts, CancellationToken token)
    {
        if (operation)
        {
            var run = SamplingOperation.Start(target, options, starts, token);
            return (run.Completion, run.ReadProgress);
        }

        var monitor = new NutsProgress(options.Chains);
        return (CompletionTrial.Schedule(target, options, monitor, starts, token), monitor.Read);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public async Task SlowAndAbsentReadersPreserveEveryChainAndRecord(bool operation, int workers)
    {
        var token = TestContext.Current.CancellationToken;
        var target = Target.Gaussian(rotated: true).Model;
        var options = Fit.Options(846) with { Chains = 2, MaxDegreeOfParallelism = workers, Warmup = 120, Draws = 73 };
        var control = NutsSampler.SampleRecorded(target, options, cancellationToken: token);
        Assert.True(control.Succeeded);
        foreach (var poll in new[] { false, true })
        {
            var (completion, read) = Start(operation, target, options, null, token);
            var prior = new long[options.Chains];
            while (poll && !completion.IsCompleted)
            {
                var snapshot = read();
                for (var i = 0; i < prior.Length; i++)
                {
                    Assert.True(snapshot.Chains[i].Sequence >= prior[i]);
                    prior[i] = snapshot.Chains[i].Sequence;
                }

                await Task.Delay(5, token).ConfigureAwait(true);
            }

            var result = await completion.ConfigureAwait(true);
            Assert.True(result.Succeeded);
            Assert.True(Fit.SameChains(control.Sample, result.Sample));
            Assert.Equal(Save(control), Save(result));
            var final = read();
            Assert.Equal(ProgressStatus.Completed, final.Status);
            Assert.Equal(options.Chains, final.Chains.Length);
            Assert.All(final.Chains, chain =>
            {
                Assert.Equal(ChainPhase.Completed, chain.Phase);
                Assert.Equal(options.Warmup, chain.Warmup);
                Assert.Equal(options.Draws, chain.Retained);
            });
        }

        static byte[] Save(SamplingRun run)
        {
            using var file = new MemoryStream();
            run.Record.Save(file);
            return file.ToArray();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QueuingTakesACopyBeforeReturningToTheCaller(bool operation)
    {
        var token = TestContext.Current.CancellationToken;
        using var release = new ManualResetEventSlim();
        var target = new Density { BeforeSetup = () => Assert.True(release.Wait(TimeSpan.FromSeconds(30), token)) };
        double[][] starts = [[1], [2]];
        var (completion, read) = Start(operation, target, Options, starts, token);
        var before = read();
        starts[0][0] = 99;
        starts[1] = [100];
        release.Set();

        var result = await completion.ConfigureAwait(true);
        Assert.True(result.Succeeded);
        Assert.Equal(ProgressStatus.Waiting, before.Status);
        Assert.All(before.Chains, chain => Assert.Equal(ChainPhase.Waiting, chain.Phase));
        Assert.Equal(1, result.Record.Chains[0].Attempts.Single().Position[0]);
        Assert.Equal(2, result.Record.Chains[1].Attempts.Single().Position[0]);
        Assert.Equal(0, target.Active);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARejectedStartReturnsItsAttemptWithoutStartingAChain(bool operation)
    {
        var target = new Density();
        var (completion, read) = Start(operation, target, Options, [[double.MaxValue], [2]],
            TestContext.Current.CancellationToken);
        var run = await completion.ConfigureAwait(true);
        Assert.False(run.Succeeded);
        Assert.Null(run.Sample);
        Assert.IsType<ArgumentException>(run.Failure);
        Assert.Equal(StartStatus.NonfiniteDensity, Assert.Single(run.Record.Chains[0].Attempts).Status);
        Assert.Empty(run.Record.Chains[1].Attempts);
        var final = read();
        Assert.Equal(ProgressStatus.Failed, final.Status);
        Assert.All(final.Chains, chain => Assert.Equal(ChainPhase.Waiting, chain.Phase));
        Assert.Equal(0, target.Active);
    }

    // With a fixed first step, depth one and no mass updates, each transition evaluates the target once.
    private static NutsOptions Options => new(317)
    {
        Chains = 2,
        MaxDegreeOfParallelism = 1,
        Warmup = 40,
        Draws = 16,
        MaxDepth = 1,
        InitialStepSize = 0.1,
        AdaptMass = false,
    };

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 33)]
    [InlineData(false, 45)]
    [InlineData(true, 0)]
    [InlineData(true, 33)]
    [InlineData(true, 45)]
    public async Task AStopLeavesTheLastPublicationAndNoActiveWorker(bool operation, int transition)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        if (transition == 0)
        {
            await stop.CancelAsync().ConfigureAwait(true);
        }

        var options = Options;
        var target = new Density { At = options.Chains + transition, Interrupt = stop.Cancel };
        var (completion, read) = Start(operation, target, options, [[1], [2]], stop.Token);
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => completion).ConfigureAwait(true);
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.True(completion.IsCanceled);
        Assert.Equal(0, target.Active);
        Assert.Equal(transition == 0 ? 0 : options.Chains + transition, target.Calls);
        var snapshot = read();
        Assert.Equal(ProgressStatus.Canceled, snapshot.Status);
        Assert.Equal(ChainPhase.Waiting, snapshot.Chains[1].Phase);
        var first = snapshot.Chains[0];
        Assert.Equal(transition switch { 0 => ChainPhase.Waiting, 33 => ChainPhase.Warmup, _ => ChainPhase.Sampling }, first.Phase);
        Assert.Equal(transition switch { 0 => 0, 33 => 32, _ => options.Warmup }, first.Warmup);
        Assert.Equal(transition == 45 ? 4 : 0, first.Retained);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public async Task AWorkerFailureReturnsAFailedRecordAfterJoiningTheChains(bool operation, int workers)
    {
        var options = Options with { MaxDegreeOfParallelism = workers };
        var failure = new ArithmeticException("Target failed.");
        var target = new Density { At = options.Chains + 1, Interrupt = () => throw failure };
        var (completion, read) = Start(operation, target, options, [[1], [2]], TestContext.Current.CancellationToken);
        var run = await completion.ConfigureAwait(true);
        Assert.False(run.Succeeded);
        Assert.False(run.Record.Succeeded);
        Assert.Null(run.Sample);
        Assert.Contains(failure, Assert.IsType<AggregateException>(run.Failure).Flatten().InnerExceptions);
        Assert.Equal(0, target.Active);
        Assert.Equal(ProgressStatus.Failed, read().Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationAfterLaunchStopsParallelSamplingBeforeCompletion(bool operation)
    {
        var token = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var options = Options with { MaxDegreeOfParallelism = 2 };
        var target = new Density
        {
            At = options.Chains + 4,
            Interrupt = () =>
            {
                entered.SetResult();
                Assert.True(release.Wait(TimeSpan.FromSeconds(30), token));
            },
        };
        var (completion, read) = Start(operation, target, options, [[1], [2]], stop.Token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), token).ConfigureAwait(true);
            await stop.CancelAsync().ConfigureAwait(true);
            Assert.True(target.Active > 0);
            Assert.False(completion.IsCompleted);
            Assert.Equal(ProgressStatus.Running, read().Status);
        }
        finally
        {
            release.Set();
        }

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => completion).ConfigureAwait(true);
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.Equal(0, target.Active);
        var final = read();
        Assert.Equal(ProgressStatus.Canceled, final.Status);
        Assert.Contains(final.Chains, chain => chain.Phase == ChainPhase.Warmup);
    }

    private sealed class Density : ILogDensity
    {
        private int _active;
        private int _calls;
        internal int At { get; init; }
        internal Action? Interrupt { get; init; }
        internal Action? BeforeSetup { get; init; }
        internal int Active => Volatile.Read(ref _active);
        internal int Calls => Volatile.Read(ref _calls);

        public int CoordinateCount
        {
            get
            {
                BeforeSetup?.Invoke();
                return 1;
            }
        }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            Interlocked.Increment(ref _active);
            try
            {
                if (Interlocked.Increment(ref _calls) == At)
                {
                    Interrupt?.Invoke();
                }

                gradient[0] = -position[0];
                return -0.5 * position[0] * position[0];
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }
    }
}
