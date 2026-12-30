// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The trial in docs/bayesian-best-fit.md against known answers. No test here samples with NUTS.</summary>
public sealed class BestFitTrialTests
{
    // Chosen before the first comparison: an estimate within 1e-5 of its standard error, and each standard error within a
    // relative 1e-4, which allows for the finite differences.
    private const double PointTolerance = 1e-5;
    private const double ErrorTolerance = 1e-4;
    private const double FitTolerance = 1e-8;

    private const int Datasets = 1000;

    private static readonly double[] s_days = [0, 1, 3, 7, 14];

    [Fact]
    public void ABinomialModelMatchesTheReference()
    {
        var model = new Model();
        var start = model.Parameter("start", new Beta(2, 2));
        var rate = model.Parameter("rate", new Exponential(1));
        model.Observe("recalled", new Binomial(start * Exp(-rate * s_days)), Response.Binomial([51, 44, 35, 22, 12], 60));
        CheckReference("recall", model);
    }

    [Fact]
    public void ACustomModelMatchesTheReference() =>
        // Ten days say little. Both estimates are less than 1.96 standard errors above zero.
        CheckReference("orders", ZeroInflated([0, 0, 1, 0, 2, 0, 3, 0, 1, 0]), nearEdge: true);

    [Theory]
    [InlineData(1)]
    [InlineData(1e-6)]
    [InlineData(1e4)]
    public void AGaussianLineMatchesLeastSquaresInAnyUnits(double unit)
    {
        double[] x = [1, 2, 3, 4, 5, 6, 7, 8];
        double[] y = [2.1 * unit, 3.9 * unit, 6.2 * unit, 7.8 * unit, 10.1 * unit, 12.2 * unit, 13.7 * unit, 16.3 * unit];
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 10 * unit));
        var slope = model.Parameter("slope", new Normal(0, 10 * unit));
        var sd = model.Parameter("sd", new HalfNormal(5 * unit));
        model.Observe("y", new Normal(intercept + (slope * x), sd), y);

        // The best variance divides the sum of squares by the number of rows, not by the degrees of freedom.
        var sxx = x.Sum(value => (value - 4.5) * (value - 4.5));
        var b = x.Zip(y, (xi, yi) => (xi - 4.5) * yi).Sum() / sxx;
        var a = y.Average() - (4.5 * b);
        var variance = x.Zip(y, (xi, yi) => Math.Pow(yi - a - (b * xi), 2)).Sum() / 8;
        Check(BestFitTrial.TryFit(model), [a, b, Math.Sqrt(variance)],
            [Math.Sqrt(variance * ((1.0 / 8) + (4.5 * 4.5 / sxx))), Math.Sqrt(variance / sxx), Math.Sqrt(variance / 16)],
            -4 * (Math.Log(2 * Math.PI * variance) + 1));
    }

    [Theory]
    [InlineData(20, 1, 1)]
    [InlineData(0, 1, 0)]
    [InlineData(12, 0.5, 0.5)] // The best probability is 0.6, above the largest one that the prior allows.
    public void AnEstimateAtTheEdgeHasNoStandardError(int hits, double largest, double expected)
    {
        var model = new Model();
        model.Observe("hits", new Binomial(model.Parameter("p", new Uniform(0, largest))), Response.Binomial([hits], 20));
        var fit = BestFitTrial.TryFit(model);
        Assert.Null(fit.Failure);
        Assert.Equal(new BestFitEstimate("p", expected, null), Assert.Single(fit.Estimates));
    }

    // No prior in the first model depends on another parameter, so a rule about priors would let it through.
    [Theory]
    [InlineData(false, nameof(BestFitFailure.Flat))]
    [InlineData(true, nameof(BestFitFailure.Model))]
    public void GroupEffectsGiveNoEstimates(bool centered, string failure)
    {
        var groups = new Dimension("group", 3);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 2));
        var sd = model.Parameter("sd", new HalfNormal(1));
        var effects = centered
            ? model.Parameter("effect", new Normal(0, sd), groups)
            : sd * model.Parameter("z", new Normal(0, 1), groups);
        model.Observe("hits", new Binomial(Logistic(mean + effects)), Response.Binomial([12, 17, 6], 20));
        Assert.Equal(failure, BestFitTrial.TryFit(model).Failure.ToString());
    }

    [Fact]
    public void SwappingTheTwoSourcesOfAMixtureGivesTheSameFit()
    {
        double[] y = [-3.1, -2.8, -3.4, -2.9, -3.2, 2.9, 3.3, 3.1, 2.7, 3.0];
        var model = new Model();
        var share = model.Parameter("share", new Beta(2, 2));
        var first = model.Parameter("first", new Normal(0, 3));
        var second = model.Parameter("second", new Normal(0, 3));
        model.ObserveLogLikelihoods("y", LogAddExp(Log(share) + new Normal(first, 1).LogDensities(y),
            Log(1 - share) + new Normal(second, 1).LogDensities(y)), LikelihoodKind.Density, y);
        Assert.Equal(BestFitFailure.SeveralPeaks, BestFitTrial.TryFit(model).Failure);
    }

    [Fact]
    public void ALineThroughEveryPointGivesNoEstimates()
    {
        // As the standard deviation goes to zero, the density at the data has no limit.
        var model = new Model();
        var slope = model.Parameter("slope", new Normal(0, 10));
        model.Observe("y", new Normal(slope * new[] { 1.0, 2, 3 }, model.Parameter("sd", new HalfNormal(5))), [2, 4, 6]);
        Assert.NotNull(BestFitTrial.TryFit(model).Failure);
    }

    [Fact]
    public void ACustomLogDensityGivesNoEstimates()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.AddLogDensity(-x * x);
        Assert.Equal(BestFitFailure.Model, BestFitTrial.TryFit(model).Failure);
    }

    [Fact]
    public void EveryStartCanAgreeOnTheWrongPeak()
    {
        // This records a known gap. Three readings are near 0 and four near 20, so the higher peak is near 20. A search from
        // beyond 21 jumps over it to the lower one.
        var wrong = BestFitTrial.TryFit(TwoClusters(), count: 8);
        Assert.Null(wrong.Failure);
        Assert.Equal(0, wrong.Estimates[0].Value, 0.1);
        Assert.Equal(8, wrong.Reached);

        var right = BestFitTrial.TryFit(TwoClusters(), [[0], [5], [10], [15], [20]]);
        Assert.Null(right.Failure);
        Assert.Equal(20, right.Estimates[0].Value, 0.1);
        Assert.Equal(3, right.Reached);

        // By hand, moving from 20 to 0 swaps three distant readings for four, which costs about log(1 + 20²) = 6.
        Assert.Equal(6, right.LogLikelihood - wrong.LogLikelihood, 0.5);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(4, 250, 400)]
    [InlineData(8, 60, 160)]
    [InlineData(16, 1, 40)]
    [InlineData(32, 0, 5)]
    public void MoreStartsFindTheHigherPeakMoreOften(int starts, int least, int most)
    {
        var wrong = 0;
        Parallel.For(0, Datasets, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, seed =>
        {
            var fit = BestFitTrial.TryFit(TwoClusters(), seed: (ulong)seed, count: starts);
            if (fit.Failure is null && fit.Reached == starts && fit.Estimates[0].Value < 10)
            {
                Interlocked.Increment(ref wrong);
            }
        });
        TestContext.Current.TestOutputHelper!.WriteLine($"{starts} starts: {wrong} of {Datasets} seeds agree on the wrong peak.");
        Assert.InRange(wrong, least, most);
    }

    [Fact]
    public void AStandardErrorNearAnEdgeHasAWarning()
    {
        // Five results with a known variance of 1 and a mean square of 1.01, so the best spread between them is 0.1. By hand,
        // with V = 1 + s², the curvature in s is 2 n s² / V².
        var scale = Math.Sqrt(1.01);
        var fit = BestFitTrial.TryFit(Spread([-1.5 * scale, -0.5 * scale, 0, 0.5 * scale, 1.5 * scale]));
        Assert.Null(fit.Failure);
        Assert.Equal(0.1, fit.Estimates[1].Value, 1e-5);
        Assert.Equal(1.01 / Math.Sqrt(0.1), fit.Estimates[1].StandardError!.Value, 1e-3);
        Assert.False(fit.Estimates[0].NearEdge);
        Assert.True(fit.Estimates[1].NearEdge);

        // The likelihood itself rules out a spread above 1.95, where twice the fall in the log likelihood is 3.84.
        double LogLikelihood(double s) => -2.5 * (Math.Log(1 + (s * s)) + (1.01 / (1 + (s * s))));
        Assert.Equal(1.95, RootFinding.Brent(s => (2 * (LogLikelihood(0.1) - LogLikelihood(s))) - 3.84, 1, 3).X, 0.01);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheWarningFindsMostMisleadingStandardErrors()
    {
        // A standard error misleads here if the usual 95% interval is more than twice as long, or less than half as long, on
        // either side as the interval where twice the fall in the log likelihood is at most 3.84.
        int inside = 0, misleading = 0, missed = 0, warned = 0;
        Parallel.For(0, Datasets, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, i =>
        {
            var (y, excess) = SpreadData(new Philox(1434, (uint)i));
            if (excess <= 0)
            {
                return;
            }

            var estimate = BestFitTrial.TryFit(Spread(y)).Estimates[1];
            var best = Math.Sqrt(excess);
            double Fall(double s)
            {
                double before = 1 + excess, after = 1 + (s * s);
                return y.Length * (Math.Log(after / before) + (before / after) - 1);
            }

            var lower = Fall(0) <= 3.84 ? 0 : RootFinding.Brent(s => Fall(s) - 3.84, 0, best).X;
            var upper = RootFinding.Brent(s => Fall(s) - 3.84, best, 1e4).X;
            var half = 1.96 * estimate.StandardError!.Value;
            var misleads = (best - lower) / half is < 0.5 or > 2 || (upper - best) / half is < 0.5 or > 2;
            Interlocked.Increment(ref inside);
            Interlocked.Add(ref misleading, misleads ? 1 : 0);
            Interlocked.Add(ref warned, estimate.NearEdge ? 1 : 0);
            Interlocked.Add(ref missed, misleads && !estimate.NearEdge ? 1 : 0);
        });
        TestContext.Current.TestOutputHelper!.WriteLine(
            $"{inside} spreads inside the range: {misleading} misleading standard errors, {missed} without a warning, {warned} warnings.");
        Assert.InRange(misleading, Datasets / 20, inside);
        Assert.InRange(missed, 0, misleading / 20);
        Assert.InRange(warned, misleading - missed, inside - 1);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData("spread between results")]
    [InlineData("logistic regression")]
    [InlineData("recall")]
    [InlineData("negative binomial")]
    [InlineData("zero-inflated")]
    [InlineData("groups")]
    [InlineData("repeated predictor")]
    public void EveryDatasetIsClassifiedCorrectly(string kind)
    {
        var edges = 0;
        var wrong = new ConcurrentBag<string>();
        Parallel.For(0, Datasets, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, i =>
        {
            var (model, truth) = Simulate(kind, new Philox(1434, (uint)i));
            var fit = BestFitTrial.TryFit(model);
            if (truth is null)
            {
                // No finite value is best, so no element may look like an ordinary estimate.
                Interlocked.Increment(ref edges);
                if (fit.Failure is null && !Array.TrueForAll(fit.Estimates, estimate => estimate.AtEdge))
                {
                    wrong.Add($"dataset {i}: {string.Join(", ", (object[])fit.Estimates)}");
                }

                return;
            }

            if (Array.Exists(truth, value => value.AtEdge))
            {
                Interlocked.Increment(ref edges);
            }

            if (fit.Failure is not null || !fit.Estimates.Zip(truth).All(pair => Agrees(pair.First, pair.Second)))
            {
                wrong.Add($"dataset {i}: {fit.Failure} {string.Join(", ", (object[])fit.Estimates)}");
            }
        });
        TestContext.Current.TestOutputHelper!.WriteLine($"{kind}: {edges} of {Datasets} datasets have an estimate at an edge or none.");
        Assert.Empty(wrong);
        // The study must contain the failure that it is about, and unless every dataset has it, ordinary fits too.
        Assert.InRange(edges, Datasets / 20, kind is "groups" or "repeated predictor" ? Datasets : Datasets * 19 / 20);
    }

    // NaN stands for an estimate that has no formula.
    private static bool Agrees(BestFitEstimate actual, BestFitEstimate expected) => actual.AtEdge == expected.AtEdge
        && (double.IsNaN(expected.Value) || actual.Value == expected.Value
            || Math.Abs(actual.Value - expected.Value) <= PointTolerance * actual.StandardError);

    private static BestFitEstimate Inside(double value) => new("", value, double.NaN);

    private static BestFitEstimate Edge(double value) => new("", value, null);

    // A null truth means that no values fit best.
    private static (Model Model, BestFitEstimate[]? Truth) Simulate(string kind, Philox random) => kind switch
    {
        "spread between results" => SpreadStudy(random),
        "logistic regression" => LogisticStudy(random),
        "recall" => RecallStudy(random),
        "negative binomial" => NegativeBinomialStudy(random),
        "zero-inflated" => ZeroInflatedStudy(random),
        "groups" => GroupStudy(random),
        _ => RepeatedStudy(random),
    };

    private static int Between(Philox random, int least, int most) => least + (int)(random.NextDouble() * (most - least + 1));

    private static double Normal(Philox random) => NormalDistribution.Standard.Sample(random);

    private static Model TwoClusters()
    {
        var model = new Model();
        var center = model.Parameter("center", new Normal(0, 20));
        model.Observe("y", new StudentT(1, center, 1), [-0.2, 0, 0.2, 19.6, 19.9, 20.1, 20.4]);
        return model;
    }

    private static Model Spread(double[] y)
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 5));
        var spread = model.Parameter("spread", new HalfNormal(2));
        model.Observe("y", new Normal(mean, Sqrt(1 + (spread * spread))), y);
        return model;
    }

    // The results, and how far their mean squared deviation exceeds the known variance, 1.
    private static (double[] Y, double Excess) SpreadData(Philox random)
    {
        var sd = Math.Sqrt(1 + Math.Pow(1.5 * random.NextDouble(), 2));
        double[] y = [.. Enumerable.Range(0, Between(random, 3, 10)).Select(_ => 2 + (sd * Normal(random)))];
        var mean = y.Average();
        return (y, y.Average(value => (value - mean) * (value - mean)) - 1);
    }

    // The best spread is zero exactly when there is no excess.
    private static (Model, BestFitEstimate[]?) SpreadStudy(Philox random)
    {
        var (y, excess) = SpreadData(random);
        return (Spread(y), [Inside(y.Average()), excess <= 0 ? Edge(0) : Inside(Math.Sqrt(excess))]);
    }

    // With one predictor, no slope is best exactly when a threshold separates the outcomes or there is only one outcome.
    private static (Model, BestFitEstimate[]?) LogisticStudy(Philox random)
    {
        double[] x = [.. Enumerable.Range(0, Between(random, 6, 15)).Select(_ => Normal(random))];
        int[] hits = [.. x.Select(value => random.NextDouble() < 1 / (1 + Math.Exp(-1.5 * value)) ? 1 : 0)];
        var misses = x.Where((_, i) => hits[i] == 0).DefaultIfEmpty(double.NaN).ToArray();
        var others = x.Where((_, i) => hits[i] == 1).DefaultIfEmpty(double.NaN).ToArray();
        // A comparison with NaN is false, so an outcome that never occurs also counts as separated.
        var overlaps = misses.Max() > others.Min() && others.Max() > misses.Min();
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 2));
        var slope = model.Parameter("slope", new Normal(0, 2));
        model.Observe("hits", new Binomial(Logistic(intercept + (slope * x))), Response.Binomial(hits, 1));
        return (model, overlaps ? [Inside(double.NaN), Inside(double.NaN)] : null);
    }

    // The truth comes from a search with bounds on the declared scale, and from derivatives by hand.
    private static (Model, BestFitEstimate[]?) RecallStudy(Philox random)
    {
        const int People = 12;
        var trueStart = 0.7 + (0.3 * random.NextDouble());
        var trueRate = 0.02 + (0.2 * random.NextDouble());
        var recalled = Array.ConvertAll(s_days,
            day => new BinomialDistribution(People, trueStart * Math.Exp(-trueRate * day)).Sample(random));
        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var loss = 0.0;
            gradient.Clear();
            for (var i = 0; i < s_days.Length; i++)
            {
                var fall = Math.Exp(-point[1] * s_days[i]);
                var p = point[0] * fall;
                var forgotten = People - recalled[i];
                loss -= (recalled[i] == 0 ? 0 : recalled[i] * Math.Log(p)) + (forgotten == 0 ? 0 : forgotten * Math.Log(1 - p));
                var slope = (forgotten == 0 ? 0 : forgotten / (1 - p)) - (recalled[i] == 0 ? 0 : recalled[i] / p);
                gradient[0] += slope * fall;
                gradient[1] -= slope * p * s_days[i];
            }

            return loss;
        }

        var best = LbfgsB.Minimize(Loss, [0.6, 0.1], [1e-9, 0], [1, 50], new LbfgsOptions { GradientTolerance = 1e-9 }).Point.Span;
        var model = new Model();
        var start = model.Parameter("start", new Beta(2, 2));
        var rate = model.Parameter("rate", new Exponential(1));
        model.Observe("recalled", new Binomial(start * Exp(-rate * s_days)), Response.Binomial(recalled, People));
        return (model, [best[0] == 1 ? Edge(1) : Inside(best[0]), best[1] == 0 ? Edge(0) : Inside(best[1])]);
    }

    // The best precision is finite exactly when the variance exceeds the mean. See Aragón, Eberly and Eberly (1992),
    // https://doi.org/10.1016/0167-7152(92)90157-Z. Otherwise the best fit is a Poisson distribution.
    private static (Model, BestFitEstimate[]?) NegativeBinomialStudy(Philox random)
    {
        var shape = Math.Exp(3 * random.NextDouble());
        int[] counts = [.. Enumerable.Range(0, Between(random, 8, 27)).Select(_ =>
            new PoissonDistribution(4 * new GammaDistribution(shape, shape).Sample(random)).Sample(random))];
        var mean = counts.Average();
        var variance = counts.Average(count => (count - mean) * (count - mean));
        var model = new Model();
        model.Observe("counts", new NegativeBinomial(model.Parameter("mean", new Exponential(0.2)),
            model.Parameter("precision", new Exponential(0.1))), Response.Poisson(counts));
        return (model, [Inside(mean), variance <= mean ? Edge(double.PositiveInfinity) : Inside(double.NaN)]);
    }

    private static Model ZeroInflated(int[] counts)
    {
        var isZero = Array.ConvertAll(counts, count => count == 0 ? 1.0 : 0.0);
        var model = new Model();
        var idle = model.Parameter("idle", new Beta(2, 6));
        var rate = model.Parameter("rate", new Exponential(1));
        model.Observe("finished", new CustomCountDistribution("Zero-inflated Poisson", [idle, rate], (rows, p) =>
            LogAddExp(Log(p[0]) + Log(Expr.Constant(isZero)), Log(1 - p[0]) + new Poisson(p[1]).LogProbabilities(rows))),
            Response.Poisson(counts));
        return model;
    }

    // The best share of idle days is zero exactly when the number of zeros is at most the number that a Poisson distribution
    // with the same mean expects. Otherwise the mean of the positive counts gives the rate.
    private static (Model, BestFitEstimate[]?) ZeroInflatedStudy(Philox random)
    {
        var idle = 0.5 * random.NextDouble();
        var rate = 1 + (2 * random.NextDouble());
        var size = Between(random, 10, 29);
        int[] counts;
        do
        {
            counts = [.. Enumerable.Range(0, size).Select(_ =>
                random.NextDouble() < idle ? 0 : new PoissonDistribution(rate).Sample(random))];
        }
        while (counts.Max() < 2 || counts.Min() > 0);

        var zeros = counts.Count(count => count == 0);
        var mean = counts.Average();
        if (zeros <= size * Math.Exp(-mean))
        {
            return (ZeroInflated(counts), [Edge(0), Inside(mean)]);
        }

        var positive = counts.Sum() / (double)(size - zeros);
        var best = RootFinding.Brent(value => value + (positive * double.ExpM1(-value)), 1e-6, positive,
            new ScalarSolverOptions { AbsoluteTolerance = 1e-14 }).X;
        return (ZeroInflated(counts), [Inside(1 + ((size - zeros) / (size * double.ExpM1(-best)))), Inside(best)]);
    }

    // Any spread fits as well as any other, whatever the data.
    private static (Model, BestFitEstimate[]?) GroupStudy(Philox random)
    {
        int[] hits = [.. Enumerable.Range(0, Between(random, 2, 7)).Select(_ =>
            new BinomialDistribution(20, 1 / (1 + Math.Exp(-0.5 - Normal(random)))).Sample(random))];
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 2));
        var sd = model.Parameter("sd", new HalfNormal(1));
        var z = model.Parameter("z", new Normal(0, 1), new Dimension("group", hits.Length));
        model.Observe("hits", new Binomial(Logistic(mean + (sd * z))), Response.Binomial(hits, 20));
        return (model, null);
    }

    // Only the sum of the two slopes matters.
    private static (Model, BestFitEstimate[]?) RepeatedStudy(Philox random)
    {
        double[] x = [.. Enumerable.Range(0, 20).Select(_ => Normal(random))];
        int[] hits = [.. x.Select(_ => random.NextDouble() < 0.5 ? 1 : 0)];
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 2));
        var slopes = model.Parameter("slope", new Normal(0, 2), new Dimension("copy", 2));
        model.Observe("hits", new Binomial(Logistic(intercept + (slopes[0] * x) + (slopes[1] * x))), Response.Binomial(hits, 1));
        return (model, null);
    }

    private static void CheckReference(string name, Model model, bool nearEdge = false)
    {
        var expected = ReferenceFile.Load("best_fit.json").GetProperty(name);
        Check(BestFitTrial.TryFit(model), ReferenceFile.Doubles(expected.GetProperty("estimates")),
            ReferenceFile.Doubles(expected.GetProperty("standardErrors")), expected.GetProperty("logLikelihood").GetDouble(), nearEdge);
    }

    private static void Check(BestFitAttempt fit, double[] estimates, double[] errors, double logLikelihood,
        bool nearEdge = false)
    {
        Assert.Null(fit.Failure);
        Assert.Equal(BestFitTrial.Starts, fit.Reached);
        Assert.Equal(estimates.Length, fit.Estimates.Length);
        for (var i = 0; i < estimates.Length; i++)
        {
            Assert.Equal(estimates[i], fit.Estimates[i].Value, PointTolerance * errors[i]);
            Assert.Equal(errors[i], fit.Estimates[i].StandardError!.Value, ErrorTolerance * errors[i]);
            Assert.Equal(nearEdge, fit.Estimates[i].NearEdge);
        }

        Assert.Equal(logLikelihood, fit.LogLikelihood, FitTolerance);
    }
}
