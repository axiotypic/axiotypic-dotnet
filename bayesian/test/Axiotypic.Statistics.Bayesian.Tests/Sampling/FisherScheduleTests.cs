// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class FisherScheduleTests
{
    [Fact]
    public void EveryPrefixMatchesDirectWeightsWithLargeOffsetsAndTies()
    {
        double[] x = [0, 0, 1, -2, 0.5, 0.5, 4, -1, 7, -0.25];
        double[] g = [3, 3, 3, 0, 1, 1, 2, 2, 5, 8];
        const double Offset = 1e12;
        var moments = new FisherMoments.Variation();
        var scores = new FisherMoments.Variation();
        var weights = new MomentWeights();
        for (var i = 0; i < x.Length; i++)
        {
            weights = weights.Discount(i + 1);
            moments.Add(Offset + x[i], weights);
            scores.Add(g[i], weights);
            var position = Direct(x.AsSpan(0, i + 1));
            var gradient = Direct(g.AsSpan(0, i + 1));
            Assert.Equal(position.Total, weights.Total, 12);
            Assert.Equal(position.Count, weights.EffectiveCount, 12);
            Assert.Equal(Offset + position.Mean, moments.Mean);
            Assert.Equal(gradient.Mean, scores.Mean, 12);
            if (i == 0)
            {
                Assert.Equal(0, weights.VarianceDivisor);
                Assert.Equal(0, moments.Squares);
                Assert.Equal(0, scores.Squares);
                continue;
            }

            Assert.Equal(position.Variance, moments.Squares / weights.VarianceDivisor, 11);
            Assert.Equal(gradient.Variance, scores.Squares / weights.VarianceDivisor, 11);
        }
    }

    [Fact]
    public void LongRunsUseFixedStorageAndRetainTheWeightedVariance()
    {
        var x = Enumerable.Range(0, 100000).Select(i => (double)(i % 17)).ToArray();
        var expected = Direct(x);
        var moments = new FisherMoments.Variation();
        var weights = new MomentWeights();
        var before = AllocationCounter.Start();
        for (var i = 0; i < x.Length; i++)
        {
            weights = weights.Discount(i + 1);
            moments.Add(x[i], weights);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(expected.Mean, moments.Mean, 9);
        Assert.Equal(expected.Variance, moments.Squares / weights.VarianceDivisor, 9);
        Assert.Equal(1, weights.EffectiveCount / expected.Count, 10);
    }

    [Fact]
    public void DiscountSurvivesBoundariesAndTracksAChangeOfScale()
    {
        var smooth = new MassAdaptation(3, 200, MassAdaptationMode.SmoothFisher);
        var sparse = new MassAdaptation(3, 200, MassAdaptationMode.DiscountedFisher);
        var x = new List<double>();
        var g = new List<double>();
        for (var i = 1; i <= 200; i++)
        {
            var sign = i % 2 == 0 ? 1.0 : -1.0;
            var scale = i <= 100 ? 0.25 : 4;
            double[] position = [scale * sign, sign, 2];
            double[] gradient = [-sign / scale, 3, 7];
            var change = smooth.Observe(i, position, gradient);
            var boundary = sparse.Observe(i, position, gradient);
            Assert.Equal(i is 100 or 150, smooth.RestartStep);
            Assert.Equal(i is 100 or 150, sparse.RestartStep);
            if (i is > 75 and <= 150)
            {
                x.Add(position[0]);
                g.Add(gradient[0]);
            }

            if (i is < 100 or > 150)
            {
                Assert.Null(change);
                Assert.Null(boundary);
                continue;
            }

            Assert.NotNull(change);
            var q = Direct([.. x]);
            var score = Direct([.. g]);
            var n = q.Count;
            var raw = Math.Sqrt(q.Variance / score.Variance);
            Assert.Equal((n * raw + 0.005) / (n + 5), change[0], 11);
            // The tied score falls back to the unbiased weighted position variance.
            var unit = Direct([.. x.Select(Math.Sign).Select(s => (double)s)]);
            Assert.Equal((n * unit.Variance + 0.005) / (n + 5), change[1], 11);
            Assert.Equal(0.005 / (n + 5), change[2], 14);
            if (i is 100 or 150)
            {
                Assert.Equal(change, boundary);
            }
            else
            {
                Assert.Null(boundary);
            }
        }

        Assert.Equal(51, smooth.Updates);
        Assert.Equal(2, sparse.Updates);
    }

    [Theory]
    [InlineData(19, 0, 0)]
    [InlineData(20, 1, 1)]
    [InlineData(149, 1, 1)]
    [InlineData(150, 1, 1)]
    [InlineData(200, 51, 2)]
    [InlineData(500, 351, 4)]
    public void OnlyBoundariesRestartTheStepAndSamplingKeepsTheLastMetric(int iterations, int updates, int restarts)
    {
        var options = Fit.Options(79) with { Warmup = iterations };
        var target = Target.Gaussian(rotated: false);
        var integrator = new LeapfrogIntegrator(target.Model);
        var start = integrator.CreateState([0.1, -1], [0, 0]);
        var token = TestContext.Current.CancellationToken;
        var rng = new Philox(options.Seed);
        var warm = NutsWarmup.RunChain(start, rng, options, MassAdaptationMode.SmoothFisher, out var actual, token);
        Assert.Equal(restarts, actual);
        Assert.Equal(updates, warm.MassUpdates);
        var final = warm.Trajectory.Integrator;
        var mass = final.InverseMass.ToArray();
        Assert.Equal(updates == 0, ReferenceEquals(integrator, final));
        Assert.All(mass, value => Assert.True(double.IsFinite(value) && value > 0));
        var state = warm.State;
        for (var draw = 0; draw < 10; draw++)
        {
            state = warm.Trajectory.Transition(state, rng, token).State;
            Assert.Same(final, state.Integrator);
            Assert.Equal(mass, final.InverseMass.ToArray());
        }
    }

    [Fact]
    public void EveryRefreshIsChargedButExtraRefreshesDoNotTriggerSearches()
    {
        var target = Target.Gaussian(rotated: false);
        var options = Fit.Options(92) with { Warmup = 200, Draws = 30, InitialStepSize = 0.25 };
        var token = TestContext.Current.CancellationToken;
        foreach (var mode in new[] { MassAdaptationMode.WindowedFisher, MassAdaptationMode.DiscountedFisher,
            MassAdaptationMode.SmoothFisher })
        {
            var trial = ScheduleTrial.Measure(target, options, mode, token);
            var work = Assert.IsType<Assessment>(trial.Fit.Results).Work;
            Assert.Equal(8, trial.Restarts);
            Assert.Equal(8, work.Searches);
            Assert.Equal(mode == MassAdaptationMode.SmoothFisher ? 204 : 8, work.MetricRefreshes);
            Assert.Equal(trial.Fit.CountedCalls, trial.Fit.StartAttempts + work.WarmupCalls + work.SamplingCalls);
            Assert.Equal(work.WarmupCalls - work.WarmupSteps - work.MetricRefreshes, work.MinSearchCalls);
            var serial = NutsSampler.SampleRecordedCore(target.Model, options, null, mode, token);
            var parallel = NutsSampler.SampleRecordedCore(target.Model, options with { MaxDegreeOfParallelism = 4 },
                null, mode, token);
            Assert.True(serial.Succeeded);
            Assert.True(parallel.Succeeded);
            Assert.True(Fit.SameChains(serial.Sample, parallel.Sample));
        }
    }

    [Fact]
    public void SpreadAveragesLogVariancesAcrossCoordinates()
    {
        // Two log masses separated by 2 have sample variance 2. The other coordinate is fixed.
        Assert.Equal(1, ScheduleTrial.Spread([[1, 7], [Math.Exp(2), 7]]), 13);
        Assert.Equal(1, ScheduleTrial.Spread([[3, 1], [3 * Math.Exp(2), 1]]), 13);
    }

    // Compute each weight from the sum of subsequent discount exponents, then center in a second pass.
    private static (double Mean, double Variance, double Total, double Count) Direct(ReadOnlySpan<double> values)
    {
        var weights = new double[values.Length];
        var exponent = 0.0;
        var sum = 0.0;
        for (var i = values.Length - 1; i >= 0; i--)
        {
            weights[i] = Math.Exp(exponent);
            sum += weights[i] * values[i];
            exponent -= 2.0 / (i + 1);
        }

        var total = weights.Sum();
        var squared = weights.Sum(w => w * w);
        var mean = sum / total;
        var variance = 0.0;
        for (var i = 0; i < values.Length; i++)
        {
            variance += weights[i] * Math.Pow(values[i] - mean, 2);
        }

        return (mean, values.Length == 1 ? 0 : variance / (total - squared / total), total, total * total / squared);
    }
}
