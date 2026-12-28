// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Sampling;

// Some of these tests need two chains to run at once. The calibration tests can keep every thread of the shared pool busy
// for longer than those tests wait, so this class runs when no other test does.
[CollectionDefinition(nameof(NutsSamplerTests), DisableParallelization = true)]
[Collection(nameof(NutsSamplerTests))]
public sealed class NutsSamplerTests
{
    [Theory]
    [InlineData(500)]
    [InlineData(1000)]
    public void WindowsDiscardBuffersResetMomentsAndRegularizeEachCoordinate(int iterations)
    {
        var mass = new MassAdaptation(2, iterations);
        int[] ends = iterations == 500 ? [100, 150, 250, 450] : [100, 150, 250, 450, 950];
        var previous = 75;
        for (var i = 1; i <= iterations; i++)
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
        Assert.Equal(50, iterations - previous);
    }

    [Fact]
    public void AdaptiveWarmupAndSamplerDefaultToPointNine()
    {
        var options = new NutsOptions(39);
        Assert.Equal(0.9, options.TargetAcceptance);
        var start = new LeapfrogIntegrator(Target()).CreateState([0.1, -1], [0, 0]);
        var token = TestContext.Current.CancellationToken;
        var adaptive = NutsWarmup.RunAdaptive(start, new Philox(39), options.Warmup, cancellationToken: token);
        var expected = NutsWarmup.RunAdaptive(start, new Philox(39), options.Warmup, 0.9, cancellationToken: token);
        Assert.Equal(expected.Trajectory.StepSize, adaptive.Trajectory.StepSize);
        Assert.Equal(expected.State.Position.ToArray(), adaptive.State.Position.ToArray());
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
    public void DefaultStartsDifferByChainAndReplayForAnyNumberOfThreads()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new NutsOptions(66) { Chains = 5, Warmup = 30, Draws = 20 };
        var expected = Enumerable.Range(0, options.Chains)
            .Select(i => Start(InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, i), 2)).ToArray();
        Assert.All(expected.SelectMany(start => start), value => Assert.InRange(value, -2, 2));
        Assert.Equal(options.Chains, expected.Select(start => start[0]).Distinct().Count());
        double[]? first = null;
        foreach (var workers in new[] { 1, 1, 4 })
        {
            var target = new RecordingTarget(Target(), options.Chains);
            var run = NutsSampler.Sample(target, options with { MaxDegreeOfParallelism = workers }, cancellationToken: token);
            Assert.Equal(expected, target.Positions);
            var draws = new double[options.Chains * options.Draws * 2];
            run.CopyDrawsTo(new TensorSpan<double>(draws, [options.Chains, options.Draws, 2]));
            first ??= draws;
            Assert.Equal(first, draws);
        }
    }

    [Fact]
    public void ReplicationStartsMatchTheRecordedFirstBlockOrTheSuppliedCoordinates()
    {
        var options = new NutsOptions(4101) { Chains = 4, Warmup = 10, Draws = 5 };
        double[][] expected =
        [
            [1.6645052118298063, 1.0040281608910138, -0.7188766915034144, -1.3557803643852226],
            [0.21614384780063034, 1.8680845647727673, 0.06941054457314433, 0.286290684665675],
            [0.005761832506982145, 1.2289767845897783, 0.14395321793124927, 1.5385712887413265],
            [0.9067558238747422, 1.0948263049877203, 1.8075986003023963, -1.0292642614751526],
        ];
        var model = new Model();
        _ = model.Parameter("coordinates", new Normal(0, 1), new Dimension("axis", 4));
        var target = model.Compile();
        var token = TestContext.Current.CancellationToken;
        var random = new RecordingTarget(target, options.Chains);
        _ = NutsSampler.Sample(random, options, cancellationToken: token);
        Assert.Equal(expected, random.Positions);

        var supplied = new RecordingTarget(target, options.Chains);
        var starts = expected.Reverse().ToArray();
        _ = NutsSampler.Sample(supplied, options, starts, token);
        Assert.Equal(starts, supplied.Positions);
    }

    [Fact]
    public void GivenStartsAreUsedExactlyAndLeaveTheStreamUntouched()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new NutsOptions(66) { Chains = 2, Warmup = 30, Draws = 1, AdaptMass = false };
        double[][] starts = [[0, 0], [-7.25, 1e-300]];
        var target = new RecordingTarget(Target(), options.Chains);
        var run = NutsSampler.Sample(target, options, starts, token);
        Assert.Equal(starts, target.Positions);
        for (var i = 0; i < options.Chains; i++)
        {
            var rng = InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, i);
            var state = new LeapfrogIntegrator(Target()).CreateState(starts[i], [0, 0]);
            var warm = NutsWarmup.Run(state, rng, options.Warmup, cancellationToken: token);
            var draw = warm.Trajectory.Transition(warm.State, rng, token).State;
            Assert.Equal(draw.Position[0], run.Chains[i].Positions[0, 0]);
            Assert.Equal(draw.Position[1], run.Chains[i].Positions[0, 1]);
        }
    }

    [Fact]
    public void AModelThatRejectsZeroStillSamples()
    {
        // The density x exp(-x^2 / 2) exists only for positive x, so about half of the random points fail as well.
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Functions.Log(x) - 0.5 * x * x);
        var target = model.Compile();
        Assert.Equal(double.NegativeInfinity, target.Evaluate([0], new double[1]));
        var options = new NutsOptions(66) { Chains = 8, Warmup = 500, Draws = 1000 };
        Assert.Throws<ArgumentException>(() => NutsSampler.Sample(target, options with { Chains = 1 }, [[0]], token));
        var firstTries = Enumerable.Range(0, options.Chains)
            .Select(i => Start(InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, i), 1)[0]);
        Assert.Contains(firstTries, value => value < 0);

        var draws = NutsSampler.Sample(target, options, cancellationToken: token).ToPosterior(token)["x"];
        var mean = Enumerable.Range(0, options.Chains).Average(i => Enumerable.Range(0, options.Draws)
            .Average(d => draws.ChainValues(i)[d, 0]));
        // The exact mean is sqrt(pi / 2) and the standard deviation is 0.66. Even 1,000 effective draws of the 8,000
        // would give a standard error of 0.021.
        Assert.InRange(mean, Math.Sqrt(Math.PI / 2) - 0.1, Math.Sqrt(Math.PI / 2) + 0.1);
    }

    [Fact]
    public void ACompiledModelWithNoValidStartNamesTheChainAndTheCause()
    {
        var token = TestContext.Current.CancellationToken;
        var density = new Model();
        var x = density.FreeParameter("x");
        density.AddLogDensity(Functions.Log(-1 - x * x));
        var error = Assert.Throws<ArgumentException>(() =>
            NutsSampler.Sample(density.Compile(), new NutsOptions(66), cancellationToken: token));
        Assert.StartsWith("Chain 0 found no valid starting point in 100 tries. " +
            "The log density was not finite at any of them.", error.Message, StringComparison.Ordinal);

        // The quotient is near 1e200. Its derivative divides that by a number near 1e-300 and overflows.
        var gradient = new Model();
        x = gradient.FreeParameter("x");
        gradient.AddLogDensity(1e-100 / (1e-300 * (1 + x * x)));
        error = Assert.Throws<ArgumentException>(() =>
            NutsSampler.Sample(gradient.Compile(), new NutsOptions(66), cancellationToken: token));
        Assert.StartsWith("Chain 0 found no valid starting point in 100 tries. " +
            "The log density was finite at all of them, but its gradient was not.", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(100, "The log density was not finite at any of them.")]
    [InlineData(0, "The log density was finite at all of them, but its gradient was not.")]
    [InlineData(30, "The log density was not finite at 30 of them. At the other 70 it was finite, but its gradient was not.")]
    public void ALaterChainWithNoValidStartFailsAfterOneHundredTries(int badDensities, string cause)
    {
        // Chains 0 and 1 start at once. Chain 2 never does.
        var calls = 0;
        var target = new RecordingTarget(new DelegateTarget(gradient =>
        {
            calls++;
            gradient[0] = calls <= 2 ? 0 : double.NaN;
            return calls > 2 && calls <= 2 + badDensities ? double.NegativeInfinity : 0;
        }), limit: 200);
        var error = Assert.Throws<ArgumentException>(() => NutsSampler.Sample(target, new NutsOptions(66) { Chains = 3 },
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.StartsWith($"Chain 2 found no valid starting point in 100 tries. {cause}", error.Message, StringComparison.Ordinal);
        Assert.Equal("target", error.ParamName);
        Assert.Equal(102, calls);
        Assert.Equal(102, target.Positions.Select(position => position[0]).Distinct().Count());
    }

    [Fact]
    public void FixedMetricChainsContinueTheWarmupStreamAndRetainOnlySamplingTransitions()
    {
        var token = TestContext.Current.CancellationToken;
        var target = Target();
        // The low energy limit makes some warm-up trajectories count as divergent.
        var options = new NutsOptions(49)
        {
            Chains = 2,
            Warmup = 100,
            Draws = 5,
            AdaptMass = false,
            MaxDepth = 2,
            MaxEnergyIncrease = 1,
        };
        var run = NutsSampler.Sample(target, options, cancellationToken: token);
        var buffer = Enumerable.Repeat(-1d, 40).ToArray();
        run.CopyDrawsTo(new TensorSpan<double>(buffer, [2, 5, 2], [2, 8, 1]));
        for (var i = 0; i < 2; i++)
        {
            var rng = InferenceStreams.Create(options.Seed, InferenceOperation.Fit, 0, i);
            // The random start takes the first values of the stream, and warm-up continues from there.
            var state = new LeapfrogIntegrator(target).CreateState(Start(rng, 2), [0, 0]);
            var warm = NutsWarmup.Run(state, rng, 100, maxDepth: 2, maxEnergyIncrease: 1, cancellationToken: token);
            state = warm.State;
            var chain = run.Chains[i];
            Assert.InRange(warm.Divergences, 1, 99);
            Assert.InRange(warm.MaximumDepthHits, 1, 99);
            Assert.NotEqual(warm.Divergences, warm.MaximumDepthHits);
            Assert.Equal(warm.Divergences, chain.WarmupDivergences);
            Assert.Equal(warm.MaximumDepthHits, chain.WarmupMaximumDepthHits);
            Assert.Equal(warm.MeanAcceptance, chain.WarmupMeanAcceptance);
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
        var averages = new List<double[]>();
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

            averages.Add(Array.ConvertAll(moments, sum => sum / options.Draws));
        }

        double[] expected = [0, 0, 1, 1, 0];
        double[] variances = [1, 1, 2, 2, 1];
        for (var i = 0; i < expected.Length; i++)
        {
            NutsWarmupTests.CheckMean([.. averages.Select(moments => moments[i])], options.Draws, expected[i], variances[i]);
        }
    }

    [Fact]
    public void InvalidSettingsAndStartsFailBeforeParallelWork()
    {
        var token = TestContext.Current.CancellationToken;
        var target = Target();
        var options = new NutsOptions(9) { Chains = 1 };
        foreach (var (name, invalid) in new[]
        {
            (nameof(NutsOptions.Chains), options with { Chains = 0 }),
            (nameof(NutsOptions.Draws), options with { Draws = -1 }),
            (nameof(NutsOptions.Draws), options with { Draws = int.MaxValue }),
            (nameof(NutsOptions.Warmup), options with { Warmup = 0 }),
            (nameof(NutsOptions.TargetAcceptance), options with { TargetAcceptance = 1 }),
            (nameof(NutsOptions.TargetAcceptance), options with { TargetAcceptance = double.NaN }),
            (nameof(NutsOptions.MaxDepth), options with { MaxDepth = 0 }),
            (nameof(NutsOptions.MaxDepth), options with { MaxDepth = 31 }),
            (nameof(NutsOptions.MaxDegreeOfParallelism), options with { MaxDegreeOfParallelism = 0 }),
            (nameof(NutsOptions.InitialStepSize), options with { InitialStepSize = double.NaN }),
            (nameof(NutsOptions.MaxEnergyIncrease), options with { MaxEnergyIncrease = double.PositiveInfinity }),
        })
        {
            // The error names the option, and not a parameter of the class that uses it.
            Assert.Throws<ArgumentOutOfRangeException>($"options.{name}",
                () => NutsSampler.Sample(target, invalid, cancellationToken: token));
        }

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryStartIsCheckedBeforeTheFirstEvaluationAndNamesItsChain(bool recorded)
    {
        var token = TestContext.Current.CancellationToken;
        var target = new RecordingTarget(new DelegateTarget(gradient =>
        {
            gradient[0] = 0;
            return 0;
        }), limit: 100);
        var options = new NutsOptions(9) { Chains = 2, MaxDegreeOfParallelism = 1 };
        foreach (var second in new double[]?[] { null, [], [1, 2], [double.NaN] })
        {
            IReadOnlyList<double[]> starts = [[0], second!];
            var error = Assert.Throws<ArgumentException>("initialPositions", () => recorded
                ? NutsSampler.SampleRecorded(target, options, starts, token).Sample
                : NutsSampler.Sample(target, options, starts, token));
            Assert.StartsWith("Chain 1 needs a finite starting value", error.Message, StringComparison.Ordinal);
        }

        Assert.Empty(target.Positions);
    }

    [Fact]
    public void ARejectedStartNamesItsChain()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Functions.Log(x) - 0.5 * x * x);
        var target = model.Compile();
        var options = new NutsOptions(9) { Chains = 2 };
        var error = Assert.Throws<ArgumentException>("initialPositions",
            () => NutsSampler.Sample(target, options, [[1], [-1]], token));
        Assert.StartsWith("Chain 1 cannot start at the supplied position.", error.Message, StringComparison.Ordinal);
        var recorded = NutsSampler.SampleRecorded(target, options, [[1], [-1]], token);
        Assert.Equal(error.Message, recorded.Failure?.Message);
    }

    // The first call checks a start and the last one is in a chain. The caller has canceled nothing.
    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    public void ATargetThatCancelsItsOwnWorkFailsTheRun(int at)
    {
        var calls = 0;
        var target = new DelegateTarget(gradient =>
        {
            gradient[0] = 0;
            return ++calls == at ? throw new OperationCanceledException("The target stopped.") : 0;
        });
        var run = NutsSampler.SampleRecorded(target, new NutsOptions(9) { Chains = 1 },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(run.Succeeded);
        Assert.Contains("The target stopped.", run.Failure!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void CancellationInterruptsLongFlatTrajectories()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var target = new CancelingTarget(stop);
        var options = new NutsOptions(99) { Chains = 1, InitialStepSize = 0.1, MaxDepth = 30 };
        Assert.ThrowsAny<OperationCanceledException>(() => NutsSampler.Sample(target, options, cancellationToken: stop.Token));
        Assert.Equal(8, target.Calls);

        using var recordedStop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var recordedTarget = new CancelingTarget(recordedStop);
        Assert.ThrowsAny<OperationCanceledException>(() =>
            NutsSampler.SampleRecorded(recordedTarget, options, cancellationToken: recordedStop.Token));
        Assert.Equal(8, recordedTarget.Calls);
    }

    private sealed class CancelingTarget(CancellationTokenSource stop) : ILogDensity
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

    // The rule for a random start, written again without the sampler.
    private static double[] Start(Philox rng, int coordinates)
        => [.. Enumerable.Range(0, coordinates).Select(_ => (4 * rng.NextDouble()) - 2)];

    // Keeps the first positions evaluated. The sampler evaluates every start, in chain order, before it runs a chain.
    private sealed class RecordingTarget(ILogDensity target, int limit) : ILogDensity
    {
        private readonly Lock _gate = new();

        public int CoordinateCount => target.CoordinateCount;
        internal List<double[]> Positions { get; } = [];

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            lock (_gate)
            {
                if (Positions.Count < limit)
                {
                    Positions.Add(position.ToArray());
                }
            }

            return target.Evaluate(position, gradient);
        }
    }

    private sealed class DelegateTarget(DelegateTarget.Density density) : ILogDensity
    {
        internal delegate double Density(Span<double> gradient);

        public int CoordinateCount => 1;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient) => density(gradient);
    }

    private static CompiledModel Target()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        var y = model.FreeParameter("y");
        model.AddLogDensity(-0.5 * (25 * x * x + (1.0 / 9) * y * y));
        return model.Compile();
    }
}
