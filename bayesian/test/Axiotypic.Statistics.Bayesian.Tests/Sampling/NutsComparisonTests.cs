// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Sampling;

public sealed class NutsComparisonTests
{
    [Fact]
    public void MissingDeepTailFailsEvenWhenMeansAndSecondMomentsAgree()
    {
        // One sixth below -3, no values below -6. All chains have mean zero and mean square nine.
        var a = Math.Sqrt(27);
        var rng = new Philox(918);
        double[][] chains = [.. Enumerable.Range(0, 4).Select(_ => Enumerable.Repeat(new[] { -a, 0, 0, a, 0, 0 }, 200)
            .SelectMany(row => row).OrderBy(_ => rng.NextUInt64()).ToArray())];
        var score = Score.Measure(new Reference("omega", 0, 9), chains);
        Assert.Equal(0, score.Mean.Estimate);
        Assert.Equal(9, score.MeanSquare.Estimate, 12);
        Assert.Equal(1.0 / 6, score.Tails!.BelowMinus3);
        Assert.Equal(0, score.Tails.BelowMinus6);
        Assert.Equal(["omega tails"], score.Failures());
        Assert.True(new FunnelTails(0.16, 0.023).Passes);
        Assert.False(new FunnelTails(0, 0.023).Passes);
    }

    [Fact]
    public void UndefinedDiagnosticsAndOutlyingMomentsFail()
    {
        var score = Score.Measure(new Reference("x", 0, 1), [[0, 0, 0, 0], [0, 0, 0, 0]]);
        Assert.Contains("x R-hat", score.Failures());
        Assert.Contains("x bulk ESS", score.Failures());
        Assert.Contains("x tail ESS", score.Failures());
        Assert.False(new Moment(1.01, 0, 0.2).Passes);
        Assert.True(new Moment(1, 0, 0.2).Passes);
        Assert.False(new Moment(0, 0, double.NaN).Passes);
    }

    [Fact]
    public void ARejectedStartWithOnlyANonfiniteGradientCountsOnce()
    {
        var options = Fit.Options(23) with { Chains = 1, Warmup = 1, Draws = 2, MaxDepth = 1, InitialStepSize = 1 };
        var rng = PhiloxStreams.Create(options.Seed, RandomStreamOperation.BayesianFit);
        var target = new FlatWithHole(2 * ((2 * rng.NextDouble()) - 1), finiteDensity: true);
        var counter = new Counter(target);
        var token = TestContext.Current.CancellationToken;
        var run = NutsSampler.SampleRecorded(counter, options, cancellationToken: token);
        Assert.True(run.Succeeded);
        Assert.Equal(1, counter.NonfiniteCalls);
        var work = Work.Measure(target, run.Record, run.Sample, counter.Calls, token);
        Assert.Equal(1, work.RejectedStarts);
        Assert.Equal(2 + work.WarmupCalls + work.SamplingCalls, counter.Calls);
    }

    [Fact]
    public void CounterIncludesRejectedSearchTrialAndSeparatesSteps()
    {
        var token = TestContext.Current.CancellationToken;
        var options = Fit.Options(15) with { Chains = 1, Warmup = 1, Draws = 2, MaxDepth = 1 };
        var rng = PhiloxStreams.Create(options.Seed, RandomStreamOperation.BayesianFit);
        var start = 2 * ((2 * rng.NextDouble()) - 1);
        var momentum = NormalDistribution.Standard.Sample(1, rng)[0];
        // At unit mass on a flat target the first trial is exactly start + momentum. Make only that point invalid.
        // The next trial at half the distance succeeds, so the search takes exactly two evaluations.
        var target = new FlatWithHole(start + momentum);
        var counter = new Counter(target);
        var run = NutsSampler.SampleRecorded(counter, options, cancellationToken: token);
        Assert.True(run.Succeeded);
        Assert.Equal(1, target.Rejections);
        Assert.Equal(1, counter.NonfiniteCalls);
        Assert.Equal(0.5, run.Record.Chains[0].Warmup!.InitialStepSize);
        var work = Work.Measure(target, run.Record, run.Sample, counter.Calls, token);
        Assert.Single(run.Record.Chains[0].Attempts);
        Assert.Equal(0, work.RejectedStarts);
        Assert.Equal(1, work.Searches);
        Assert.Equal(2, work.MinSearchCalls);
        Assert.Equal(2, work.MaxSearchCalls);
        Assert.Equal(1, work.WarmupSteps);
        Assert.Equal(3, work.WarmupCalls);
        Assert.Equal(2, work.SamplingSteps);
        Assert.Equal(2, work.SamplingCalls);
        Assert.Equal(6, counter.Calls);
    }

    private sealed class FlatWithHole(double hole, bool finiteDensity = false) : ILogDensity
    {
        public int CoordinateCount => 1;
        internal int Rejections { get; private set; }

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            if (position[0] == hole)
            {
                Rejections++;
                gradient[0] = double.NaN;
                return finiteDensity ? 0 : double.NegativeInfinity;
            }

