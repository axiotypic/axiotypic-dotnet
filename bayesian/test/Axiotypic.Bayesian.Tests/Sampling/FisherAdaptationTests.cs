// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Bayesian.Comparison;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian.Sampling;

public sealed class FisherAdaptationTests
{
    [Theory]
    [InlineData(0.0625)]
    [InlineData(16)]
    public void NormalScoresRecoverVarianceBeforeRegularization(double variance)
    {
        // At mean + [-2, -1, 3] the centered sums of squares are 14 and 14 / v².
        var result = MassAdaptation.FisherEstimate(14, 14 / (variance * variance), 2);
        Assert.Equal(variance, result, 13);
        // Changing the unit of position by 8 divides the score by 8.
        Assert.Equal(64 * variance, MassAdaptation.FisherEstimate(14 * 64, 14 / (64 * variance * variance), 2), 12);
    }

    [Fact]
    public void RootsAvoidOverflowAndUnderflowOfTheVarianceRatio()
    {
        var large = MassAdaptation.FisherEstimate(1e300, 1e-300, 1);
        var small = MassAdaptation.FisherEstimate(1e-300, 1e300, 1);
        Assert.Equal(1, large / 1e300, 14);
        Assert.Equal(1, small / 1e-300, 14);
    }

    [Fact]
    public void DegenerateCoordinatesUseTheControlAndOverflowNamesTheCoordinate()
    {
        var mass = new MassAdaptation(3, 20, MassAdaptationMode.WindowedFisher);
        double[]? result = null;
        for (var i = 4; i <= 18; i++)
        {
            result = mass.Observe(i, [i, 7, i], [4, 0, -i / 2.0]);
        }

        // Fifteen consecutive integers have sample variance 20. Only the third coordinate has both spreads.
        Assert.NotNull(result);
        Assert.Equal((15 * 20 + 0.005) / 20, result[0], 12);
        Assert.Equal(0.005 / 20, result[1]);
        Assert.Equal((15 * 2 + 0.005) / 20, result[2], 12);

        var extreme = new MassAdaptation(2, 20, MassAdaptationMode.WindowedFisher);
        for (var i = 4; i < 18; i++)
        {
            extreme.Observe(i, [i, i], [-i, 0]);
        }

        var error = Assert.Throws<InvalidOperationException>(() => extreme.Observe(18, [18, 18], [-18, 1e200]));
        Assert.Contains("coordinate 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ExpandingWindowsResetBothMomentsAndIgnoreBothBuffers()
    {
        var mass = new MassAdaptation(1, 500, MassAdaptationMode.WindowedFisher);
        int[] ends = [100, 150, 250, 450];
        var previous = 75;
        for (var i = 1; i <= 500; i++)
        {
            var window = mass.Updates;
            var scale = 1 << window;
            var result = mass.Observe(i, [1e9 + (10000 * window) + i], [1e6 * window - (i * scale)]);
            if (!ends.Contains(i))
            {
                Assert.Null(result);
                continue;
            }

            Assert.NotNull(result);
            var n = i - previous;
            Assert.Equal(((double)n / scale + 0.005) / (n + 5), result[0], 12);
            previous = i;
        }

        Assert.Equal(ends.Length, mass.Updates);
    }

    [Fact]
    public void RepeatedSelectedStatesUseOnlyTheirCachedGradients()
    {
        var counter = new Counter(Target.Gaussian(rotated: false).Model);
        var integrator = new LeapfrogIntegrator(counter);
        var first = integrator.CreateState([1, 2], [0, 0]);
        var second = integrator.CreateState([2, 3], [0, 0]);
        var mass = new MassAdaptation(2, 20, MassAdaptationMode.WindowedFisher);
        double[]? result = null;
        for (var i = 1; i <= 18; i++)
        {
            var selected = i % 3 == 0 ? first : second;
            result = mass.Observe(i, selected.Position, selected.Gradient);
        }

        Assert.Equal(2, counter.Calls);
        Assert.NotNull(result);
        Assert.Equal((15 / 16.0 + 0.005) / 20, result[0], 12);
        Assert.Equal((15 * 16 + 0.005) / 20, result[1], 12);
    }

    [Theory]
    [InlineData(19, 0, 0)]
    [InlineData(20, 1, 15)]
    [InlineData(500, 4, 200)]
    public void SamplingFreezesTheLastFisherWindow(int iterations, int updates, int count)
    {
        var options = Fit.Options(39) with { Warmup = iterations };
        var integrator = new LeapfrogIntegrator(Target.Gaussian(rotated: false).Model);
        var start = integrator.CreateState([0.1, -1], [0, 0]);
        var rng = new Philox(options.Seed);
        var token = TestContext.Current.CancellationToken;
        var warm = NutsWarmup.RunChain(start, rng, options, MassAdaptationMode.WindowedFisher, out _, token);
        Assert.Equal(updates, warm.MassUpdates);
        var final = warm.Trajectory.Integrator;
        var frozen = final.InverseMass.ToArray();
        Assert.Equal(count == 0 ? 1 : (count / 16.0 + 0.005) / (count + 5), frozen[0], 12);
        Assert.Equal(count == 0 ? 1 : (count * 16 + 0.005) / (count + 5), frozen[1], 12);
        var draw = warm.Trajectory.Transition(warm.State, rng, token);
        Assert.Same(final, draw.State.Integrator);
        Assert.Equal(frozen, final.InverseMass.ToArray());
    }

    [Fact]
    public void ConstantScoresReplayTheControlIncludingAllTargetCalls()
    {
        var options = Fit.Options(81) with { Chains = 1, Warmup = 200, Draws = 10, MaxDepth = 3 };
        var token = TestContext.Current.CancellationToken;
        var position = new Counter(new Uniform());
        var fisher = new Counter(new Uniform());
        var control = NutsSampler.SampleRecorded(position, options, cancellationToken: token);
        var trial = NutsSampler.SampleRecordedCore(fisher, options, null, MassAdaptationMode.WindowedFisher, token);
        Assert.True(control.Succeeded);
        Assert.True(trial.Succeeded);
        Assert.Equal(2, trial.Sample.Chains[0].MassUpdates);
        Assert.True(Fit.SameChains(control.Sample, trial.Sample));
        Assert.Equal(position.Calls, fisher.Calls);
        Assert.Equal(position.NonfiniteCalls, fisher.NonfiniteCalls);
    }

    private sealed class Uniform : ILogDensity
    {
        public int CoordinateCount => 1;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            gradient[0] = 0;
            return Math.Abs(position[0]) <= 2 ? 0 : double.NegativeInfinity;
        }
    }

    [Fact]
    public void GradientBudgetPaysForCompleteRoundsOfAllChains()
    {
        var options = Fit.Options(79) with { Warmup = 20, Draws = 8, MaxDepth = 1 };
        var sample = NutsSampler.Sample(Target.Gaussian(rotated: false).Model, options,
            cancellationToken: TestContext.Current.CancellationToken);
        // At depth one each of four chains attempts exactly one leapfrog step per draw.
        Assert.Equal(0, FisherTrial.AffordableDraws(sample, -1));
        Assert.Equal(4, FisherTrial.AffordableDraws(sample, 19));
        Assert.Equal(5, FisherTrial.AffordableDraws(sample, 20));
        Assert.Equal(8, FisherTrial.AffordableDraws(sample, 33));
    }

    [Fact]
    public void APassMustHoldAtEveryLaterCheckpoint()
    {
        var target = Target.Gaussian(rotated: false);
        var options = Fit.Options(47) with { Warmup = 20, Draws = 20 };
        var measured = Fit.Measure(target, options, TestContext.Current.CancellationToken);
        Assert.NotNull(measured.Results);
        var first = measured with { Failures = [] };
        var second = measured with { Settings = options with { Draws = 40 }, Failures = ["x bulk ESS"] };
        var third = first with { Settings = options with { Draws = 80 } };
        var trial = new FisherTrial("Position", [first, second, third], 1000, null, null);
        Assert.Equal(80, trial.AccuracyDraws);
        Assert.Null((trial with { Checkpoints = [first, second] }).AccuracyDraws);
        Assert.Equal(20, (trial with { Checkpoints = [first, third] }).AccuracyDraws);
    }

    [Fact]
    public void PublicSamplingPreservesTheControlAndFisherReplaysAcrossWorkers()
    {
        var options = Fit.Options(78) with { Warmup = 200, Draws = 20 };
        var target = Target.Gaussian(rotated: true);
        var token = TestContext.Current.CancellationToken;
        var control = NutsSampler.Sample(target.Model, options, cancellationToken: token);
        var serial = NutsSampler.SampleRecordedCore(target.Model, options, null, MassAdaptationMode.WindowedFisher, token);
        var parallel = NutsSampler.SampleRecordedCore(target.Model, options with { MaxDegreeOfParallelism = 4 },
            null, MassAdaptationMode.WindowedFisher, token);
        Assert.True(serial.Succeeded);
        Assert.True(parallel.Succeeded);
        Assert.True(Fit.SameChains(serial.Sample, parallel.Sample));
        Assert.False(Fit.SameChains(control, serial.Sample));
        var replay = NutsSampler.SampleRecorded(target.Model, options, cancellationToken: token);
        Assert.True(replay.Succeeded);
        Assert.True(Fit.SameChains(control, replay.Sample));
        var fit = Fit.Measure(target, options, MassAdaptationMode.WindowedFisher, out _, token);
        var work = Assert.IsType<Assessment>(fit.Results).Work;
        Assert.Equal(2 * options.Chains, work.MetricRefreshes);
        Assert.Equal(fit.CountedCalls, fit.StartAttempts + work.WarmupCalls + work.SamplingCalls);
    }
}
