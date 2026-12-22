// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class NutsSamplerTests
{
    [Fact]
    public void WindowsDiscardBuffersResetMomentsAndRegulariseEachCoordinate()
    {
        var mass = new MassAdaptation(2, 1000);
        int[] ends = [100, 150, 250, 450, 950];
        var previous = 75;
        for (var i = 1; i <= 1000; i++)
        {
            var before = mass.Updates;
            var result = mass.Observe(i, [i + 10000 * before, 1]);
            if (!ends.Contains(i))
            {
                Assert.Null(result);
                continue;
            }

            Assert.NotNull(result);
            var n = i - previous;
            // The sample variance of n consecutive integers is n(n+1)/12.
            var expected = n * (n + 1.0) / 12;
            Assert.Equal((n * expected + 0.005) / (n + 5), result[0], 8);
            Assert.Equal(0.005 / (n + 5), result[1]);
            previous = i;
        }

        Assert.Equal(ends.Length, mass.Updates);
    }

    [Theory]
    [InlineData(19, 0)]
    [InlineData(20, 1)]
    [InlineData(149, 1)]
    [InlineData(150, 1)]
    [InlineData(151, 1)]
    [InlineData(199, 1)]
    [InlineData(200, 2)]
    [InlineData(500, 4)]
    public void AdaptiveWarmupPreservesInputsAndFreezesTheLastMetric(int iterations, int updates)
    {
        var integrator = new LeapfrogIntegrator(Target(), [0.1, 2]);
        var start = integrator.CreateState([0.1, -1], [0, 0]);
        var rng = new Philox(39);
        var token = TestContext.Current.CancellationToken;
        var result = NutsWarmup.RunAdaptive(start, rng, iterations, cancellationToken: token);
        Assert.Equal(updates, result.MassUpdates);
        Assert.Equal([0.1, -1], start.Position.ToArray());
        Assert.Equal([0.1, 2], integrator.InverseMass.ToArray());
        var final = result.Trajectory.Integrator;
        Assert.Equal(updates == 0, ReferenceEquals(integrator, final));
        var frozen = final.InverseMass.ToArray();
        var draw = result.Trajectory.Transition(result.State, rng, token);
        Assert.Same(final, draw.State.Integrator);
        Assert.Equal(frozen, final.InverseMass.ToArray());
    }

    [Fact]
    public void ChainsAreIndependentAndReplayExactlyInStreamOrder()
    {
        var options = new NutsOptions(123) { Chains = 3, Warmup = 250, Draws = 100, MaxDegreeOfParallelism = 1 };
        double[][] starts = [[0, 0], [0, 0], [-0.1, 2]];
        var target = Target();
        var token = TestContext.Current.CancellationToken;
        var serial = NutsSampler.Sample(target, options, starts, token);
        var parallel = NutsSampler.Sample(target, options with { MaxDegreeOfParallelism = 3 }, starts, token);
        var gradient = new double[2];
        Assert.Equal([-0.1, 2], starts[2]);
        Assert.NotEqual(serial.Chains[0].Positions[0, 0], serial.Chains[1].Positions[0, 0]);
        for (var i = 0; i < 3; i++)
        {
            var a = serial.Chains[i];
            var b = parallel.Chains[i];
            Assert.Equal(i, b.Index);
            Assert.Equal(a.StepSize, b.StepSize);
            Assert.Equal(a.InverseMass.ToArray(), b.InverseMass.ToArray());
            Assert.Equal(a.Diagnostics.ToArray(), b.Diagnostics.ToArray());
            Assert.Equal(a.WarmupDivergences, b.WarmupDivergences);
            Assert.Equal(a.WarmupMeanAcceptance, b.WarmupMeanAcceptance);
            for (var j = 0; j < 100; j++)
            {
                Assert.Equal(a.Positions[j, 0], b.Positions[j, 0]);
                Assert.Equal(a.Positions[j, 1], b.Positions[j, 1]);
                Assert.Equal(target.Evaluate([a.Positions[j, 0], a.Positions[j, 1]], gradient), a.Diagnostics[j].LogDensity);
            }
        }
    }

    [Fact]
    public void FixedMetricChainsContinueTheWarmupStreamAndRetainOnlySamplingTransitions()
    {
        var token = TestContext.Current.CancellationToken;
        var target = Target();
        var options = new NutsOptions(49) { Chains = 2, Warmup = 100, Draws = 5, AdaptMass = false, MaxDepth = 2 };
        var run = NutsSampler.Sample(target, options, cancellationToken: token);
        var buffer = Enumerable.Repeat(-1d, 40).ToArray();
        run.CopyDrawsTo(new TensorSpan<double>(buffer, [2, 5, 2], [2, 8, 1]));
        for (var i = 0; i < 2; i++)
        {
            var rng = InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, i);
            var state = new LeapfrogIntegrator(target).CreateState([0, 0], [0, 0]);
            var warm = NutsWarmup.Run(state, rng, 100, maxDepth: 2, cancellationToken: token);
            state = warm.State;
            var chain = run.Chains[i];
            Assert.Equal(0, chain.MassUpdates);
            Assert.Equal([1d, 1], chain.InverseMass.ToArray());
            Assert.Equal(5, chain.Diagnostics.Length);
            for (var j = 0; j < 5; j++)
            {
                state = warm.Trajectory.Transition(state, rng, token).State;
                Assert.Equal(state.Position[0], buffer[8 * j + 2 * i]);
                Assert.Equal(state.Position[1], buffer[8 * j + 2 * i + 1]);
                Assert.Equal(-1, buffer[8 * j + 4]);
            }
        }

        Assert.Throws<ArgumentException>(() => run.CopyDrawsTo(new TensorSpan<double>(buffer, [5, 2, 2])));
        Assert.Throws<ArgumentException>(() => run.CopyDrawsTo(new TensorSpan<double>(buffer, [2, 5, 2], [0, 2, 1])));
    }

    [Fact]
    public void AdaptiveChainsRecoverBothScalesOfAnAnisotropicNormal()
    {
        var options = new NutsOptions(412) { Chains = 24, Warmup = 750, Draws = 1000, MaxDegreeOfParallelism = 4 };
        var run = NutsSampler.Sample(Target(), options, cancellationToken: TestContext.Current.CancellationToken);
        var sums = new double[5];
        var squares = new double[5];
        foreach (var chain in run.Chains)
        {
            Assert.InRange(chain.InverseMass[0], 0.005, 0.2);
            Assert.InRange(chain.InverseMass[1], 1, 40);
            var moments = new double[5];
            var draws = chain.Positions;
            for (var i = 0; i < options.Draws; i++)
            {
                var x = draws[i, 0] / 0.2;
                var y = draws[i, 1] / 3;
                moments[0] += x;
                moments[1] += y;
                moments[2] += x * x;
                moments[3] += y * y;
                moments[4] += x * y;
            }

            for (var i = 0; i < moments.Length; i++)
            {
                var mean = moments[i] / options.Draws;
                sums[i] += mean;
                squares[i] += mean * mean;
            }
        }

        // Independent chain means account for serial dependence within each block.
        double[] expected = [0, 0, 1, 1, 0];
        for (var i = 0; i < sums.Length; i++)
        {
            var mean = sums[i] / options.Chains;
            var error = Math.Sqrt((squares[i] / options.Chains - mean * mean) / (options.Chains - 1));
            Assert.InRange(Math.Abs(mean - expected[i]), 0, 6 * error);
        }
    }

    [Fact]
    public void InvalidSettingsAndStartsFailBeforeParallelWork()
    {
        var token = TestContext.Current.CancellationToken;
        var target = Target();
        var options = new NutsOptions(9) { Chains = 1 };
        foreach (var invalid in new[] { options with { Chains = 0 }, options with { Draws = -1 },
            options with { Warmup = 0 }, options with { TargetAcceptance = 1 }, options with { MaxDepth = 0 },
            options with { MaxDegreeOfParallelism = 0 }, options with { InitialStepSize = double.NaN },
            options with { MaxEnergyIncrease = double.PositiveInfinity } })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => NutsSampler.Sample(target, invalid, cancellationToken: token));
        }

        // The trajectory rejects these settings, so its message must make sense to a caller who set an option.
        var step = Assert.Throws<ArgumentOutOfRangeException>(() =>
            NutsSampler.Sample(target, options with { InitialStepSize = 0 }, cancellationToken: token));
        Assert.StartsWith("The step size must be positive and finite.", step.Message, StringComparison.Ordinal);
        var increase = Assert.Throws<ArgumentOutOfRangeException>(() =>
            NutsSampler.Sample(target, options with { MaxEnergyIncrease = 0 }, cancellationToken: token));
        Assert.StartsWith("The energy threshold must be positive and finite.", increase.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => NutsSampler.Sample(target, options, [], token));
        Assert.Throws<ArgumentException>(() => NutsSampler.Sample(target, options, [[1]], token));
        Assert.Throws<ArgumentException>(() => NutsSampler.Sample(target, options, [[1, double.NaN]], token));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => NutsSampler.Sample(target, options, cancellationToken: stop.Token));
    }

    [Fact]
    public void CancellationInterruptsLongFlatTrajectories()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var target = new CancellingTarget(stop);
        var options = new NutsOptions(99) { Chains = 1, InitialStepSize = 0.1, MaxDepth = 30 };
        Assert.ThrowsAny<OperationCanceledException>(() => NutsSampler.Sample(target, options, cancellationToken: stop.Token));
        Assert.Equal(8, target.Calls);
    }

    [Fact]
    public void AFailureInOneChainStopsTheOtherAndIsTheOnlyException()
    {
        var failure = new InvalidOperationException("One chain failed.");
        using var target = new InterruptedTarget(() => throw failure);
        var error = Assert.Throws<AggregateException>(() => NutsSampler.Sample(target, InterruptedTarget.Options,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Same(failure, Assert.Single(error.InnerExceptions));
        Assert.InRange(target.LaterCalls, 0, InterruptedTarget.Limit);
    }

    [Fact]
    public void CancellationStopsEveryChainWithTheTokenOfTheCaller()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var target = new InterruptedTarget(stop.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() =>
            NutsSampler.Sample(target, InterruptedTarget.Options, cancellationToken: stop.Token));
        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.InRange(target.LaterCalls, 0, InterruptedTarget.Limit);
    }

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

    private sealed class CancellingTarget(CancellationTokenSource stop) : ILogDensity
    {
        public int CoordinateCount => 1;
        internal int Calls { get; private set; }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            if (++Calls == 8)
            {
                stop.Cancel();
            }

            if (Calls > 8)
            {
                throw new InvalidOperationException("The trajectory ignored cancellation.");
            }

            gradient[0] = 0;
            return 0;
        }
    }

    private static CompiledModel Target()
    {
        var model = new Model();
        var x = model.Parameter("x");
        var y = model.Parameter("y");
        model.AddLogDensity(-0.5 * (25 * x * x + (1.0 / 9) * y * y));
        return model.Compile();
    }
}
