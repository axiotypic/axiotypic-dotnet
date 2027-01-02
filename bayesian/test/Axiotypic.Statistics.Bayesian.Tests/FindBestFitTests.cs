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

/// <summary>
/// Compares <see cref="Model.FitMaximumLikelihood(BestFitOptions, IReadOnlyList{double[]}, CancellationToken)"/> with known answers. No test
/// here samples with NUTS.
/// </summary>
public sealed class FindBestFitTests
{
    // Chosen before the first comparison: an estimate within 1e-5 of its standard error, and each standard error within a
    // relative 1e-4, which allows for the finite differences.
    private const double PointTolerance = 1e-5;
    private const double ErrorTolerance = 1e-4;
    private const double FitTolerance = 1e-8;

    private const int Datasets = 1000;

    // How many facts each person tries to recall in a simulated dataset.
    private const int Facts = 12;

    private static readonly double[] s_days = [0, 1, 3, 7, 14];

    private static readonly BestFitOptions s_options = new(1434);

    private static BestFitResult Fit(Model model, BestFitOptions? options = null, double[][]? starts = null) =>
        model.FitMaximumLikelihood(options ?? s_options, starts, TestContext.Current.CancellationToken);

    private static BestFitResult FitFrom(Model model, BestFitOptions options, params IReadOnlyDictionary<string, double[]>[] sets) =>
        model.FitMaximumLikelihood(options, sets, TestContext.Current.CancellationToken);

    private static Dictionary<string, double[]> Values(params (string Name, double[] Values)[] starts) =>
        starts.ToDictionary(start => start.Name, start => start.Values);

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
    public void OneFailureInManyTrialsRetainsTheBinomialStandardError()
    {
        const int Trials = 1_600_000_000;
        var model = new Model();
        var p = model.Parameter("p", new Beta(1, 1));
        model.Observe("hits", new Binomial(p), Response.Binomial([Trials - 1], Trials));
        var fit = Fit(model, s_options with { Searches = 1 }, [[Math.Log(Trials - 1)]]).GetFitOrThrow();

        // At the maximum, p = 1 - 1/n and the standard error is sqrt(p (1 - p) / n).
        var expected = Math.Sqrt(1 - 1.0 / Trials) / Trials;
        Assert.Equal(expected, fit["p"].StandardError!.Value, ErrorTolerance * expected);
        Assert.Equal(RangePosition.NearEdge, fit["p"].Position);
    }

    [Fact]
    public void ACustomModelMatchesTheReference() =>
        // Ten days say little. Both estimates are less than 1.96 standard errors above zero.
        CheckReference("orders", ZeroInflated([0, 0, 1, 0, 2, 0, 3, 0, 1, 0]), nearEdge: true);

    [Theory]
    [InlineData(1)]
    [InlineData(1e-8)]
    [InlineData(1e4)]
    [InlineData(1e8)] // The tolerance of a search is an absolute slope. Here every search first stops near its start.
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
        Check(Fit(model), [a, b, Math.Sqrt(variance)],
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
        var fit = Fit(model).GetFitOrThrow();
        Assert.Equal(new BestFitEstimate("p", expected, null, RangePosition.AtEdge), Assert.Single(fit.Estimates));
    }

