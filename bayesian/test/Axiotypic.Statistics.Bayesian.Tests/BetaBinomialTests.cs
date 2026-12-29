// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class BetaBinomialTests
{
    private const int Trials = 10;
    private static readonly int[] s_hits = [1, 9, 5, 2, 8, 10, 0, 6];

    [Fact]
    public void AMeanOfOneQuarterAndConcentrationEightGiveShapesTwoAndSix()
    {
        var token = TestContext.Current.CancellationToken;
        var actual = Draw(Beta.FromMeanAndConcentration(0.25, 8), BetaBinomial.FromMeanAndConcentration(0.25, 8));
        var expected = Draw(new Beta(2, 6), new BetaBinomial(2, 6));
        Assert.Equal(expected.Prior, actual.Prior);
        Assert.Equal(expected.Counts, actual.Counts);
        var fourth = Enumerable.Range(0, Trials + 1)
            .Sum(k => Math.Exp(LogProbability(k, Trials, 2, 6)) * Math.Pow(k - 2.5, 4));
        PositiveAndUnitPriorTests.CheckMoments(actual.Counts, 2.5, 3.75, fourth);

        (double[] Prior, double[] Counts) Draw(Beta prior, BetaBinomial counts)
        {
            var model = new Model();
            model.Parameter("rate", prior);
            model.Outcome("hits", counts, [Trials]);
            var draws = model.SamplePrior(10_000, 41, token);
            Assert.Equal(2.5, model.PredictExpectedResponse(draws, token)["hits"].Draws()[0]);
            return (draws["rate"].Draws(), model.Simulate(draws, 42, token)["hits"].Draws());
        }
    }

    [Theory]
    [InlineData(2, 3, 12)]
    [InlineData(0.3, 0.1, 12)]
    [InlineData(0.05, 0.9, 40)]
    [InlineData(500, 900, 60)]
    public void SimulatedCountsHaveTheExpectedMeanAndVariance(double alpha, double beta, int trials)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        model.Outcome("future", new BetaBinomial(alpha, beta), [trials]);
        var draws = model.SamplePrior(50_000, 41, token);
        var mean = trials * alpha / (alpha + beta);
        Assert.Equal(mean, model.PredictExpectedResponse(draws, token)["future"].Draws()[0], 12);
        var counts = model.Simulate(draws, 42, token)["future"].Draws();
        Assert.All(counts, k => Assert.True(k >= 0 && k <= trials && k == Math.Floor(k)));
        var variance = mean * (beta / (alpha + beta)) * ((alpha + beta + trials) / (alpha + beta + 1));
        var fourth = Enumerable.Range(0, trials + 1)
            .Sum(k => Math.Exp(LogProbability(k, trials, alpha, beta)) * Math.Pow(k - mean, 4));
        PositiveAndUnitPriorTests.CheckMoments(counts, mean, variance, fourth);
    }

    [Fact]
    public void ShapesWhoseSumOverflowsAreRejected()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Observe("hits", new BetaBinomial(1e308, 1e308), Response.Binomial([1], [2]));
        model.Outcome("next", new BetaBinomial(1e308, 1e308), [2]);
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([0], new double[1]));
        Assert.Throws<ArithmeticException>(() => model.Simulate(model.SamplePrior(1, 3, token), 4, token));
    }

    // The exact value is the sum of log((b + j) / (a + b + j)) over the trials j, which is between -1e-18 and 0 here. Its
    // terms cancel only to 7e-15, and a log probability above zero stops every score of a held-out row.
    [Theory]
    [InlineData(1, 50)]
    [InlineData(50, 1)]
    [InlineData(2000, 1)]
    [InlineData(8e9, 50)]
    public void ACountThatIsAlmostCertainHasNoPositiveLogProbability(double beta, int trials)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Observe("hits", new BetaBinomial(1e-20, beta), Response.Binomial([0, 0, 0, 0], trials));
        var options = new NutsOptions(3) { Chains = 2, Warmup = 50, Draws = 50 };
        var fit = model.Sample(options, cancellationToken: token);
        Assert.All(model.LogLikelihood(fit, "hits", token).Values, value => Assert.InRange(value, -1e-14, 0));
        var limits = new SamplingCheckOptions(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);
        var report = model.CrossValidate("hits", [0, 0, 1, 1], options, checks: limits, cancellationToken: token);
        Assert.All(report.Attempts, attempt => Assert.Null(attempt.Failure));
        Assert.InRange(report.Elpd!.Value, -1e-13, 0);
    }

    [Fact]
    public void SimulationsUseThePredictionStreamInRowOrder()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var shape = model.Parameter("shape", new LogNormal(0, 0.5));
        model.Observe("hits", new BetaBinomial(shape, Expr.Constant([0.5, 3])), Response.Binomial([2, 7], [9, 30]));
        model.Outcome("future", new BetaBinomial(2, shape), [50]);
        var draws = model.SamplePrior(30, 17, token);
        var simulated = model.Simulate(draws, 18, token);
        var rng = InferenceStreams.Create(18, InferenceOperation.Predict, 0, 0);
        for (var d = 0; d < draws.Draws; d++)
        {
            var a = draws["shape"].ChainValues(0)[d, 0];
            Assert.Equal(Next(a, 0.5, 9), simulated["hits"].ChainValues(0)[d, 0]);
            Assert.Equal(Next(a, 3, 30), simulated["hits"].ChainValues(0)[d, 1]);
            Assert.Equal(Next(2, a, 50), simulated["future"].ChainValues(0)[d, 0]);
        }

        double Next(double alpha, double beta, int trials)
        {
            var logit = PositiveAndUnitPriorTests.NextLogGamma(rng, alpha) - PositiveAndUnitPriorTests.NextLogGamma(rng, beta);
            return Numerics.RandomNumbers.RandomSourceExtensions.NextBinomial(rng, trials, 1 / (1 + Math.Exp(-logit)));
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFitAndLeaveOneOutAgreeWithIntegrationAndCompareWithABinomialModel()
    {
        var token = TestContext.Current.CancellationToken;
        var counts = Response.Binomial(s_hits, Trials);
        var model = new Model();
        var rate = model.Parameter("rate", new Beta(2, 2));
        var size = model.Parameter("size", new LogNormal(1, 1));
        model.Observe("hits", new BetaBinomial(rate * size, (1 - rate) * size), counts);

        // Before smoothing, the score is minus the log of the mean of w = 1 / P(count | rate, size).
        // To get E[w] and E[w²], replace the count's probability in Integrate by 1 and by its reciprocal,
        // respectively, then divide each integral by the full mass. SD(w) / E[w] peaks at 1.58 for zero successes.
        //
        // Under a normal approximation, four standard errors give a nominal false alarm rate below 0.001
        // across eight two-sided comparisons. Budget one effective draw per two draws to allow for correlation.
        // Then 4 × 1.58 / sqrt(50,000) < 1 − exp(−0.03), the smaller relative change for a log score error of ±0.03.
        const double ScoreTolerance = 0.03;
        var fit = model.Sample(new NutsOptions(347) { Chains = 4, Warmup = 500, Draws = 25_000 }, cancellationToken: token);
        var likelihood = model.LogLikelihood(fit, "hits", token);
        Assert.Equal("BetaBinomial", likelihood.Distribution);
        Assert.Equal(LikelihoodKind.Probability, likelihood.Kind);
        var draw = fit.GetDraw(1, 7);
        var (a, b) = (draw["rate"] * draw["size"], (1 - draw["rate"]) * draw["size"]);
        for (var i = 0; i < s_hits.Length; i++)
        {
            Assert.Equal(LogProbability(s_hits[i], Trials, a, b), likelihood.AsTensorSpan()[1, 7, i], 11);
        }

        // Integrate over the log odds of the rate and the log of the size with products in place of gamma functions.
        var all = Integrate(-1);
        Assert.InRange(Math.Abs(fit["rate"].Summary(0, 0.9, token).Mean - all.Rate), 0, 0.01);
        Assert.InRange(Math.Abs(fit["size"].Draws().Average(Math.Log) - all.LogSize), 0, 0.05);
        var loo = likelihood.Loo(token);
        Assert.Equal(0, loo.WarningCount);
        for (var i = 0; i < s_hits.Length; i++)
        {
            var expected = all.LogMass - Integrate(i).LogMass;
            var actual = loo.Pointwise[i].Elpd;
            Assert.True(Math.Abs(actual - expected) <= ScoreTolerance,
                $"Seed {fit.Options.Seed}, row {i}, {s_hits[i]} of {Trials} successes. " +
                $"Expected a leave-one-out score of {expected:R} within {ScoreTolerance}, got {actual:R}.");
        }

        // These counts vary far more than a common probability allows.
        var reference = Binomial(s_hits, Trials, "hits").Loo(token);
        var comparison = ModelComparison.Compare(reference, loo);
        Assert.True(comparison.ElpdDifference > 2 * comparison.StandardError);
        Assert.Equal(-comparison.ElpdDifference, ModelComparison.Compare(loo, reference).ElpdDifference);
    }

    [Fact]
    public void AComparisonNeedsTheSameCountsTrialsAndKindOfTerm()
    {
        var token = TestContext.Current.CancellationToken;
        var reference = Binomial([2, 3], 10, "hits").Loo(token);
        var candidate = ScoreBetaBinomial([2, 3], 10, "hits").Loo(token);
        Assert.Equal(2, ModelComparison.Compare(reference, candidate).PointwiseDifferences.Count);
        Refused("observed values", ScoreBetaBinomial([2, 4], 10, "hits"));
        Refused("trial counts", ScoreBetaBinomial([2, 3], 11, "hits"));
        Refused("names", ScoreBetaBinomial([2, 3], 10, "others"));
        var density = new Model();
        density.Observe("hits", new Normal(density.Parameter("mean", new Normal(0, 5)), 1), [2, 3]);
        Refused("densities", Score(density, "hits"));

        void Refused(string reason, PointwiseLogLikelihood other)
        {
            var error = Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(reference, other.Loo(token)));
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnUpdateWeightsDrawsByTheNewCountsAndPredictsMore()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("shape", new LogNormal(0, 0.5));
        var source = model.SamplePrior(500, 3, token);
        var batch = source.BeginUpdate();
        var shape = batch.Retain("shape");
        batch.Observe("hits", new BetaBinomial(shape, 2), Response.Binomial([4, 0, 10], [10, 5, 10]));
        batch.Outcome("future", new BetaBinomial(shape, 2), [20]);
        var updated = batch.Update(smooth: false, cancellationToken: token);
        var logs = source["shape"].Draws().Select(a => LogProbability(4, 10, a, 2) + LogProbability(0, 5, a, 2)
            + LogProbability(10, 10, a, 2)).ToArray();
        var weights = Array.ConvertAll(logs, Math.Exp);
        var expected = source["shape"].Draws().Zip(weights, (x, w) => x * w).Sum() / weights.Sum();
        Assert.Equal(expected, updated["shape"].Summary(0, 0.9, token).Mean, 11);
        var a = source["shape"].Draws()[9];
        Assert.Equal(20 * a / (a + 2), batch.PredictExpectedResponse(updated, token)["future"].Draws()[9], 12);
        Assert.All(batch.Simulate(updated, 4, token)["future"].Draws(), k => Assert.InRange(k, 0, 20));
    }

    [Fact]
    public void AFailedDeclarationLeavesTheModelUnchanged()
    {
        var model = new Model();
        var x = model.Parameter("x", new LogNormal(0, 1));
        var counts = Response.Binomial([1, 2], 3);
        var before = model.Compile().Evaluate([0.2], new double[1]);
        Assert.Throws<ArgumentOutOfRangeException>("alpha", () => new BetaBinomial(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("beta", () => new BetaBinomial(1, Expr.Constant([1, -1])));
        Assert.Throws<ArgumentNullException>("alpha", () => new BetaBinomial(null!, 1));
        Assert.Throws<ArgumentNullException>("beta", () => new BetaBinomial(1, null!));
        Assert.Throws<ArgumentNullException>("distribution", () => model.Observe("hits", (BetaBinomial)null!, counts));
        Assert.Throws<ArgumentNullException>("counts", () => model.Observe("hits", new BetaBinomial(x, 1), null!));
        var foreign = new BetaBinomial(new Model().Parameter("x", new LogNormal(0, 1)), 1);
        var three = new BetaBinomial(x, Expr.Constant([1, 2, 3]));
        var missing = Response.Binomial<double>([1, double.NaN], 3);
        Assert.Throws<ArgumentException>(() => model.Observe("hits", foreign, counts));
        Assert.Throws<ArgumentException>(() => model.Observe("hits", three, counts));
        Assert.Throws<ArgumentException>("counts", () => model.Observe("hits", new BetaBinomial(x, 1), missing));
        Assert.Throws<ArgumentException>(() => model.Outcome("hits", foreign, [3]));
        Assert.Throws<ArgumentException>(() => model.Outcome("hits", three, [3, 4]));
        Assert.Throws<ArgumentException>("trials", () => model.Outcome("hits", new BetaBinomial(x, 1), []));
        Assert.Throws<ArgumentException>("trials", () => model.Outcome("hits", new BetaBinomial(x, 1), [3, -1]));
        Assert.Equal(before, model.Compile().Evaluate([0.2], new double[1]));
        model.Scope("study").Observe("hits", new BetaBinomial(x, 1), counts);
        model.Observe("hits", new BetaBinomial(x, 1), counts);
    }

    [Fact]
    public void AShapeThatIsNotPositiveIsRejected()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Observe("hits", new BetaBinomial(x, 1), Response.Binomial([1, 2], 3));
        var gradient = new double[1];
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([-0.1], gradient));
        Assert.True(double.IsNaN(gradient[0]));
        var draws = model.SamplePrior(50, 3, token);
        Assert.Throws<ArithmeticException>(() => model.Simulate(draws, 4, token));
        var batch = draws.BeginUpdate();
        batch.Observe("more", new BetaBinomial(batch.Retain("x"), 1), Response.Binomial([1], 3));
        Assert.Throws<ArithmeticException>(() => batch.Update(cancellationToken: token));
    }

    [Theory]
    [InlineData(-200)]
    [InlineData(-37)]
    [InlineData(-2)]
    [InlineData(2)]
    [InlineData(37)]
    [InlineData(200)]
    public void BothTailsKeepTheSmallShapeOfABetaParameterAndALogisticRegression(double logit)
    {
        var expected = LogProbability(9, 10, 3 / (1 + Math.Exp(-logit)), 3 / (1 + Math.Exp(logit)));
        var model = new Model();
        var rate = model.Parameter("rate", new Beta(1, 1));
        model.Observe("hits", BetaBinomial.FromMeanAndConcentration(rate, 3), Response.Binomial([9], 10));
        // Beta(1, 1) has a density of one, so its log odds have the density p (1 - p).
        var prior = -logit - (2 * Math.Log(1 + Math.Exp(-logit)));
        Assert.Equal(prior + expected, model.Compile().Evaluate([logit], new double[1]), 11);
        GraphTests.CheckGradient(model.Compile(), [logit]);

        var design = new DesignMatrixBuilder(1).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Binomial([9], 10), Link.Logit);
        var regression = new Model();
        var mean = spec.PredictMean(regression.Coefficients("beta", design.Schema, new Normal(0, 1)));
        regression.Observe("hits", BetaBinomial.FromMeanAndConcentration(mean, 3), Response.Binomial([9], 10));
        prior = (-0.5 * logit * logit) - (0.5 * Math.Log(2 * Math.PI));
        Assert.Equal(prior + expected, regression.Compile().Evaluate([logit], new double[1]), 9);
        GraphTests.CheckGradient(regression.Compile(), [logit], 1e-6);
    }

    [Theory]
    [InlineData(1e-20, 1e-40)]
    [InlineData(1e-200, 1e-200)]
    [InlineData(0.3, 2)]
    public void TheDerivativesOfOneTrialMatchTheirClosedForms(double alpha, double beta)
    {
        // The probability of a success is α / (α + β).
        var total = alpha + beta;
        double[][] expected = [[-1 / total, alpha / total / beta], [beta / total / alpha, -1 / total]];
        foreach (var hits in new[] { 0, 1 })
        {
            var model = new Model();
            model.Observe("y", new BetaBinomial(model.FreeParameter("a"), model.FreeParameter("b")), Response.Binomial([hits], 1));
            var gradient = new double[2];
            var value = model.Compile().Evaluate([alpha, beta], gradient);
            Assert.Equal(Math.Log((hits == 1 ? alpha : beta) / total), value, 1e-12);
            for (var i = 0; i < 2; i++)
            {
                Assert.InRange(gradient[i] / expected[hits][i], 1 - 1e-12, 1 + 1e-12);
            }
        }
    }

    [Fact]
    public void RowsAddUpWithCommonAndSeparateShapes()
    {
        var model = new Model();
        var a = model.Parameter("a", new LogNormal(0, 1));
        var b = model.Parameter("b", new LogNormal(0, 1), new Dimension("row", 3));
        model.Observe("y", new BetaBinomial(a, b), Response.Binomial([0, 4, 9], [5, 7, 9]));
        model.Observe("z", new BetaBinomial(a, a), Response.Binomial([3, 2], [5, 7]));
        double[] point = [0.3, -0.2, 0.8, 1.4];
        GraphTests.CheckGradient(model.Compile(), point);
        var expected = point.Sum(u => (-0.5 * u * u) - (0.5 * Math.Log(2 * Math.PI)));
        var shape = Math.Exp(0.3);
        expected += LogProbability(0, 5, shape, Math.Exp(-0.2)) + LogProbability(4, 7, shape, Math.Exp(0.8))
            + LogProbability(9, 9, shape, Math.Exp(1.4)) + LogProbability(3, 5, shape, shape) + LogProbability(2, 7, shape, shape);
        Assert.Equal(expected, model.Compile().Evaluate(point, new double[4]), 11);
    }

    private static (double LogMass, double Rate, double LogSize) Integrate(int without)
    {
        const double step = 0.05;
        double mass = 0, rate = 0, logSize = 0;
        for (var u = -12.0; u <= 12; u += step)
        {
            var p = 1 / (1 + Math.Exp(-u));
            for (var v = -6.0; v <= 8; v += step)
            {
                var size = Math.Exp(v);
                var log = Math.Log(6) + (2 * Math.Log(p)) + (2 * Math.Log(1 - p)) - (0.5 * (v - 1) * (v - 1))
                    - (0.5 * Math.Log(2 * Math.PI));
                for (var i = 0; i < s_hits.Length; i++)
                {
                    log += i == without ? 0 : LogProbability(s_hits[i], Trials, p * size, (1 - p) * size);
                }

                var weight = Math.Exp(log) * step * step;
                mass += weight;
                rate += weight * p;
                logSize += weight * v;
            }
        }

        return (Math.Log(mass), rate / mass, logSize / mass);
    }

    // Products of the ratios that define the distribution, with no gamma function.
    private static double LogProbability(int successes, int trials, double alpha, double beta)
    {
        var result = 0.0;
        for (var i = 0; i < trials; i++)
        {
            var success = i < successes;
            var j = success ? i : i - successes;
            result += Math.Log((success ? alpha + j : beta + j) / (alpha + beta + i));
            result += success ? 0 : Math.Log((successes + j + 1.0) / (j + 1));
        }

        return result;
    }

    private static PointwiseLogLikelihood ScoreBetaBinomial(int[] hits, int trials, string name)
    {
        var model = new Model();
        model.Observe(name, new BetaBinomial(model.Parameter("shape", new LogNormal(0, 1)), 2),
            Response.Binomial(hits, trials));
        return Score(model, name);
    }

    private static PointwiseLogLikelihood Binomial(int[] hits, int trials, string name)
    {
        var design = new DesignMatrixBuilder(hits.Length).Intercept().Build();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe(name, new RegressionSpec(design, Response.Binomial(hits, trials), Link.Logit), beta);
        return Score(model, name);
    }

    private static PointwiseLogLikelihood Score(Model model, string name)
    {
        var token = TestContext.Current.CancellationToken;
        var fit = model.Sample(new NutsOptions(91) { Chains = 2, Warmup = 200, Draws = 300 }, cancellationToken: token);
        return model.LogLikelihood(fit, name, token);
    }
}
