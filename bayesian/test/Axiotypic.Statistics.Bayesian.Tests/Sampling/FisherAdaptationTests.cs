// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class FisherAdaptationTests
{
    [Theory]
    [InlineData(0.0625)]
    [InlineData(16)]
    public void NonconstantNormalSampleRecoversVarianceBeforeShrinkage(double variance)
    {
        // Deliberately biased with repeats. Its empirical position variance is unrelated to the target variance.
        double[] sample = [4, 1, 4, -2, 8];
        var moments = new FisherMoments();
        var rescaled = new FisherMoments();
        for (var i = 0; i < sample.Length; i++)
        {
            var q = sample[i];
            var gradient = -(q - 3) / variance;
            moments.Add(q, gradient, i + 1);
            rescaled.Add(3 * q + 100, gradient / 3, i + 1);
        }

        Assert.Equal(variance, moments.Estimate(sample.Length), 12);
        Assert.Equal(9 * variance, rescaled.Estimate(sample.Length), 11);
    }

    [Theory]
    [InlineData(900, 850)]
    [InlineData(-900, -850)]
    [InlineData(500, -500)]
    [InlineData(-500, 500)]
    [InlineData(1023, 1023)]
    [InlineData(-1074, -1074)]
    public void ScalingKeepsRepresentableRatios(int qExponent, int gExponent)
    {
        var moments = OppositePairs(qExponent, gExponent);
        Assert.Equal(Math.ScaleB(1, qExponent - gExponent), moments.Estimate(2));
    }

    [Theory]
    [InlineData(900, -900)]
    [InlineData(-900, 900)]
    public void NonzeroRatiosOutsideTheDoubleRangeFailExplicitly(int qExponent, int gExponent)
    {
        var moments = OppositePairs(qExponent, gExponent);
        Assert.Throws<InvalidOperationException>(() => moments.Estimate(2));
    }

    private static FisherMoments OppositePairs(int qExponent, int gExponent)
    {
        var q = Math.ScaleB(1, qExponent);
        var g = Math.ScaleB(1, gExponent);
        var moments = new FisherMoments();
        moments.Add(q, -g, 1);
        moments.Add(-q, g, 2);
        return moments;
    }

    [Fact]
    public void NonfiniteObservationsCannotSilentlyTriggerTheFallback()
    {
        var moments = new FisherMoments();
        Assert.Throws<InvalidOperationException>(() => moments.Add(double.PositiveInfinity, 1, 1));
        Assert.Throws<InvalidOperationException>(() => moments.Add(0, double.NaN, 1));
    }

    [Fact]
    public void EveryMetricUpdateDiscardsBothHistories()
    {
        var mass = new MassAdaptation(1, 200, MassAdaptationMode.WindowedFisher);
        for (var i = 76; i <= 150; i++)
        {
            var first = i <= 100;
            var q = first ? 1000 + i : i - 100;
            var score = first ? -q / 2.0 : 700 - q / 8.0;
            var result = mass.Observe(i, [q], [score]);
            if (i is 100 or 150)
            {
                var n = first ? 25 : 50;
                Assert.NotNull(result);
                Assert.Equal((n * (first ? 2 : 8) + 0.005) / (n + 5), result[0], 11);
            }
        }

        Assert.Equal(2, mass.Updates);
    }

    [Fact]
    public void DegenerateCoordinatesUsePositionVarianceAndTheUsualShrinkage()
    {
        var mass = new MassAdaptation(3, 20, MassAdaptationMode.WindowedFisher);
        for (var i = 4; i <= 18; i++)
        {
            var result = mass.Observe(i, [i, 7, 2], [1, i, 0]);
            if (i == 18)
            {
                // Sample variance of 15 consecutive integers is 20.
                Assert.NotNull(result);
                Assert.Equal((15 * 20 + 0.005) / 20, result[0], 12);
                Assert.Equal(0.005 / 20, result[1]);
                Assert.Equal(0.005 / 20, result[2]);
            }
        }
    }

    [Fact]
    public void OnlySelectedStatesInEachWindowContributeAndObservationNeverEvaluatesTheTarget()
    {
        var target = new Counter(Target.Gaussian(rotated: false).Model);
        var integrator = new LeapfrogIntegrator(target);
        var mass = new MassAdaptation(2, 500, MassAdaptationMode.WindowedFisher);
        int[] ends = [100, 150, 250, 450];
        var previous = 75;
        for (var i = 1; i <= 500; i++)
        {
            // The 2nd coordinate is constant within a window but changes between windows and buffers.
            var offset = i <= 75 || i > 450 ? -100 : 100 * mass.Updates;
            var state = integrator.CreateState([i + offset, offset], [0, 0]);
            var result = mass.Observe(i, state);
            Assert.Equal(i, target.Calls);
            if (!ends.Contains(i))
            {
                Assert.Null(result);
                continue;
            }

            Assert.NotNull(result);
            var n = i - previous;
            Assert.Equal((n * 0.0625 + 0.005) / (n + 5), result[0], 12);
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
    [InlineData(199, 1)]
    [InlineData(200, 2)]
    public void WarmupUsesTheSelectedGradientThenFreezesTheMetric(int iterations, int updates)
    {
        var integrator = new LeapfrogIntegrator(Target.Gaussian(rotated: false).Model);
        var start = integrator.CreateState([0.125, -1], [0, 0]);
        var options = Fit.Options(892) with { Warmup = iterations, InitialStepSize = 0.1 };
        var rng = new Philox(892);
        var token = TestContext.Current.CancellationToken;
        var warm = NutsWarmup.RunChain(start, rng, options, MassAdaptationMode.WindowedFisher, out _, token);
        Assert.Equal(updates, warm.MassUpdates);
        var frozen = warm.Trajectory.Integrator;
        var metric = frozen.InverseMass.ToArray();
        if (updates == 0)
        {
            Assert.Same(integrator, frozen);
        }
        else
        {
            var n = iterations < 150 ? iterations - iterations / 10 - 3 * iterations / 20
                : iterations == 200 ? 50 : iterations - 125;
            Assert.Equal((n * 0.0625 + 0.005) / (n + 5), metric[0], 11);
            Assert.Equal((n * 16 + 0.005) / (n + 5), metric[1], 11);
        }

        var state = warm.State;
        for (var i = 0; i < 10; i++)
        {
            state = warm.Trajectory.Transition(state, rng, token).State;
            Assert.Same(frozen, state.Integrator);
            Assert.Equal(metric, frozen.InverseMass.ToArray());
        }
    }

    [Fact]
    public void TrialIsOptInAndReplaysAcrossWorkerCounts()
    {
        var target = Target.Gaussian(rotated: true);
        var token = TestContext.Current.CancellationToken;
        var options = Fit.Options(78) with { Warmup = 40, Draws = 20 };
        var ordinary = NutsSampler.SampleRecorded(target.Model, options, cancellationToken: token);
        var off = NutsSampler.SampleRecordedCore(target.Model, options, null, MassAdaptationMode.Position, token);
        var serial = NutsSampler.SampleRecordedCore(target.Model, options, null, MassAdaptationMode.WindowedFisher, token);
        var parallel = NutsSampler.SampleRecordedCore(target.Model, options with { MaxDegreeOfParallelism = 4 },
            null, MassAdaptationMode.WindowedFisher, token);
        Assert.True(ordinary.Succeeded && off.Succeeded && serial.Succeeded && parallel.Succeeded);
        Assert.True(Fit.SameChains(ordinary.Sample, off.Sample));
        Assert.True(Fit.SameChains(serial.Sample, parallel.Sample));
        Assert.False(ordinary.Sample.Chains[0].InverseMass.SequenceEqual(serial.Sample.Chains[0].InverseMass));
        var fit = Fit.Measure(target, options, MassAdaptationMode.WindowedFisher, token);
        var result = Assert.IsType<Assessment>(fit.Results);
        Assert.Equal(options.Chains, result.Work.MetricRefreshes);
        Assert.Equal(fit.CountedCalls, fit.StartAttempts + result.Work.WarmupCalls + result.Work.SamplingCalls);
    }

    [Theory]
    [InlineData(false, 40)]
    [InlineData(true, 19)]
    public void WithoutAWindowTheOptInHasNoEffect(bool adapt, int warmup)
    {
        var target = Target.Gaussian(rotated: true).Model;
        var options = Fit.Options(78) with { AdaptMass = adapt, Warmup = warmup, Draws = 10 };
        var token = TestContext.Current.CancellationToken;
        var ordinary = NutsSampler.Sample(target, options, cancellationToken: token);
        var trial = NutsSampler.SampleRecordedCore(target, options, null, MassAdaptationMode.WindowedFisher, token);
        Assert.True(trial.Succeeded);
        Assert.True(Fit.SameChains(ordinary, trial.Sample));
    }
}
