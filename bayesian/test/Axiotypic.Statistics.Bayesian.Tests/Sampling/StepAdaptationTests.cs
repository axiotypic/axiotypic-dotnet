// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class StepAdaptationTests
{
    [Fact]
    public void InitialUpdatesMatchDirectNormalizedWeights()
    {
        var adam = new DiscountedAdam(1, 0.8);
        adam.Update(0.4);
        var first = -Math.Log(2) * 0.4 / (0.4 + 1e-8);
        Assert.Equal(first, Math.Log(adam.StepSize), 13);
        Assert.Equal(adam.StepSize, adam.SmoothedStepSize);

        // The errors are -0.4 and +0.1. Normalize the two geometric weights directly.
        adam.Update(0.9);
        const double Mean = (-0.36 + 0.1) / 1.9;
        const double Second = (0.999 * 0.16 + 0.01) / 1.999;
        var next = first + Math.Log(2) / Math.Sqrt(2) * Mean / (Math.Sqrt(Second) + 1e-8);
        Assert.Equal(next, Math.Log(adam.StepSize), 13);
        Assert.Equal(first + (next - first) / Math.Pow(2, 0.75), Math.Log(adam.SmoothedStepSize), 13);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.75)]
    [InlineData(1)]
    public void ConstantAcceptanceMovesInTheRightDirectionWithDiminishingUpdates(double acceptance)
    {
        var adam = new DiscountedAdam(2, 0.75);
        var previousChange = double.PositiveInfinity;
        for (var i = 1; i <= 50; i++)
        {
            var before = adam.StepSize;
            adam.Update(acceptance);
            var change = Math.Log(adam.StepSize / before);
            Assert.Equal(Math.Sign(acceptance - 0.75), Math.Sign(change));
            if (acceptance == 0.75)
            {
                Assert.Equal(2, adam.SmoothedStepSize);
            }
            else
            {
                Assert.True(Math.Abs(change) < previousChange);
                previousChange = Math.Abs(change);
            }
        }
    }

    [Fact]
    public void ZeroErrorPreservesTheInitialStepButAdvancesTheDiscount()
    {
        var adam = new DiscountedAdam(0.1, 0.8);
        adam.Update(0.8);
        Assert.Equal(0.1, adam.StepSize);
        Assert.Equal(0.1, adam.SmoothedStepSize);
        adam.Update(0.4);
        var expected = -Math.Log(2) / Math.Sqrt(2) * (0.4 / 1.9) / (Math.Sqrt(0.16 / 1.999) + 1e-8);
        Assert.Equal(expected, Math.Log(adam.StepSize / 0.1), 13);
    }

    [Fact]
    public void AlternatingErrorsRetainMomentumAndDiscountEachPair()
    {
        var adam = new DiscountedAdam(1, 0.5);
        for (var t = 2; t <= 40; t += 2)
        {
            adam.Update(0.75);
            var before = adam.StepSize;
            adam.Update(0.25);
            // At each even update the normalized mean is -0.25 (1 - 0.9) / (1 + 0.9).
            var expected = -Math.Log(2) * 0.25 / (19 * Math.Sqrt(t) * (0.25 + 1e-8));
            Assert.Equal(expected, Math.Log(adam.StepSize / before), 13);
        }
    }

    [Fact]
    public void InvalidInputsLeaveTheNextUpdateUnchanged()
    {
        foreach (var invalid in new[] { 0, -1, double.Epsilon, double.PositiveInfinity, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DiscountedAdam(invalid, 0.8));
        }

        foreach (var invalid in new[] { 0, 1, -1, 2, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DiscountedAdam(1, invalid));
        }

        var adam = new DiscountedAdam(1, 0.8);
        foreach (var invalid in new[] { -0.01, 1.01, double.NaN, double.NegativeInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => adam.Update(invalid));
        }

        var fresh = new DiscountedAdam(1, 0.8);
        fresh.Update(1);
        adam.Update(1);
        Assert.Equal(fresh.StepSize, adam.StepSize);
        Assert.Equal(fresh.SmoothedStepSize, adam.SmoothedStepSize);
        var huge = new DiscountedAdam(double.MaxValue, 0.8);
        Assert.Throws<InvalidOperationException>(() => huge.Update(1));
        Assert.Equal(double.MaxValue, huge.StepSize);
    }

    [Fact]
    public void SettlingRequiresTenConsecutiveUpdatesThroughTheEnd()
    {
        var updates = Enumerable.Repeat(new WarmupStep(1, 0.8, 1), 15).ToArray();
        updates[5] = new(1, 0.8, 0.8);
        updates[6] = new(1, 0.8, 1.25);
        Assert.Equal(1, StepSegment.Measure(1, updates).SettledAt);
        updates[4] = new(1, 0.8, 1.26);
        Assert.Equal(6, StepSegment.Measure(1, updates).SettledAt);
        updates[5] = new(1, 0.8, 0.79);
        Assert.Null(StepSegment.Measure(1, updates).SettledAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LoggingPreservesTheGeneratorAndSamplingFreezesTheSmoothedStep(bool adam)
    {
        var target = Target.Gaussian(rotated: true);
        var start = new LeapfrogIntegrator(target.Model).CreateState([0.1, -1], [0, 0]);
        var options = Fit.Options(96) with { Warmup = 200 };
        var token = TestContext.Current.CancellationToken;
        var factory = new StepTrial(adam, includePaths: false).Optimizer;
        var logged = new Philox(options.Seed);
        var plain = new Philox(options.Seed);
        var path = new List<WarmupStep>();
        var result = NutsWarmup.RunChain(start, logged, options, MassAdaptationMode.Position, out _, token, factory, path.Add);
        var control = adam ? NutsWarmup.RunChain(start, plain, options, MassAdaptationMode.Position, out _, token, factory)
            : NutsWarmup.RunAdaptive(start, plain, options.Warmup, options.TargetAcceptance, cancellationToken: token);
        Assert.Equal(200, path.Count);
        Assert.Equal(2, result.MassUpdates);
        Assert.Equal(control.State.Position.ToArray(), result.State.Position.ToArray());
        Assert.Equal(control.LeapfrogSteps, result.LeapfrogSteps);
        Assert.Equal(control.Trajectory.StepSize, result.Trajectory.StepSize);
        Assert.Equal(result.InitialStepSize, path[0].StepSize);
        Assert.Equal(path[^1].SmoothedStepSize, result.Trajectory.StepSize);
        foreach (var boundary in new[] { 100, 150 })
        {
            Assert.Null(path[boundary - 1].SmoothedStepSize);
            var restart = path[boundary];
            IStepAdaptation fresh = adam ? new DiscountedAdam(restart.StepSize, options.TargetAcceptance)
                : new DualAveraging(restart.StepSize, options.TargetAcceptance);
            fresh.Update(restart.MeanAcceptance);
            Assert.Equal(fresh.StepSize, path[boundary + 1].StepSize);
            Assert.Equal(fresh.SmoothedStepSize, restart.SmoothedStepSize);
        }

        var draw = result.Trajectory.Transition(result.State, logged, token);
        var replay = control.Trajectory.Transition(control.State, plain, token);
        Assert.Equal(replay.State.Position.ToArray(), draw.State.Position.ToArray());
        Assert.Equal(path[^1].SmoothedStepSize, result.Trajectory.StepSize);
        Assert.Equal(200, path.Count);
        Assert.Equal(plain.NextUInt64(), logged.NextUInt64());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WorkerCountsAndCountedReplayPreserveTheSelectedOptimizer(bool adam)
    {
        var target = Target.Gaussian(rotated: false);
        var options = Fit.Options(98) with { Warmup = 200, Draws = 30 };
        var token = TestContext.Current.CancellationToken;
        var trial = new StepTrial(adam, includePaths: true);
        var control = NutsSampler.SampleRecorded(target.Model, options, cancellationToken: token);
        var serial = NutsSampler.SampleRecordedCore(target.Model, options, null, MassAdaptationMode.Position, token, trial.Optimizer);
        var parallel = NutsSampler.SampleRecordedCore(target.Model, options with { MaxDegreeOfParallelism = 4 },
            null, MassAdaptationMode.Position, token, trial.Optimizer);
        Assert.True(control.Succeeded);
        Assert.True(serial.Succeeded);
        Assert.True(parallel.Succeeded);
        Assert.Equal(!adam, Fit.SameChains(control.Sample, serial.Sample));
        Assert.True(Fit.SameChains(serial.Sample, parallel.Sample));

        var fit = Fit.Measure(target, options, MassAdaptationMode.Position, token, trial);
        Assert.NotNull(fit.Results);
        Assert.Equal(options.Chains, trial.Chains.Count);
        foreach (var chain in trial.Chains)
        {
            Assert.Equal([1, 101, 151], chain.Segments.Select(segment => segment.FirstTransition));
            Assert.Equal([99, 49, 50], chain.Segments.Select(segment => segment.Updates));
            Assert.Equal(options.Warmup, chain.Path!.Length);
            var sampled = serial.Sample.Chains[chain.Chain];
            Assert.Equal(sampled.StepSize, chain.Segments[^1].FinalEstimate);
            Assert.Equal(sampled.Diagnostics.ToArray().Average(d => d.MeanAcceptance), chain.RetainedAcceptance, 13);
        }
    }
}
