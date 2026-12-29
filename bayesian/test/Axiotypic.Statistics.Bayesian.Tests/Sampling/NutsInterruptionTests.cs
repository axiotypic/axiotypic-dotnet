// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian.Sampling;

// These tests need two chains to run at once. Parallel.For adds a second worker only when the thread pool has one free,
// so they must not share the pool with other tests.
[Collection(nameof(NutsInterruptionTests))]
[CollectionDefinition(nameof(NutsInterruptionTests), DisableParallelization = true)]
public sealed class NutsInterruptionTests
{
    [Fact]
    public async Task AFailureInOneChainStopsTheOtherAndIsTheOnlyException()
    {
        var failure = new InvalidOperationException("One chain failed.");
        using var target = new InterruptedTarget(() => throw failure);
        var error = await Assert.ThrowsAsync<AggregateException>(() =>
            StartSampling(target, TestContext.Current.CancellationToken)).ConfigureAwait(true);
        Assert.Same(failure, Assert.Single(error.InnerExceptions));
        Assert.InRange(target.LaterCalls, 0, InterruptedTarget.Limit);
    }

    [Fact]
    public async Task CancellationStopsEveryChainWithTheTokenOfTheCaller()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var target = new InterruptedTarget(stop.Cancel);
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            StartSampling(target, stop.Token)).ConfigureAwait(true);
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.InRange(target.LaterCalls, 0, InterruptedTarget.Limit);
    }

    // The first chain runs on a thread outside the pool. A test that awaits the result gives its own thread back to the
    // pool, which can then run the second chain.
    private static Task<NutsSample> StartSampling(InterruptedTarget target, CancellationToken token) =>
        Task.Factory.StartNew(() => NutsSampler.Sample(target, InterruptedTarget.Options, cancellationToken: token),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    // Two chains meet at their first step. One interrupts the run and the other counts its later calls.
    // Each of those calls sleeps, so the interruption has at least five seconds to arrive on a slow machine.
    private sealed class InterruptedTarget(Action interrupt) : ILogDensity, IDisposable
    {
        internal const int Limit = 500;
        private readonly Barrier _running = new(2);
        private readonly ThreadLocal<bool> _joined = new();
        private int _calls;
        private int _interrupted;
        private int _laterCalls;

        internal static NutsOptions Options { get; } =
            new(7) { Chains = 2, MaxDegreeOfParallelism = 2, InitialStepSize = 1 };

        public int CoordinateCount => 1;
        internal int LaterCalls => _laterCalls;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            gradient[0] = 0;
            // The sampler evaluates both starting positions before it runs a chain.
            if (Interlocked.Increment(ref _calls) <= 2)
            {
                return 0;
            }

            if (!_joined.Value)
            {
                _joined.Value = true;
                Assert.True(_running.SignalAndWait(TimeSpan.FromMinutes(1)), "The second chain never started.");
                if (Interlocked.Exchange(ref _interrupted, 1) == 0)
                {
                    interrupt();
                    return 0;
                }
            }

            if (Interlocked.Increment(ref _laterCalls) > Limit)
            {
                throw new InvalidOperationException("The other chain kept running.");
            }

            Thread.Sleep(10);
            return 0;
        }

        public void Dispose()
        {
            _running.Dispose();
            _joined.Dispose();
        }
    }
}
