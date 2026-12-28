// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class FinalStepTests
{
    [Fact]
    public void DiscountedStepsMatchExplicitlyWeightedErrors()
    {
        var adam = new DiscountedAdam(0.125, 0.8, StepProtocol.Final);
        double[] acceptances = [0.5, 1, 0, 0.8, 0.95];
        var expected = 0.125;
        for (var t = 1; t <= acceptances.Length; t++)
        {
            // Sum the entire history, normalized by its geometric weights. No recursive moments.
            var indices = Enumerable.Range(0, t);
            double Weighted(double beta, int power) =>
                indices.Sum(i => Math.Pow(beta, t - 1 - i) * Math.Pow(0.8 - acceptances[i], power))
                / indices.Sum(i => Math.Pow(beta, t - 1 - i));
            expected *= Math.Exp(-0.5 * Weighted(0.9, 1) / (Math.Sqrt(Weighted(0.999, 2)) + 1e-8)
                / Math.Sqrt(t));
            adam.Update(acceptances[t - 1]);
            Assert.Equal(expected, adam.StepSize, 13);
            Assert.Equal(adam.StepSize, adam.SmoothedStepSize);
        }
    }

    [Theory]
    [InlineData(0, -1)]
    [InlineData(0.8, 0)]
    [InlineData(1, 1)]
    public void PersistentErrorMovesInTheRightDirectionWithDecreasingLogIncrements(double acceptance, int sign)
    {
        var adam = new DiscountedAdam(1, 0.8, StepProtocol.Final);
        var previous = double.PositiveInfinity;
        for (var i = 0; i < 100; i++)
        {
            var before = adam.StepSize;
            adam.Update(acceptance);
            var change = Math.Log(adam.StepSize / before);
            Assert.Equal(sign, Math.Sign(change));
            Assert.True(sign == 0 || Math.Abs(change) < previous);
            previous = Math.Abs(change);
        }
    }

    [Fact]
    public void OscillatingErrorsProduceShrinkingOscillations()
    {
        var adam = new DiscountedAdam(1, 0.5, StepProtocol.Final);
        var first = 0.0;
        for (var i = 0; i < 1000; i++)
        {
            var before = adam.StepSize;
            adam.Update(i % 2);
            var change = Math.Log(adam.StepSize / before);
            Assert.Equal(i % 2 == 0 ? -1 : 1, Math.Sign(change));
            if (i == 0)
            {
                first = Math.Abs(change);
            }
            else if (i >= 990)
            {
                Assert.True(Math.Abs(change) < first / 100);
            }
        }
    }

    [Fact]
    public void InvalidInputsDoNotAdvanceTheOptimizer()
    {
        foreach (var value in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity, -1.0, 0, double.Epsilon })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DiscountedAdam(value, 0.8, StepProtocol.Final));
        }

        var adam = new DiscountedAdam(1, 0.8, StepProtocol.Final);
        foreach (var value in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity, -0.1, 1.1 })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new DiscountedAdam(1, value, StepProtocol.Final));
            Assert.Throws<ArgumentOutOfRangeException>(() => adam.Update(value));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => new DiscountedAdam(1, 0, StepProtocol.Final));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DiscountedAdam(1, 1, StepProtocol.Final));
        adam.Update(0.3);
        Assert.Equal(Math.Exp(-0.25 / (0.5 + 1e-8)), adam.StepSize, 14);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATraceReplaysTheActualTransitionsWithoutConsumingRandomNumbers(bool useAdam)
    {
        var target = new Counter(Target.Gaussian(false).Model);
        var start = new LeapfrogIntegrator(target).CreateState([0.25, -1], [0, 0]);
        var options = Fit.Options(37) with { Warmup = 200 };
        var token = TestContext.Current.CancellationToken;
        var path = new List<WarmupStep>();
        var rng = new Philox(37);
        var method = new StepTrial(useAdam, includePaths: true, StepProtocol.Final).Optimizer;
        var warm = NutsWarmup.RunChain(start, rng, options, MassAdaptationMode.Position, out _, token, method, path.Add);
        var trace = StepUpdate.Trace(path);
        var calls = target.Calls - 1;
        var replay = new Philox(37);
        var expected = useAdam
            ? NutsWarmup.RunChain(start, replay, options, MassAdaptationMode.Position, out _, token, method)
            : NutsWarmup.RunAdaptive(start, replay, options.Warmup, options.TargetAcceptance, cancellationToken: token);
        Assert.Equal(calls, target.Calls - calls - 1);
        Assert.Equal(200, trace.Length);
        Assert.Equal<int>([100, 150], trace.Where(t => !t.Estimate.HasValue).Select(t => t.Iteration));
        Assert.Equal(warm.InitialStepSize, trace[0].Step);
        Assert.Equal(warm.MeanAcceptance, trace.Sum(t => t.Acceptance) / trace.Length);
        IStepAdaptation Fresh(double step) => useAdam
            ? new DiscountedAdam(step, options.TargetAcceptance, StepProtocol.Final) : new DualAveraging(step, options.TargetAcceptance);
        var optimizer = Fresh(warm.InitialStepSize);
        foreach (var point in trace)
        {
            Assert.Equal(optimizer.StepSize, point.Step);
            if (point.Estimate is null)
            {
                optimizer = Fresh(point.Next);
                continue;
            }

            optimizer.Update(point.Acceptance);
            Assert.Equal(optimizer.SmoothedStepSize, point.Estimate.Value);
            Assert.Equal(point.Iteration == options.Warmup ? optimizer.SmoothedStepSize : optimizer.StepSize, point.Next);
        }

        var frozen = trace[^1].Next;
        Assert.Equal(expected.Trajectory.StepSize, frozen);
        Assert.Equal(expected.LeapfrogSteps, warm.LeapfrogSteps);
        var left = warm.State;
        var right = expected.State;
        for (var i = 0; i < 10; i++)
        {
            Assert.True(left.Position.SequenceEqual(right.Position));
            left = warm.Trajectory.Transition(left, rng, token).State;
            right = expected.Trajectory.Transition(right, replay, token).State;
            Assert.Equal(frozen, warm.Trajectory.StepSize);
        }

        Assert.Equal(replay.NextUInt64(), rng.NextUInt64());
    }

    [Fact]
    public void DisabledTrialMatchesTheDriverAndAdamReplaysAcrossWorkers()
    {
        var target = Target.Gaussian(true);
        var token = TestContext.Current.CancellationToken;
        var options = Fit.Options(333) with { Warmup = 100, Draws = 20 };
        var baseline = NutsSampler.Sample(target.Model, options, cancellationToken: token);
        var study = new StepTrial(adam: true, includePaths: false, StepProtocol.Final);
        var off = NutsSampler.SampleRecordedCore(target.Model, options, null, MassAdaptationMode.Position, token);
        var serial = NutsSampler.SampleRecordedCore(target.Model, options, null, MassAdaptationMode.Position, token, study.Optimizer);
        var parallel = NutsSampler.SampleRecordedCore(target.Model, options with { MaxDegreeOfParallelism = 4 },
            null, MassAdaptationMode.Position, token, study.Optimizer);
        Assert.True(off.Succeeded && serial.Succeeded && parallel.Succeeded);
        Assert.True(Fit.SameChains(baseline, off.Sample));
        Assert.True(Fit.SameChains(serial.Sample, parallel.Sample));
        Assert.NotEqual(baseline.Chains[0].StepSize, serial.Sample.Chains[0].StepSize);
        var fit = Fit.Measure(target, options, MassAdaptationMode.Position, token, study);
        Assert.NotNull(fit.Results);
        Assert.Equal(options.Chains, study.Chains.Count);
        foreach (var chain in serial.Sample.Chains)
        {
            var tuning = study.Chains[chain.Index];
            Assert.Equal(chain.StepSize, tuning.Segments[^1].FinalEstimate);
            Assert.Equal<int>([89, 10], tuning.Segments.Select(s => s.Updates));
            Assert.Equal(chain.Diagnostics.ToArray().Average(d => d.MeanAcceptance), tuning.RetainedAcceptance, 13);
        }
    }

    [Fact]
    public void SettlingRequiresAnUninterruptedSuffixOfAtLeastFiveEstimates()
    {
        static StepSegment Measure(params double[] steps) =>
            StepSegment.Measure(1, steps.Select(s => new WarmupStep(s, 0.8, s)).ToArray(), StepProtocol.Final);

        Assert.Null(Measure(1, 1, 1, 1).SettledAt);
        Assert.Null(Measure(1, 1, 0.8, 1, 1, 1, 1).SettledAt);
        Assert.Equal(3, Measure(1, 1.21, 1.2, 1 / 1.2, 1, 1, 1).SettledAt);
    }
}