            gradient[0] = 0;
            return 0;
        }
    }

    [Fact]
    public void AStepThatOverflowsBeforeTheEvaluationCostsNoGradient()
    {
        var token = TestContext.Current.CancellationToken;
        var options = Fit.Options(50) with
        {
            Chains = 1,
            Warmup = 1,
            Draws = 2,
            InitialStepSize = 4,
            MaxDepth = 1,
            AdaptMass = false,
        };
        var target = new OverflowingMomentum();
        var counter = new Counter(target);
        var run = NutsSampler.SampleRecorded(counter, options, cancellationToken: token);
        Assert.True(run.Succeeded);
        var work = Work.Measure(target, run.Record, run.Sample, counter.Calls, token);
        Assert.Equal(1, counter.Calls);
        Assert.Equal(0, work.Searches);
        Assert.Equal(0, work.MaxSearchCalls);
        Assert.Equal(1, work.WarmupDivergences);
        Assert.Equal(1, work.WarmupSteps);
        Assert.Equal(2, work.SamplingSteps);
        Assert.Equal(0, work.WarmupCalls);
        Assert.Equal(0, work.SamplingCalls);
    }

    private sealed class OverflowingMomentum : ILogDensity
    {
        public int CoordinateCount => 1;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            // The starting energy is finite. Even the first half step overflows the momentum.
            gradient[0] = double.MaxValue;
            return 0;
        }
    }

    [Fact]
    public void FailedStartsStillProduceAFitWithTheActualCallCount()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(Functions.Log(-1 - (x * x)));
        var target = new Target("invalid", model.Compile(), [new("x", 0, 1)]);
        var fit = Fit.Measure(target, Fit.Options(500), TestContext.Current.CancellationToken);
        Assert.Null(fit.Results);
        Assert.NotEmpty(fit.Failures);
        Assert.Equal(100, fit.StartAttempts);
        Assert.Equal(100, fit.CountedCalls);
        Assert.Equal(100, fit.NonfiniteCalls);
        Assert.False(fit.Passed);
    }

    [Fact]
    public void WorkerCountPreservesDrawsAndDiagnosticsAndAllWarmupWorkIsCharged()
    {
        var token = TestContext.Current.CancellationToken;
        var target = Target.Gaussian(rotated: true);
        var options = Fit.Options(78) with { Warmup = 40, Draws = 20 };
        var serial = NutsSampler.Sample(target.Model, options, cancellationToken: token);
        var parallel = NutsSampler.Sample(target.Model, options with { MaxDegreeOfParallelism = 4 },
            cancellationToken: token);
        Assert.True(Fit.SameChains(serial, parallel));

        var fit = Fit.Measure(target, options, token);
        var result = Assert.IsType<Assessment>(fit.Results);
        var work = result.Work;
        Assert.Equal(options.Chains, work.MetricRefreshes);
        Assert.Equal(2 * options.Chains, work.Searches);
        Assert.Equal(fit.CountedCalls, fit.StartAttempts + work.WarmupCalls + work.SamplingCalls);
        Assert.Equal(work.SamplingSteps, work.SamplingCalls);
        Assert.True(work.WarmupCalls > work.WarmupSteps);
        Assert.Equal(result.Scores.Min(s => s.Ranks.BulkEffectiveSampleSize) / fit.CountedCalls,
            result.Rates.BulkPerGradient);
        Assert.Equal(result.Scores.Min(s => s.Ranks.TailEffectiveSampleSize) / fit.CountedCalls,
            result.Rates.TailPerGradient);
    }

    [Fact]
    public void BothFunnelsGiveTheSameLogDensityAfterChangingCoordinates()
    {
        var left = Target.Funnel(centered: true).Model;
        var right = Target.Funnel(centered: false).Model;
        var gradient = new double[10];
        foreach (var omega in new[] { -6.0, 0, 6.0 })
        {
            var z = Enumerable.Repeat(1.0, 10).ToArray();
            var x = Enumerable.Repeat(Math.Exp(omega / 2), 10).ToArray();
            x[0] = z[0] = omega;
            var expected = right.Evaluate(z, gradient);
            Assert.Equal(expected, left.Evaluate(x, gradient) + (9 * omega / 2), 11);
            Assert.Equal(-omega / 9, gradient[0], 11);
        }
    }

    [Theory]
    [InlineData(false, 0.25, 0, 0, 4)]
    [InlineData(true, 0.125, 0.125, 2, -2)]
    public void GaussianAxesHaveTheDeclaredScales(bool rotated, double x1, double y1, double x2, double y2)
    {
        var target = Target.Gaussian(rotated).Model;
        var gradient = new double[2];
        var origin = target.Evaluate([0, 0], gradient);
        // The two rotated displacements are 1/sqrt(2) standard deviations along the principal axes.
        var expected = rotated ? 0.25 : 0.5;
        Assert.Equal(expected, origin - target.Evaluate([x1, y1], gradient), 12);
        Assert.Equal(expected, origin - target.Evaluate([x2, y2], gradient), 12);
        Assert.Equal(2 * expected, origin - target.Evaluate([x1 + x2, y1 + y2], gradient), 12);
    }

    [Fact]
    public void RadonScoresUseThePublishedParameterOrderAndReferenceErrors()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "published_posteriors.json");
        var target = Target.Radon(file);
        Assert.Equal(["alpha", "beta", "sigma_y"], target.Quantities.Select(q => q.Name));
        Assert.Equal(-0.5870352011, target.Quantities[1].Mean);
        Assert.Equal(0.626000204651446, target.Quantities[2].MeanSquare, 14);
        Assert.All(target.Quantities, q => Assert.True(q.MeanError > 0 && q.MeanSquareError > 0));
    }
}