    // The two models are the same, so they must give the same answer. In the first, the observations do not use the spread. In
    // the second, no prior depends on another parameter, so a rule about priors would let it through.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GroupEffectsLeaveTheLikelihoodFlat(bool centered)
    {
        var groups = new Dimension("group", 3);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 2));
        var sd = model.Parameter("sd", new HalfNormal(1));
        var effects = centered
            ? model.Parameter("effect", new Normal(0, sd), groups)
            : sd * model.Parameter("z", new Normal(0, 1), groups);
        model.Observe("hits", new Binomial(Logistic(mean + effects)), Response.Binomial([12, 17, 6], 20));
        var result = Fit(model);
        Assert.IsType<FlatLikelihood>(result.Value);
        var message = Assert.Throws<InvalidOperationException>(result.GetFitOrThrow).Message;
        Assert.Equal(centered, message.Contains("'sd'", StringComparison.Ordinal));
    }

    // If x separates the outcomes, the slope has no limit, and then every intercept between the two sides fits as well. If
    // every person fails, the start is zero and any rate fits.
    [Fact]
    public void AnEdgeThatMakesAnotherParameterIrrelevantLeavesTheLikelihoodFlat()
    {
        double[] x = [-2, -1, 1, 2];
        var separated = new Model();
        var logOdds = separated.Parameter("intercept", new Normal(0, 2)) + (separated.Parameter("slope", new Normal(0, 2)) * x);
        separated.Observe("hits", new Binomial(Logistic(logOdds)), Response.Binomial([0, 0, 1, 1], 1));
        Assert.IsType<FlatLikelihood>(Fit(separated).Value);
        Assert.IsType<FlatLikelihood>(Fit(RecallModel([0, 0, 0, 0, 0], 1)).Value);

        // Both parameters are at an edge here too, but each one matters on its own.
        var perfect = Fit(RecallModel([Facts, Facts, Facts, Facts, Facts], 1)).GetFitOrThrow();
        Assert.Equal([1, 0], perfect.Estimates.Select(estimate => estimate.Value));
        Assert.Equal(0, perfect.LogLikelihood, 1e-9);
    }

    // The reading pulls x below zero, but the responses need an x above zero. The log likelihood then rises without end along a
    // curved ridge toward x = 0. A Newton step is straight, so it lands beside the ridge. The slope back to the ridge looks like
    // the curvature of a peak there.
    [Theory]
    [InlineData(true, -0.5)]
    [InlineData(false, -0.01)] // With so weak a pull, the standard errors can agree from one step to the next.
    public void ACurvedRidgeIsNoPeak(bool product, double reading)
    {
        var model = Ridge(reading, [1, 1.2, 0.8, 1.1], product);
        var fits = Enumerable.Range(0, 300).AsParallel().Select(i =>
            FitFrom(model, s_options with { Searches = 1 }, Values(("x", [0.05 + (i / 150.0)]), ("free", [0.1]))))
            .Count(result => result.Value is BestFit);
        Assert.Equal(0, fits);
    }

    // The last parameter has nothing to do with the ridge. But it settles so slowly that its steps are about as long as those
    // along the ridge, and they do not repeat.
    [Fact]
    public void AnotherParameterDoesNotHideACurvedRidge()
    {
        var model = Ridge(-0.002, [1, 1.2, 0.8, 1.1], product: false);
        var other = model.Parameter("other", new Normal(0, 1));
        model.Observe("another reading", new Normal(Exp(other / 1000), 12), [1.0156]);
        var fits = Enumerable.Range(1, 500).AsParallel().Select(i =>
            FitFrom(model, s_options with { Searches = 1 }, Values(("x", [i / 100.0]), ("free", [0.1]), ("other", [0]))))
            .Count(result => result.Value is BestFit);
        Assert.Equal(0, fits);
    }

    // A step from the best fit can be too short to change a sum with the center. Each step then repeats the last one exactly.
    [Theory]
    [InlineData(1)]
    [InlineData(1e3)]
    [InlineData(1e6)]
    [InlineData(3e8)]
    public void AStepTooShortToChangeASumIsNoRidge(double center)
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Observe("responses", new Normal(center + x, 1), [center + 0.1, center - 0.1, .. Enumerable.Repeat(center, 18)]);
        var fit = Assert.IsType<BestFit>(FitFrom(model, s_options with { Searches = 1 }, Values(("x", [0]))).Value);
        var error = 1 / Math.Sqrt(20);
        Assert.Equal(error, fit["x"].StandardError!.Value, ErrorTolerance * error);

        // With several such parameters, one of them repeats at every step.
        for (var dataset = 0u; dataset < 20; dataset++)
        {
            var random = new Philox(1434, dataset);
            var wide = new Model();
            for (var i = 0; i < 5; i++)
            {
                wide.Observe($"responses {i}", new Normal(center + wide.Parameter($"x {i}", new Normal(0, 1)), 1),
                    [.. Enumerable.Range(0, 2000).Select(_ => center + Normal(random))]);
            }

            Assert.IsType<BestFit>(Fit(wide, s_options with { Searches = 1 }).Value);
        }
    }

    // From the best fit itself, each step of the check is only rounding. Of 40 such steps, some repeat the last one.
    [Theory]
    [InlineData(0)]
    [InlineData(1e6)]
    public void ASearchCanStartAtTheBestFit(double center)
    {
        const int Predictors = 40;
        for (var dataset = 0u; dataset < 5; dataset++)
        {
            var random = new Philox(1434, dataset);
            var model = new Model();
            var mean = model.Parameter("intercept", new Normal(center, 1 + center)) * Enumerable.Repeat(1.0, 200).ToArray();
            for (var i = 0; i < Predictors; i++)
            {
                mean += model.Parameter($"slope {i}", new Normal(0, 1)) * Draws(random);
            }

            model.Observe("responses", new Normal(mean, 1), [.. Draws(random).Select(x => center + x)]);
            var fit = Assert.IsType<BestFit>(Fit(model).Value);
            var start = Values([.. fit.Estimates.Select(estimate => (estimate.Name, new[] { estimate.Value }))]);
            Assert.IsType<BestFit>(FitFrom(model, s_options with { Searches = 1 }, start).Value);
        }

        static double[] Draws(Philox random) => [.. Enumerable.Range(0, 200).Select(_ => Normal(random))];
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
        var result = Fit(model);
        var fits = Assert.IsType<SeveralBestFits>(result.Value).Fits;
        Assert.Equal(2, fits.Count);
        Assert.Equal(fits[0]["first"].Value, fits[1]["second"].Value, 1e-5);
        Assert.Equal(fits[0]["second"].Value, fits[1]["first"].Value, 1e-5);
        Assert.Equal(1, fits[0]["share"].Value + fits[1]["share"].Value, 1e-5);
        Assert.Equal(3, Math.Abs(fits[0]["first"].Value), 0.1);
        Assert.Contains("2 that are equally good", Assert.Throws<InvalidOperationException>(result.GetFitOrThrow).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ALineThroughEveryPointGivesNoEstimates()
    {
        // As the standard deviation goes to zero, the density at the data has no limit.
        var model = new Model();
        var slope = model.Parameter("slope", new Normal(0, 10));
        model.Observe("y", new Normal(slope * new[] { 1.0, 2, 3 }, model.Parameter("sd", new HalfNormal(5))), [2, 4, 6]);
        var result = Fit(model);
        Assert.IsType<SearchStopped>(result.Value);
        Assert.Throws<InvalidOperationException>(result.GetFitOrThrow);
    }

    [Fact]
    public void EveryStartCanAgreeOnTheWrongPeak()
    {
        // This records a known gap. Three readings are near 0 and four near 20, so the higher peak is near 20. A search from
        // beyond 21 jumps over it to the lower one.
        var wrong = Fit(TwoClusters(), s_options with { Searches = 8 }).GetFitOrThrow();
        Assert.Equal(0, wrong["center"].Value, 0.1);
        Assert.Equal(8, wrong.SearchesThatAgree);

        var right = Fit(TwoClusters(), s_options with { Searches = 5 }, [[0], [5], [10], [15], [20]]).GetFitOrThrow();
        Assert.Equal(20, right["center"].Value, 0.1);
        Assert.Equal(3, right.SearchesThatAgree);
        Assert.Equal(5, right.Searches);

        // By hand, moving from 20 to 0 swaps three distant readings for four, which costs about log(1 + 20²) = 6.
        Assert.Equal(6, right.LogLikelihood - wrong.LogLikelihood, 0.5);
    }

    [Fact]
    public void ElementsHaveTheirLabelsAndStayBetweenTheirBounds()
    {
        // The mean of each of three groups lies between -1 and 3. The noise is 1, so the best mean is the average or a bound,
        // and its standard error is one over the root of the number of rows.
        var model = new Model();
        var level = model.Parameter("level", new Uniform(-1, 3), new Dimension("group", ["a", "b", "c"]));
        var shift = model.Parameter("shift", new Normal(0, 1), new Dimension("copy", 2));
        model.Observe("y", new Normal(level[[0, 0, 0, 0, 1, 1, 2, 2]], 1), [0.5, 1, 1.5, 1, 4, 5, -3, -2]);
        model.Observe("z", new Normal(shift[[0, 0, 1, 1]], 2), [6, 8, -1, 1]);
        var fit = Fit(model).GetFitOrThrow();

        Assert.Equal(["level[a]", "level[b]", "level[c]", "shift[0]", "shift[1]"], fit.Estimates.Select(estimate => estimate.Name));
        Assert.Equal(5, fit.ParameterCount);
        Assert.Equal(1, fit["level[a]"].Value, 1e-6);
        Assert.Equal(0.5, fit["level[a]"].StandardError!.Value, 1e-4);
        Assert.Equal(RangePosition.Inside, fit["level[a]"].Position);
        Assert.Equal(new BestFitEstimate("level[b]", 3, null, RangePosition.AtEdge), fit["level[b]"]);
        Assert.Equal(new BestFitEstimate("level[c]", -1, null, RangePosition.AtEdge), fit["level[c]"]);
        Assert.Equal(7, fit["shift[0]"].Value, 1e-5);
        Assert.Equal(0, fit["shift[1]"].Value, 1e-5);
        Assert.Equal(Math.Sqrt(2), fit["shift[1]"].StandardError!.Value, 1e-3);
        Assert.Throws<KeyNotFoundException>(() => fit["level"]);
    }

    [Fact]
    public void FreeParametersNeedStartingPoints()
    {
        var model = new Model();
        var mean = model.FreeParameter("mean");
        model.Observe("y", new Normal(mean, 1), [2, 4]);
        Assert.Contains("'mean'", Assert.Throws<InvalidOperationException>(() => Fit(model)).Message,
            StringComparison.Ordinal);

        double[][] starts = [[0], [10]];
        var fit = Fit(model, s_options with { Searches = 2 }, starts).GetFitOrThrow();
        Assert.Equal(3, fit["mean"].Value, 1e-6);
        Assert.Equal(2, fit.SearchesThatAgree);
        Assert.Equal([[0], [10]], starts);
    }

    [Fact]
    public void NamedStartsGiveTheSameFitAsTheirCoordinates()
    {
        var model = RecallModel([10, 9, 8, 5, 3], 1);
        var two = s_options with { Searches = 2 };
        double[][] coordinates = [.. new[] { (Start: 0.85, Rate: 0.1), (Start: 0.6, Rate: 0.3) }
            .Select(p => new[] { Math.Log(p.Start / (1 - p.Start)), Math.Log(p.Rate) })];
        var expected = Fit(model, two, coordinates).GetFitOrThrow();
        var actual = FitFrom(model, two, Values(("start", [0.85]), ("rate", [0.1])), Values(("rate", [0.3]), ("start", [0.6]))).GetFitOrThrow();
        Assert.Equal(2, actual.SearchesThatAgree);
        foreach (var (first, second) in expected.Estimates.Zip(actual.Estimates))
        {
            Assert.Equal(first.Value, second.Value, 1e-6 * first.StandardError!.Value);
        }
    }

    [Fact]
    public void AStartChoosesThePeakThatOneSearchFinds()
    {
        // The data fix the square of x, so 2 and -2 fit equally well. Only the start decides which one a search finds.
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 5));
        model.Observe("y", new Normal(x * x, 1), [4]);
        var one = s_options with { Searches = 1 };
        Assert.Equal(2, FitFrom(model, one, Values(("x", [1]))).GetFitOrThrow()["x"].Value, 1e-4);
        Assert.Equal(-2, FitFrom(model, one, Values(("x", [-1]))).GetFitOrThrow()["x"].Value, 1e-4);
        Assert.IsType<SeveralBestFits>(FitFrom(model, s_options with { Searches = 2 }, Values(("x", [1])), Values(("x", [-1]))).Value);
    }

    [Fact]
    public void TheOtherParametersStartAtDrawsFromTheirPriors()
    {
        // The mean has no prior. The prior of each level depends on it, so a level can be drawn only from the value that the caller gave.
        var inputs = new ConcurrentBag<double>();
        var model = new Model();
        var mean = model.FreeParameter("mean");
        var near = new CustomDistribution("Near", DistributionSupport.Real, [mean], (value, p) => -(value - p[0]) * (value - p[0]),
            (p, rng) =>
            {
                inputs.Add(p[0]);
                return p[0] + NormalDistribution.Standard.Sample(rng);
            });
        var level = model.Parameter("level", near);
        model.Observe("y", new Normal(mean, 1), [2, 4]);
        model.Observe("z", new Normal(level, 1), [7]);
        var fit = FitFrom(model, s_options with { Searches = 8 }, Values(("mean", [1000]))).GetFitOrThrow();
        Assert.Equal(Enumerable.Repeat(1000.0, 8), inputs);
        Assert.Equal(3, fit["mean"].Value, 1e-5);
        Assert.Equal(7, fit["level"].Value, 1e-5);

        // A named parameter is not drawn at all.
        inputs.Clear();
        _ = FitFrom(model, s_options with { Searches = 2 }, Values(("mean", [0]), ("level", [1])), Values(("mean", [5]))).GetFitOrThrow();
        Assert.Equal([5], inputs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PriorsThatShareACalculationEachUseTheValuesOfTheirOwnSearch(bool reverse)
    {
        // Both levels have the same mean and scale. The second must not depend on whether the first was drawn.
        var inputs = new ConcurrentQueue<(double, double)>();
        var model = new Model();
        var mean = model.FreeParameter("mean");
        var (center, scale) = (2 * mean, Exp(mean / 10));
        var near = new CustomDistribution("Near", DistributionSupport.Real, [center, scale],
            (value, p) => -(value - p[0]) * (value - p[0]) / (p[1] * p[1]),
            (p, rng) =>
            {
                inputs.Enqueue((p[0], p[1]));
                return p[0] + NormalDistribution.Standard.Sample(rng);
            });
        model.Observe("x", new Normal(model.Parameter("first", new Normal(center, scale)), 1), [3]);
        model.Observe("y", new Normal(model.Parameter("second", near), 1), [7]);
        model.Observe("z", new Normal(mean, 1), [2, 4]);
        Dictionary<string, double[]>[] sets = [Values(("mean", [10])), Values(("mean", [20]), ("first", [1]))];
        (double, double)[] expected = [(20, Math.Exp(1)), (40, Math.Exp(2))];
        if (reverse)
        {
            Array.Reverse(sets);
            Array.Reverse(expected);
        }

        _ = FitFrom(model, s_options with { Searches = 2 }, sets).GetFitOrThrow();
        Assert.Equal(expected, inputs);
    }

    [Fact]
    public void SearchesTogetherFindThePeaksThatTheyFindAlone()
    {
        // The sign of the mean decides which of two equal peaks a search finds.
        var model = new Model();
        var mean = model.FreeParameter("mean");
        var first = model.Parameter("first", new Normal(mean, 0.01));
        var second = model.Parameter("second", new Normal(mean, 0.01));
        model.Observe("x", new Normal(mean, 1), [0]);
        model.Observe("y", new Normal(first, 1), [0]);
        model.Observe("z", new Normal(second * second, 1), [4]);
        var (above, below) = (Values(("mean", [1])), Values(("mean", [-1]), ("first", [0])));
        var one = s_options with { Searches = 1 };
        Assert.Equal(2, FitFrom(model, one, above).GetFitOrThrow()["second"].Value, 1e-4);
        Assert.Equal(-2, FitFrom(model, one, below).GetFitOrThrow()["second"].Value, 1e-4);
        Assert.IsType<SeveralBestFits>(FitFrom(model, s_options with { Searches = 2 }, above, below).Value);
        Assert.IsType<SeveralBestFits>(FitFrom(model, s_options with { Searches = 2 }, below, above).Value);
    }

    [Fact]
    public void ASetWithoutNamesGivesTheUsualFit()
    {
        var model = RecallModel([10, 9, 8, 5, 3], 1);
        var expected = Fit(model).GetFitOrThrow();
        var actual = FitFrom(model, s_options, Values()).GetFitOrThrow();
        Assert.Equal(expected.Estimates, actual.Estimates);
        Assert.Equal(expected.SearchesThatAgree, actual.SearchesThatAgree);
    }

    [Fact]
    public void ACalculationThatIsUndefinedAtAStartDoesNotStopTheSearches()
    {
        // A best fit has no calculations, so this one need not exist at every draw from the prior.
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        _ = model.Deterministic("log", Log(x));
        model.Observe("y", new Normal(x, 1), [2, 4]);
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(s_options.Searches, s_options.Seed, TestContext.Current.CancellationToken));
        Assert.Equal(3, Fit(model).GetFitOrThrow()["x"].Value, 1e-5);
    }

    [Fact]
    public void StartsThatCannotWorkThrow()
    {
        var model = RecallModel([10, 9, 8, 5, 3], 1);
        var both = Values(("start", [0.85]), ("rate", [0.1]));
        Reject(s_options, "The starting values name every parameter, so all 32 searches would be the same.", both);
        Reject(s_options with { Searches = 3 }, "Supply one set of starting values for all searches, or one for each of the 3 searches. There are 2.",
            both, both);
        Reject(s_options, "'start[0]' cannot start at 1.5.", Values(("start", [1.5])));
        Reject(s_options, "The model has no parameter named 'Rate'.", Values(("Rate", [0.1])));
        Assert.True(FitFrom(model, s_options with { Searches = 1 }, both).Value is BestFit);
        Assert.Throws<ArgumentNullException>("options", () => FitFrom(model, null!, both));
        Assert.Throws<ArgumentOutOfRangeException>("options.Searches", () => FitFrom(model, s_options with { Searches = 0 }, both));

        // One set leaves out a parameter that has no prior.
        var free = new Model();
        free.Observe("y", new Normal(free.FreeParameter("mean"), 1), [2, 4]);
        Assert.Contains("'mean' has no prior", Assert.Throws<InvalidOperationException>(() =>
            FitFrom(free, s_options with { Searches = 2 }, Values(("mean", [1])), Values())).Message, StringComparison.Ordinal);

        void Reject(BestFitOptions options, string message, params IReadOnlyDictionary<string, double[]>[] sets) =>
            Assert.StartsWith(message, Assert.Throws<ArgumentException>("startingValues", () => FitFrom(model, options, sets)).Message,
                StringComparison.Ordinal);
    }

    [Fact]
    public void AModelWithoutPlainObservationsThrows()
    {
        var custom = new Model();
        var x = custom.Parameter("x", new Normal(0, 1));
        custom.Observe("y", new Normal(x, 1), [1]);
        custom.AddLogDensity(-x * x);
        Assert.Contains("AddLogDensity", Assert.Throws<InvalidOperationException>(() => Fit(custom)).Message,
            StringComparison.Ordinal);

        var empty = new Model();
        empty.Parameter("x", new Normal(0, 1));
        Assert.Contains("observations", Assert.Throws<InvalidOperationException>(() => Fit(empty)).Message,
            StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Fit(new Model()));
    }

    [Fact]
    public void InvalidArgumentsThrow()
    {
        var model = TwoClusters();
        Assert.Throws<ArgumentNullException>("options", () => model.FitMaximumLikelihood(null!, null, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>("options.Searches", () => Fit(model, s_options with { Searches = 0 }));
        var one = s_options with { Searches = 1 };
        Assert.Throws<ArgumentException>("initialPositions", () => Fit(model, one, []));
        Assert.Throws<ArgumentException>("initialPositions", () => Fit(model, one, [[0], [1]]));
        Assert.Throws<ArgumentException>("initialPositions", () => Fit(model, one, [[0, 1]]));
        Assert.Throws<ArgumentException>("initialPositions", () => Fit(model, one, [[double.NaN]]));
        Assert.Throws<ArgumentException>("initialPositions", () => Fit(model, one, [null!]));
    }

    [Fact]
    public void CancellationStopsTheSearches()
    {
        Assert.Throws<OperationCanceledException>(() => TwoClusters().FitMaximumLikelihood(s_options, null, new CancellationToken(true)));

        // Reading the last starting point cancels, so the method is past its first check.
        using var source = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() =>
            TwoClusters().FitMaximumLikelihood(s_options with { Searches = 2 }, new CancelingStarts(source), source.Token));
    }

    [Fact]
    public void EveryThreadGetsTheSameResult()
    {
        var model = RecallModel([10, 9, 8, 5, 3], 1).Compile();
        var token = TestContext.Current.CancellationToken;
        string Text()
        {
            // "R" writes every bit of a number.
            var fit = model.FitMaximumLikelihood(s_options, null, token).GetFitOrThrow();
            return FormattableString.Invariant($"{fit.LogLikelihood:R} {fit.SearchesThatAgree} ") + string.Join(' ',
                fit.Estimates.Select(estimate => FormattableString.Invariant($"{estimate.Value:R} {estimate.StandardError:R}")));
        }

        var alone = Text();
        var together = new string[16];
        Parallel.For(0, together.Length, new ParallelOptions { CancellationToken = token }, i => together[i] = Text());
        Assert.All(together, result => Assert.Equal(alone, result));
    }

    [Fact]
    public void AnEmptyResultHasNoFit() =>
        Assert.Contains("empty", Assert.Throws<InvalidOperationException>(() => default(BestFitResult).GetFitOrThrow()).Message,
            StringComparison.Ordinal);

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
            var result = Fit(TwoClusters(), new BestFitOptions((ulong)seed) { Searches = starts });
            if (result is BestFit fit && fit.SearchesThatAgree == starts && fit["center"].Value < 10)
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
        var fit = Fit(Spread([-1.5 * scale, -0.5 * scale, 0, 0.5 * scale, 1.5 * scale])).GetFitOrThrow();
        Assert.Equal(0.1, fit["spread"].Value, 1e-5);
        Assert.Equal(1.01 / Math.Sqrt(0.1), fit["spread"].StandardError!.Value, 1e-3);
        Assert.Equal(RangePosition.Inside, fit["mean"].Position);
        Assert.Equal(RangePosition.NearEdge, fit["spread"].Position);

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

            var estimate = Fit(Spread(y)).GetFitOrThrow()["spread"];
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
            var warns = estimate.Position == RangePosition.NearEdge;
            Interlocked.Add(ref warned, warns ? 1 : 0);
            Interlocked.Add(ref missed, misleads && !warns ? 1 : 0);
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
    [InlineData("outcomes barely separated")]
    [InlineData("outcomes barely overlapping")]
    [InlineData("recall")]
    [InlineData("recall by ten people", 200)] // 20 unknowns.
    [InlineData("negative binomial")]
    [InlineData("zero-inflated")]
    [InlineData("groups")]
    [InlineData("24 groups of counts", 200)] // 25 unknowns.
    [InlineData("repeated predictor")]
    [InlineData("curved ridge")]
    public void EveryDatasetIsClassifiedCorrectly(string kind, int datasets = Datasets)
    {
        var edges = 0;
        var wrong = new ConcurrentBag<string>();
        Parallel.For(0, datasets, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, i =>
        {
            var (error, atEdge) = Classify(kind, 1434, (uint)i);
            Interlocked.Add(ref edges, atEdge ? 1 : 0);
            if (error is not null)
            {
                wrong.Add(error);
            }
        });
        TestContext.Current.TestOutputHelper!.WriteLine($"{kind}: {edges} of {datasets} datasets have an estimate at an edge or none.");
        Assert.Empty(wrong);
        // Each study must contain what it is about.
        var always = kind is "groups" or "repeated predictor" or "outcomes barely separated";
        var never = kind is "outcomes barely overlapping";
        Assert.InRange(edges, never ? 0 : always ? datasets : datasets / 20, never ? 0 : always ? datasets : datasets * 19 / 20);
    }

    // Each of these came from a search through thousands of datasets, and each needs a check that most datasets do not.
    [Theory]
    [InlineData("logistic regression", 5001, 448)] // A gap of 0.005 separates the outcomes.
    [InlineData("logistic regression", 6001, 460)] // A move to the edges lowers the log likelihood a little.
    [InlineData("logistic regression", 6002, 511)]
    [InlineData("recall by ten people", 6001, 836)] // One search stops on a nearly level slope beside the best fit.
    [InlineData("recall by ten people", 6002, 557)]
    [InlineData("recall by ten people", 6001, 157)] // Every search runs so far toward an edge that no curvature is left.
    public void ARareDatasetIsClassifiedCorrectly(string kind, int seed, int index) =>
        Assert.Null(Classify(kind, (ulong)seed, (uint)index).Error);

    // What is wrong with the result for a dataset, or null, and whether the truth is at an edge or missing.
    private static (string? Error, bool AtEdge) Classify(string kind, ulong seed, uint index)
    {
        var (model, truth) = Simulate(kind, new Philox(seed, index));
        var result = Fit(model);
        var fit = result.Value as BestFit;
        var right = truth is null ? fit is null
            : fit is not null && fit.Estimates.Zip(truth).All(pair => Agrees(pair.First, pair.Second));
        return (right ? null : $"dataset {index}: {(fit is null ? result.Value : string.Join(", ", fit.Estimates))}",
            truth is null || Array.Exists(truth, AtEdge));
    }

    private static bool AtEdge(BestFitEstimate estimate) =>
        (estimate.StandardError is null) == (estimate.Position == RangePosition.AtEdge)
            ? estimate.StandardError is null : throw new InvalidOperationException($"{estimate} contradicts itself.");

    // NaN stands for a number that has no formula.
    private static bool Agrees(BestFitEstimate actual, BestFitEstimate expected) => AtEdge(actual) == AtEdge(expected)
        && (double.IsNaN(expected.Value) || actual.Value == expected.Value
            || Math.Abs(actual.Value - expected.Value) <= PointTolerance * actual.StandardError)
        && !(Math.Abs((actual.StandardError ?? 0) - (expected.StandardError ?? 0)) > ErrorTolerance * expected.StandardError);

    private static BestFitEstimate Inside(double value, double error = double.NaN) =>
        new("", value, error, RangePosition.Inside);

    private static BestFitEstimate Edge(double value) => new("", value, null, RangePosition.AtEdge);

    // A null truth means that no values fit best.
    private static (Model Model, BestFitEstimate[]? Truth) Simulate(string kind, Philox random) => kind switch
    {
        "spread between results" => SpreadStudy(random),
        "logistic regression" => LogisticStudy(random),
        "outcomes barely separated" => NarrowStudy(random, overlaps: false),
        "outcomes barely overlapping" => NarrowStudy(random, overlaps: true),
        "recall" => RecallStudy(random, 1),
        "recall by ten people" => RecallStudy(random, 10),
        "negative binomial" => NegativeBinomialStudy(random),
        "zero-inflated" => ZeroInflatedStudy(random),
        "groups" => GroupStudy(random),
        "24 groups of counts" => CountStudy(random),
        "curved ridge" => RidgeStudy(random),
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

    // One failure and one success lie between 0.1 and 0.0001 apart, and the others are clearly on their own sides. The slope
    // has a best value exactly if these two are the wrong way round.
    private static (Model, BestFitEstimate[]?) NarrowStudy(Philox random, bool overlaps)
    {
        var gap = Math.Pow(10, -1 - (3 * random.NextDouble())) * (overlaps ? 1 : -1);
        var threshold = Normal(random);
        var others = Between(random, 2, 8);
        double[] away = [.. Enumerable.Range(0, 2 * others).Select(i => (0.2 + Math.Abs(Normal(random))) * (i < others ? -1 : 1)),
            gap / 2, -gap / 2];
        int[] hits = [.. Enumerable.Range(0, 2 * others).Select(i => i < others ? 0 : 1), 0, 1];
        var model = new Model();
        var intercept = model.Parameter("intercept", new Normal(0, 2));
        var slope = model.Parameter("slope", new Normal(0, 2));
        model.Observe("hits", new Binomial(Logistic(intercept + (slope * Array.ConvertAll(away, value => threshold + value)))),
            Response.Binomial(hits, 1));
        if (!overlaps)
        {
            return (model, null);
        }

        // Newton's method in distances from the threshold, where the two parameters are almost unrelated.
        double a = 0, b = 1;
        for (var step = 0; step < 300; step++)
        {
            double ga = 0, gb = 0, aa = 0, ab = 0, bb = 0;
            for (var i = 0; i < hits.Length; i++)
            {
                var z = a + (b * away[i]);
                double p = 1 / (1 + Math.Exp(-z)), q = 1 / (1 + Math.Exp(z));
                var rest = hits[i] == 1 ? q : -p;
                (ga, gb) = (ga + rest, gb + (rest * away[i]));
                (aa, ab, bb) = (aa + (p * q), ab + (p * q * away[i]), bb + (p * q * away[i] * away[i]));
            }

            var determinant = (aa * bb) - (ab * ab);
            var (da, db) = (((bb * ga) - (ab * gb)) / determinant, ((aa * gb) - (ab * ga)) / determinant);
            var length = Math.Min(1, 1 / Math.Max(Math.Abs(da), Math.Abs(db)));
            (a, b) = (a + (length * da), b + (length * db));
        }

        return (model, [Inside(a - (b * threshold)), Inside(b)]);
    }

    // Each person has their own start and rate, and no parameter is shared.
    private static Model RecallModel(int[] recalled, int people)
    {
        var person = new Dimension("person", people);
        var model = new Model();
        var start = model.Parameter("start", new Beta(2, 2), person);
        var rate = model.Parameter("rate", new Exponential(1), person);
        int[] who = [.. Enumerable.Range(0, recalled.Length).Select(i => i / s_days.Length)];
        double[] days = [.. Enumerable.Range(0, recalled.Length).Select(i => s_days[i % s_days.Length])];
        model.Observe("recalled", new Binomial(start[who] * Exp(-rate[who] * days)), Response.Binomial(recalled, Facts));
        return model;
    }

    private static (Model, BestFitEstimate[]?) RecallStudy(Philox random, int people)
    {
        var recalled = new int[people * s_days.Length];
        var truth = new BestFitEstimate[2 * people];
        for (var i = 0; i < people; i++)
        {
            var start = 0.7 + (0.3 * random.NextDouble());
            var rate = 0.02 + (0.2 * random.NextDouble());
            var counts = Array.ConvertAll(s_days,
                day => new BinomialDistribution(Facts, start * Math.Exp(-rate * day)).Sample(random));
            counts.CopyTo(recalled, i * s_days.Length);
            (truth[i], truth[people + i]) = BestRecall(counts);
        }

        return (RecallModel(recalled, people), truth);
    }

    // The truth for one person comes from a search with bounds on the declared scale, and from derivatives by hand.
    private static (BestFitEstimate Start, BestFitEstimate Rate) BestRecall(int[] recalled)
    {
        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var loss = 0.0;
            gradient.Clear();
            for (var i = 0; i < s_days.Length; i++)
            {
                var fall = Math.Exp(-point[1] * s_days[i]);
                var p = point[0] * fall;
                var forgotten = Facts - recalled[i];
                loss -= (recalled[i] == 0 ? 0 : recalled[i] * Math.Log(p)) + (forgotten == 0 ? 0 : forgotten * Math.Log(1 - p));
                var slope = (forgotten == 0 ? 0 : forgotten / (1 - p)) - (recalled[i] == 0 ? 0 : recalled[i] / p);
                gradient[0] += slope * fall;
                gradient[1] -= slope * p * s_days[i];
            }

            return loss;
        }

        var best = LbfgsB.Minimize(Loss, [0.6, 0.1], [1e-9, 0], [1, 50], new LbfgsOptions { GradientTolerance = 1e-9 }).Point.Span;
        // This search can stop a rounding error short of a bound.
        return (best[0] > 1 - 1e-10 ? Edge(1) : Inside(best[0]), best[1] < 1e-10 ? Edge(0) : Inside(best[1]));
    }

    // 24 levels and a slope that they share, for counts with a Poisson distribution. For any slope b, the best level of a group
    // is log(count / Σ exp(b x)). That leaves one equation for b. Without events, the lower the level the better.
    private static (Model, BestFitEstimate[]?) CountStudy(Philox random)
    {
        const int Groups = 24;
        double[] x = [-1, -0.5, 0, 0.5, 1];
        int[] group = [.. Enumerable.Range(0, Groups * x.Length).Select(i => i / x.Length)];
        double[] xs = [.. Enumerable.Range(0, Groups * x.Length).Select(i => x[i % x.Length])];
        double[] levels = [.. Enumerable.Range(0, Groups).Select(_ => 0.3 + (0.8 * Normal(random)))];
        int[] counts = [.. group.Zip(xs, (g, xi) => new PoissonDistribution(Math.Exp(levels[g] + (0.4 * xi))).Sample(random))];
        var model = new Model();
        var level = model.Parameter("level", new Normal(0, 2), new Dimension("group", Groups));
        var slope = model.Parameter("slope", new Normal(0, 1));
        model.Observe("counts", new Poisson(Exp(level[group] + (slope * xs))), Response.Poisson(counts));

        // The weighted mean of x must equal its mean over the events. The weighted variance gives the standard errors.
        (double Sum, double Mean, double Variance) Weigh(double b)
        {
            double[] weights = Array.ConvertAll(x, xi => Math.Exp(b * xi));
            var sum = weights.Sum();
            var mean = x.Zip(weights, (xi, w) => xi * w).Sum() / sum;
            return (sum, mean, x.Zip(weights, (xi, w) => (xi - mean) * (xi - mean) * w).Sum() / sum);
        }

        var total = counts.Sum();
        var target = counts.Zip(xs, (count, xi) => count * xi).Sum() / total;
        var best = RootFinding.Brent(b => Weigh(b).Mean - target, -20, 20, new ScalarSolverOptions { AbsoluteTolerance = 1e-14 }).X;
        var (sum, mean, variance) = Weigh(best);
        var slopeVariance = 1 / (total * variance);
        return (model, [.. counts.Chunk(x.Length).Select(rows => rows.Sum() is > 0 and var events
            ? Inside(Math.Log(events / sum), Math.Sqrt((1.0 / events) + (mean * mean * slopeVariance)))
            : Edge(double.NegativeInfinity)), Inside(best, Math.Sqrt(slopeVariance))]);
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

    // One reading of x with a known error of 1, and responses that follow x times a free factor, or log(x) plus a free offset.
    private static Model Ridge(double reading, double[] responses, bool product)
    {
        var model = new Model();
        var x = model.Parameter("x", product ? new HalfNormal(1) : new Normal(0, 1));
        var free = model.Parameter("free", new Normal(0, 1));
        model.Observe("reading", new Normal(x, 1), [reading]);
        model.Observe("responses", new Normal(product ? x * free : Log(x) + free, 1), responses);
        return model;
    }

    // The free parameter fits the responses equally well for every x above zero, so the reading alone decides x. No x is best
    // exactly when the reading is not above zero.
    private static (Model, BestFitEstimate[]?) RidgeStudy(Philox random)
    {
        var product = random.NextDouble() < 0.5;
        var reading = random.NextDouble() < 0.5 ? 0.2 + random.NextDouble() : -Math.Pow(10, -3 * random.NextDouble());
        double[] responses = [.. Enumerable.Range(0, 4).Select(_ => 1 + (0.5 * Normal(random)))];
        return (Ridge(reading, responses, product), reading > 0 ? [Inside(reading, 1), Inside(double.NaN)] : null);
    }

    private static void CheckReference(string name, Model model, bool nearEdge = false)
    {
        var expected = ReferenceFile.Load("best_fit.json").GetProperty(name);
        Check(Fit(model), ReferenceFile.Doubles(expected.GetProperty("estimates")),
            ReferenceFile.Doubles(expected.GetProperty("standardErrors")), expected.GetProperty("logLikelihood").GetDouble(), nearEdge);
    }

    private static void Check(BestFitResult result, double[] estimates, double[] errors, double logLikelihood,
        bool nearEdge = false)
    {
        var fit = result.GetFitOrThrow();
        Assert.Equal(s_options.Searches, fit.SearchesThatAgree);
        Assert.Equal(estimates.Length, fit.Estimates.Count);
        for (var i = 0; i < estimates.Length; i++)
        {
            Assert.Equal(estimates[i], fit.Estimates[i].Value, PointTolerance * errors[i]);
            Assert.Equal(errors[i], fit.Estimates[i].StandardError!.Value, ErrorTolerance * errors[i]);
            Assert.Equal(nearEdge ? RangePosition.NearEdge : RangePosition.Inside, fit.Estimates[i].Position);
        }

        Assert.Equal(logLikelihood, fit.LogLikelihood, FitTolerance);
    }

    // Two starting points. Reading the second one cancels.
    private sealed class CancelingStarts(CancellationTokenSource source) : IReadOnlyList<double[]>
    {
        public int Count => 2;

        public double[] this[int index]
        {
            get
            {
                if (index == 1)
                {
                    source.Cancel();
                }

                return [index];
            }
        }

        public IEnumerator<double[]> GetEnumerator() => throw new NotSupportedException();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
