// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class SmoothFisherTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(35184372088832.0)]
    public void EveryPrefixMatchesDirectlyWeightedCenteredSums(double offset)
    {
        double[] q = [3, 3, -1, 8, 0, 0, 0, -2, 10, -1, 2, 2];
        double[] g = [-5, -5, -5, -5, 2, 7, 2, 0, -1, 6, 4, 4];
        var weights = new MomentWeights();
        Assert.Equal(0, weights.EffectiveCount);
        Assert.Equal(0, weights.VarianceDivisor);
        var positions = new FisherMoments.Variation();
        var gradients = new FisherMoments.Variation();
        var pair = new FisherMoments();
        for (var i = 0; i < q.Length; i++)
        {
            weights = weights.Discount(i + 1, strong: true);
            positions.Add(offset + q[i], weights);
            gradients.Add(g[i] - offset, weights);
            pair.Add(offset + q[i], g[i] - offset, weights);
            var w = DirectWeights(i + 1);
            var total = w.Sum();
            var squares = w.Sum(x => x * x);
            var divisor = total - squares / total;
            Assert.Equal(total, weights.Total, 12);
            Assert.Equal(total * total / squares, weights.EffectiveCount, 12);
            Assert.Equal(divisor, weights.VarianceDivisor, 12);
            var meanQ = w.Select((x, j) => x * q[j]).Sum() / total;
            var meanG = w.Select((x, j) => x * g[j]).Sum() / total;
            Assert.Equal(offset + meanQ, positions.Mean, 10);
            Assert.Equal(meanG - offset, gradients.Mean, 10);
            if (i == 0)
            {
                continue;
            }

            var varQ = Variance(w, q);
            var varG = Variance(w, g);
            Assert.Equal(varQ, positions.Variance(weights.VarianceDivisor), 10);
            Assert.Equal(varG, gradients.Variance(weights.VarianceDivisor), 10);
            Assert.Equal(varG == 0 ? varQ : Math.Sqrt(varQ / varG), pair.EstimateWithDivisor(weights.VarianceDivisor), 10);
        }
    }

    // Reconstruct each final weight independently. Observation k experiences all discounts after k.
    private static double[] DirectWeights(int n) => Enumerable.Range(1, n)
        .Select(k => Math.Exp(-3 * Enumerable.Range(k + 1, n - k).Sum(j => 1.0 / j))).ToArray();

    private static double Variance(double[] w, double[] values)
    {
        var total = w.Sum();
        var mean = w.Select((x, j) => x * values[j]).Sum() / total;
        return w.Select((x, j) => x * Math.Pow(values[j] - mean, 2)).Sum() / (total - w.Sum(x => x * x) / total);
    }

    [Fact]
    public void ChangingScaleCarriesHistoryAcrossRestartsAndTracksTheNewScale()
    {
        var smooth = new MassAdaptation(3, 200, MassAdaptationMode.EarlySmoothFisher);
        var discounted = new MassAdaptation(3, 200, MassAdaptationMode.StrongDiscountFisher);
        var q = new double[75];
        var g = new double[75];
        for (var i = 0; i < q.Length; i++)
        {
            q[i] = (i % 2 == 0 ? 1 : -1) * (i < 25 ? 0.125 : 8);
            g[i] = i < 25 ? -64 * q[i] : -q[i] / 64;
            double[] positions = [q[i], 7, q[i]];
            double[] scores = [g[i], g[i], -2];
            var actual = smooth.Observe(i + 76, positions, scores);
            var control = discounted.Observe(i + 76, positions, scores);
            if (i < 9)
            {
                Assert.Null(actual);
                Assert.Null(control);
                continue;
            }

            Assert.NotNull(actual);
            var w = DirectWeights(i + 1);
            var effective = w.Sum() * w.Sum() / w.Sum(x => x * x);
            double Shrink(double estimate) => (effective * estimate + 0.005) / (effective + 5);
            Assert.Equal(Shrink(Math.Sqrt(Variance(w, q) / Variance(w, g))), actual[0], 10);
            Assert.Equal(Shrink(0), actual[1], 12);
            Assert.Equal(Shrink(Variance(w, q)), actual[2], 10);
            if (i is 24 or 74)
            {
                Assert.Equal(actual, control);
            }
            else
            {
                Assert.Null(control);
            }
        }
    }

    [Fact]
    public void LongDiscountedHistoryTakesConstantStorageEvenAtExtremeScale()
    {
        var weights = new MomentWeights();
        var pair = new FisherMoments();
        var start = AllocationCounter.Start();
        for (var i = 0; i < 100_000; i++)
        {
            weights = weights.Discount(i + 1, strong: true);
            var q = Math.ScaleB(i % 2 == 0 ? 1 : -1, 900);
            pair.Add(q, -q / 16, weights);
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(0, bytes);
        Assert.InRange(weights.EffectiveCount, 43_750, 43_752);
        Assert.Equal(16, pair.EstimateWithDivisor(weights.VarianceDivisor), 12);
    }

    [Theory]
    [InlineData(20, 13, 18)]
    [InlineData(100, 25, 90)]
    [InlineData(150, 85, 100)]
    [InlineData(500, 85, 450)]
    public void SmoothRefreshesOnlyBetweenTheBuffers(int iterations, int first, int last)
    {
        var mass = new MassAdaptation(1, iterations, MassAdaptationMode.EarlySmoothFisher);
        var restarts = new List<int>();
        for (var i = 1; i <= iterations; i++)
        {
            var metric = mass.Observe(i, [i], [-i]);
            Assert.Equal(i >= first && i <= last, metric is not null);
            if (mass.RestartStep)
            {
                restarts.Add(i);
            }
        }

        Assert.Equal(last - first + 1, mass.Updates);
        Assert.Equal<int>(iterations == 500 ? [100, 150, 250, 450] : [last], restarts);
    }

    [Theory]
    [InlineData(19, false)]
    [InlineData(20, true)]
    [InlineData(500, false)]
    public void SearchesStayAtTheWindowBoundariesAndSamplingUsesTheFrozenMetric(int iterations, bool supplyStep)
    {
        var token = TestContext.Current.CancellationToken;
        var target = new Counter(Target.Gaussian(false).Model);
        var start = new LeapfrogIntegrator(target).CreateState([0.1, 0.5], [0, 0]);
        var options = Fit.Options(513) with { Warmup = iterations, InitialStepSize = supplyStep ? 0.1 : null };
        foreach (var schedule in new[] { MassAdaptationMode.WindowedFisher, MassAdaptationMode.StrongDiscountFisher,
            MassAdaptationMode.EarlySmoothFisher })
        {
            var rng = new Philox(513);
            var audit = new SearchAudit(target);
            var before = target.Calls;
            var warm = NutsWarmup.RunChain(start, rng, options, schedule, out var restarts, token, searches: audit);
            int[] searches = iterations switch { 19 => [0], 20 => [18], _ => [0, 100, 150, 250, 450] };
            Assert.Equal(searches, audit.Iterations);
            Assert.Equal(searches.Length - (supplyStep ? 0 : 1), restarts);
            var refreshes = schedule == MassAdaptationMode.EarlySmoothFisher
                ? iterations switch { 19 => 0, 20 => 6, _ => 366 }
                : searches.Length - (supplyStep ? 0 : 1);
            Assert.Equal(refreshes, warm.MassUpdates);
            var attempts = warm.LeapfrogSteps + audit.Calls + refreshes;
            Assert.InRange(target.Calls - before, attempts - warm.Divergences, attempts);
            var frozen = warm.Trajectory.Integrator;
            var diagonal = frozen.InverseMass.ToArray();
            Assert.All(diagonal, x => Assert.True(double.IsFinite(x) && x > 0));
            var state = warm.State;
            for (var i = 0; i < 20; i++)
            {
                state = warm.Trajectory.Transition(state, rng, token).State;
                Assert.Same(frozen, state.Integrator);
                Assert.Equal(diagonal, frozen.InverseMass.ToArray());
            }
        }
    }

    [Theory]
    [InlineData(false, 100)]
    [InlineData(true, 19)]
    public void NoMassWindowLeavesAllRetainedDrawsUnchanged(bool adapt, int iterations)
    {
        var target = Target.Gaussian(true).Model;
        var token = TestContext.Current.CancellationToken;
        var options = Fit.Options(153) with { AdaptMass = adapt, Warmup = iterations, Draws = 20 };
        var baseline = NutsSampler.Sample(target, options, cancellationToken: token);
        foreach (var schedule in new[] { MassAdaptationMode.StrongDiscountFisher, MassAdaptationMode.EarlySmoothFisher })
        {
            var trial = NutsSampler.SampleRecordedCore(target, options, null, schedule, token);
            Assert.True(trial.Succeeded);
            Assert.True(Fit.SameChains(baseline, trial.Sample));
        }
    }

    [Fact]
    public void SmoothFitsReplayAcrossWorkersAndAccountForSearchAndMetricCallsSeparately()
    {
        var target = Target.Gaussian(true);
        var token = TestContext.Current.CancellationToken;
        var options = Fit.Options(119) with { Warmup = 100, Draws = 20 };
        var one = NutsSampler.SampleRecordedCore(target.Model, options, null, MassAdaptationMode.EarlySmoothFisher, token);
        var many = NutsSampler.SampleRecordedCore(target.Model, options with { MaxDegreeOfParallelism = 4 },
            null, MassAdaptationMode.EarlySmoothFisher, token);
        Assert.True(one.Succeeded && many.Succeeded);
        Assert.True(Fit.SameChains(one.Sample, many.Sample));
        var fit = Fit.Measure(target, options, MassAdaptationMode.EarlySmoothFisher, token);
        Assert.NotNull(fit.Results);
        var work = fit.Results.Work;
        Assert.Equal(66 * options.Chains, work.MetricRefreshes);
        Assert.Equal(2 * options.Chains, work.Searches);
        Assert.InRange(work.Metrics.Sum(m => m.SearchCalls), work.MinSearchCalls, work.MaxSearchCalls);
        foreach (var chain in one.Sample.Chains)
        {
            var metric = work.Metrics[chain.Index];
            Assert.Equal<int>([0, 90], metric.SearchAt);
            Assert.Equal(chain.InverseMass.ToArray(), metric.InverseMass);
        }

        Assert.Equal(fit.CountedCalls, fit.StartAttempts + work.WarmupCalls + work.SamplingCalls);
    }
}
