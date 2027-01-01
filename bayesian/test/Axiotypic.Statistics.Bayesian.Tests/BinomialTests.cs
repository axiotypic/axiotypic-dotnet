// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class BinomialTests
{
    private const int Trials = 10;
    private static readonly int[] s_hits = [3, 5, 4, 2, 6, 5, 3, 4];

    [Fact]
    public void ALogisticRegressionMatchesTheOneFromASpecification()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0.5, 2]).Build();
        var counts = Response.Binomial([2, 0, 7], [4, 5, 7]);
        var spec = new RegressionSpec(design, counts, Link.Logit, Offset.Fixed([0.3, -0.2, 0.1]));
        double[] point = [-0.4, 1.3];
        var regression = Build((model, beta) => model.Observe("hits", spec, beta));
        var logit = Build((model, beta) => model.Observe("hits", new Binomial(Functions.Logistic(Predictor(beta))), counts));
        var mean = Build((model, beta) =>
            model.Observe("hits", new Binomial(spec.PredictMean(beta)), counts));
        var ratio = Build((model, beta) =>
        {
            var odds = Functions.Exp(Predictor(beta));
            model.Observe("hits", new Binomial(odds / (1 + odds)), counts);
        });
        var expected = Density.Evaluate(regression, point);
        Assert.Equal(expected, Density.Evaluate(logit, point));
        Assert.Equal(expected, Density.Evaluate(mean, point));

        // The ratio has a few rounding errors. They change 16 trials with predictors up to 2 by less than 1e-12.
        var actual = Density.Evaluate(ratio, point);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 1e-12);
        }

        var options = new NutsOptions(23) { Chains = 2, Warmup = 200, Draws = 200 };
        var fit = regression.Sample(options, cancellationToken: token);
        var other = logit.Sample(options, cancellationToken: token);
        Assert.Equal(fit["beta"].Draws(1), other["beta"].Draws(1));
        Assert.Equal(regression.PredictExpectedResponse(fit, token)["hits"].Draws(2), logit.PredictExpectedResponse(other, token)["hits"].Draws(2));
        Assert.Equal(regression.Simulate(fit, 5, token)["hits"].Draws(2), logit.Simulate(other, 5, token)["hits"].Draws(2));
        var reference = regression.LogLikelihood(fit, "hits", token);
        var candidate = logit.LogLikelihood(other, "hits", token);
        Assert.Equal(reference.Distribution, candidate.Distribution);
        Assert.Equal(reference.Kind, candidate.Kind);
        Assert.Equal(0, ModelComparison.Compare(reference.Loo(token), candidate.Loo(token)).ElpdDifference);

        Expr Predictor(CoefficientExpr beta) => Functions.Dot(design, beta) + Expr.Constant([0.3, -0.2, 0.1]);

        Model Build(Action<Model, CoefficientExpr> observe)
        {
            var model = new Model();
            observe(model, model.Coefficients("beta", design.Schema, new Normal(0, 1)));
            return model;
        }
    }

    [Theory]
    [InlineData(0.4, -1.1)]
    [InlineData(-2.5, 1.8)]
    [InlineData(3, 0.2)]
    public void AProbabilityFromTwoParametersHasTheRightDensityAndGradient(double first, double second)
    {
        // A test finds a share of the affected people and gives a false alarm for some of the others.
        var counts = Response.Binomial([1, 6, 9], [5, 8, 9]);
        double[] scales = [1, 0.5, 0.9];
        double[] weights = [1, 2, -1];
        var model = new Model();
        var prevalence = Functions.Logistic(model.FreeParameter("prevalence"));
        var sensitivity = Functions.Logistic(model.FreeParameter("sensitivity"));
        var positive = (prevalence * sensitivity) + ((1 - prevalence) * 0.05);
        model.Observe("common", new Binomial(positive), counts);
        model.Observe("rows", new Binomial(positive * Expr.Constant(scales)), counts);
        model.Observe("logit", new Binomial(Functions.Logistic(
            (Functions.Log(prevalence) * Expr.Constant(weights)) + sensitivity)), counts);

        double[] point = [first, second];
        var (p, s) = (Logistic(first), Logistic(second));
        var rate = (p * s) + ((1 - p) * 0.05);
        var expected = 0.0;
        for (var i = 0; i < counts.Count; i++)
        {
            foreach (var q in new[] { rate, rate * scales[i], Logistic((Math.Log(p) * weights[i]) + s) })
            {
                expected += LogProbability(counts.Successes[i], counts.Trials[i], q);
            }
        }

        // 66 trials with log probabilities of at most 7 and about ten rounding errors each give 1e-12.
        Assert.Equal(expected, model.Compile().Evaluate(point, new double[2]), 1e-11);
        GraphTests.CheckGradient(model.Compile(), point);
    }

    [Theory]
    [InlineData(0, 4, 0, 0, -4)]
    [InlineData(4, 4, 1, 0, 4)]
    [InlineData(1, 4, 0, double.NegativeInfinity, double.NaN)]
    [InlineData(4, 4, 0, double.NegativeInfinity, double.NaN)]
    [InlineData(3, 4, 1, double.NegativeInfinity, double.NaN)]
    [InlineData(0, 4, 1, double.NegativeInfinity, double.NaN)]
    [InlineData(0, 4, -5e-324, double.NegativeInfinity, double.NaN)]
    [InlineData(4, 4, 1.0000000000000002, double.NegativeInfinity, double.NaN)]
    [InlineData(2, 4, -0.5, double.NegativeInfinity, double.NaN)]
    [InlineData(2, 4, 1.5, double.NegativeInfinity, double.NaN)]
    public void AProbabilityAtALimitIsPossibleOnlyIfTheCountsAllowIt(int hits, int trials, double probability,
        double density, double derivative)
    {
        var model = new Model();
        model.Observe("hits", new Binomial(model.FreeParameter("p")), Response.Binomial([hits], trials));
        Assert.Equal([density, derivative], Density.Evaluate(model, [probability]));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(0)]
    [InlineData(1)]
    public void AFitLeavesOutThePositionsWithoutAProbability(int hits)
    {
        // Half of the prior lies outside the range. With no successes the density jumps to zero at p = 0.
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var p = model.Parameter("p", new Normal(0.2, 0.5));
        model.Observe("hits", new Binomial(p), Response.Binomial([hits], 4));
        var fit = model.Sample(new NutsOptions(71) { Chains = 4, Warmup = 500, Draws = 4000 }, cancellationToken: token);
        double mass = 0, mean = 0;
        const int steps = 100_000;
        for (var i = 0; i < steps; i++)
        {
            var x = (i + 0.5) / steps;
            var weight = Math.Exp(-2 * (x - 0.2) * (x - 0.2)) * Math.Pow(x, hits) * Math.Pow(1 - x, 4 - hits);
            mass += weight;
            mean += weight * x;
        }

        // The standard deviation is below 0.2, so 1000 effective draws give five standard errors of 0.03.
        Assert.All(fit["p"].Draws(), x => Assert.InRange(x, 0, 1));
        Assert.InRange(Math.Abs(fit["p"].Summary(0, 0.9, token).Mean - (mean / mass)), 0, 0.03);
    }

    [Fact]
    public void AnUpdateDropsTheDrawsThatCannotGiveTheCounts()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var source = model.SamplePrior(1000, 3, token);
        var batch = source.BeginUpdate();
        // This rounds to 0 for a large x and to 1 for a small one. The product hides the exponential, which would otherwise
        // keep the logarithm.
        var p = Functions.Exp(-Functions.Exp(20 * batch.Retain("x"))) * 1;
        batch.Observe("hits", new Binomial(p), Response.Binomial([0], 3));
        var weights = batch.Update(smooth: false, cancellationToken: token).RawLogWeights();
        var seen = new int[3];
        for (var d = 0; d < source.Draws; d++)
        {
            var x = source["x"].ChainValues(0)[d, 0];
            if (x > 0.4)
            {
                seen[0]++;
                Assert.Equal(0, weights[0, d]);
            }
            else if (x < -2.2)
            {
                seen[1]++;
                Assert.Equal(double.NegativeInfinity, weights[0, d]);
            }
            else if (Math.Abs(x) < 0.3)
            {
                // 1 − p is at least 0.002, so a few rounding errors in p change its logarithm by less than 1e-12.
                seen[2]++;
                Assert.Equal(3 * Math.Log(1 - Math.Exp(-Math.Exp(20 * x))), weights[0, d], 1e-11);
            }
        }

        Assert.All(seen, count => Assert.True(count > 0));
    }

    [Fact]
    public void AnUpdateOrPredictionRefusesAValueThatIsNotAProbability()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Outcome("future", new Binomial(x), [3]);
        var draws = model.SamplePrior(50, 3, token);
        var error = Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(draws, token));
        Assert.Contains("'future'", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArithmeticException>(() => model.Simulate(draws, 4, token));
        var batch = draws.BeginUpdate();
        batch.Observe("more", new Binomial(batch.Retain("x")), Response.Binomial([0], 3));
        Assert.Throws<ArithmeticException>(() => batch.Update(cancellationToken: token));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(40)]
    [InlineData(700)]
    public void ABetaValueKeepsItsLogOddsWhereItRoundsToOne(double logit)
    {
        // The rate rounds to 1 at the two larger values, and there is a failure in each row.
        var counts = Response.Binomial([9, 4], [10, 5]);
        var groups = new Dimension("site", 2);
        double[] point = [logit, -logit];
        var expected = Density.Evaluate(Build(_ => u => new Binomial(Functions.Logistic(u))), point);
        Assert.True(double.IsFinite(expected[0]));
        Assert.Equal(expected, Density.Evaluate(Build(rates => _ => new Binomial(rates)), point));
        Assert.Equal(expected, Density.Evaluate(Build(rates => _ => new Binomial(1 - (1 - rates))), point));
        // A lookup in reverse order gives each row the rate of the other.
        var reversed = Density.Evaluate(Build(_ => u => new Binomial(Functions.Logistic(Functions.Gather(u, [1, 0])))), point);
        Assert.NotEqual(expected, reversed);
        Assert.Equal(reversed, Density.Evaluate(Build(rates => _ =>
            new Binomial(Functions.Gather(rates, [1, 0]))), point));
        var complement = Density.Evaluate(Build(_ => u => new Binomial(Functions.Logistic(-u))), point);
        Assert.Equal(complement, Density.Evaluate(Build(rates => _ => new Binomial(1 - rates)), point));

        Model Build(Func<Expr, Func<Expr, Binomial>> create)
        {
            var model = new Model();
            var rates = model.Parameter("rate", new Beta(2, 3), groups);
            model.Observe("hits", create(rates)(Functions.Log(rates) - Functions.Log(1 - rates)), counts);
            return model;
        }
    }

    [Theory]
    [InlineData(40)]
    [InlineData(700)]
    public void PredictionsUseTheLogOddsToo(double logit)
    {
        // The inverse logit rounds to 1, so a subtraction would give 0.
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        var complement = 1 - Functions.Logistic(logit);
        model.Outcome("complement", new Binomial(complement), [1]);
        model.Outcome("rows", new Binomial(Functions.Gather(complement, [0, 0])), [1, 1]);
        model.Outcome("logit", new Binomial(Functions.Logistic(-logit)), [1]);

        var means = model.PredictExpectedResponse(model.SamplePrior(1, 1, token), token);

        var expected = means["logit"].Draws()[0];
        Assert.True(expected > 0);
        // One row and two rows can round differently in the last digit.
        Assert.Equal(expected, means["complement"].Draws()[0], expected * 1e-15);
        Assert.Equal(expected, means["rows"].Draws(1)[0], expected * 1e-15);
    }

    [Fact]
    public void PredictionsSkipUnusedExponentialRows()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var log = model.Parameter("log", new Normal(Expr.Constant([-1, 800]), 1e-3), new Dimension("site", 2));
        var probability = Functions.Exp(log)[0];
        model.Observe("next", new Binomial(probability), Response.Binomial([1], 1));
        Assert.True(double.IsFinite(Density.Evaluate(model, [-1, 800])[0]));
        var draws = model.SamplePrior(10, 5, token);
        Assert.Equal(draws["log"].Draws(0).Select(Math.Exp), model.PredictExpectedResponse(draws, token)["next"].Draws());
        Assert.All(model.Simulate(draws, 6, token)["next"].Draws(), value => Assert.InRange(value, 0, 1));
    }

    // The values are from Python's decimal module with 60 digits. A double rounds e^-800 to 0 and e^-1e-20 to 1.
    [Theory]
    [InlineData(-1, 3, 5, -1.614765197780118, 1.836046586261347)]
    [InlineData(-0.5, 0, 5, -4.663760647835943, -7.707470412683992)]
    [InlineData(-710, 1, 1, -710, 1)]
    [InlineData(-745, 1000, 1000, -745_000, 1000)]
    [InlineData(-800, 2, 2, -1600, 2)]
    [InlineData(-800, 0, 2, 0, 0)]
    [InlineData(-2e-5, 1, 2, -10.126661103833671, -49998.50000166666)]
    [InlineData(-1e-20, 0, 1, -46.051701859880914, -1e20)]
    [InlineData(0, 2, 2, 0, 2)]
    [InlineData(0, 1, 2, double.NegativeInfinity, double.NaN)]
    [InlineData(1e-3, 2, 2, double.NegativeInfinity, double.NaN)]
    public void AnExponentialUsesItsLogarithm(double x, int hits, int trials, double density, double derivative)
    {
        var expected = new[] { density, derivative };
        Check(p => p, 1);
        Check(p => Functions.Gather(p, [0, 0, 0]), 3);

        void Check(Func<Expr, Expr> shape, int rows)
        {
            var model = new Model();
            var p = shape(Functions.Exp(model.FreeParameter("x")));
            var counts = Response.Binomial(Enumerable.Repeat(hits, rows).ToArray(), trials);
            model.Observe("hits", new Binomial(p), counts);
            var actual = Density.Evaluate(model, [x]);
            for (var i = 0; i < 2; i++)
            {
                // Each term has a few rounding errors.
                var tolerance = double.IsFinite(expected[i]) ? Math.Abs(expected[i]) * rows * 1e-14 : 0;
                Assert.Equal(expected[i] * rows, actual[i], tolerance);
            }
        }
    }

    [Fact]
    public void AProbabilityThatRoundsDownToOneHasNoPositiveLogMass()
    {
        // exp(1e-16) is less than half a step above one. The likelihood accepts the same
        // upper limit as prediction, with the one-sided derivative for a row of successes.
        var model = new Model();
        var p = Functions.Exp(model.FreeParameter("x"));
        model.Observe("hits", new Binomial(p), Response.Binomial([4], 4));
        Assert.Equal([0, 4], Density.Evaluate(model, [1e-16]));
    }

    [Fact]
    public void LargeCountsKeepBothLogitTailsAcrossRowBlocks()
    {
        const int Rows = 4101;
        const int Count = 1_000_000;
        var model = new Model();
        var x = model.FreeParameter("x");
        var logits = x * Expr.Constant(Enumerable.Range(0, Rows).Select(i => i % 2 == 0 ? 1.0 : -1.0).ToArray());
        var hits = Enumerable.Range(0, Rows).Select(i => i % 2 == 0 ? Count : 0).ToArray();
        model.Observe("rows", new Binomial(Functions.Logistic(logits)), Response.Binomial(hits, Count));
        model.Observe("shared", new Binomial(Functions.Logistic(x)), Response.Binomial([Count, Count], Count));

        // At 750 each unscaled tail rounds to zero. The next term of the series is negligible
        // even after scaling. Allow one subnormal step per count term and one for the total.
        var expected = Math.Exp(Math.Log((Rows + 2.0) * Count) - 750);
        var tolerance = (Rows + 3) * double.Epsilon;
        var actual = Density.Evaluate(model, [750]);
        Assert.Equal(-expected, actual[0], tolerance);
        Assert.Equal(expected, actual[1], tolerance);
    }

    [Fact]
    public void ManyFailuresKeepTheSmallLogProbabilityAndItsDerivative()
    {
        const int TrialsPerRow = 1_000_000;
        var model = new Model();
        var p = Functions.Exp(model.FreeParameter("x"));
        model.Observe("hits", new Binomial(p), Response.Binomial([0], TrialsPerRow));
        foreach (var x in new[] { -710.0, -750.0 })
        {
            // The omitted terms in ln(1 - p) and -p / (1 - p) are of order p². Even after a million
            // trials they round to zero. Allow for rounding in x + ln(n) and one subnormal step.
            var expected = -Math.Exp(x + Math.Log(TrialsPerRow));
            var tolerance = Math.Max(double.Epsilon, -expected * 1e-12);
            var actual = Density.Evaluate(model, [x]);
            Assert.Equal(expected, actual[0], tolerance);
            Assert.Equal(expected, actual[1], tolerance);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFitAndLeaveOneOutAgreeWithTheExactPosterior()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var rate = model.Parameter("rate", new Beta(2, 3));
        model.Observe("hits", new Binomial(rate * Expr.Constant([1])), Response.Binomial(s_hits, Trials));
        var fit = model.Sample(new NutsOptions(347) { Chains = 4, Warmup = 500, Draws = 4000 }, cancellationToken: token);

        // The posterior is a beta distribution. Its standard deviation is 0.05, so 4000 effective draws give five
        // standard errors of 0.004.
        var alpha = 2.0 + s_hits.Sum();
        var beta = 3.0 + (Trials * s_hits.Length) - s_hits.Sum();
        Assert.InRange(Math.Abs(fit["rate"].Summary(0, 0.9, token).Mean - (alpha / (alpha + beta))), 0, 0.005);
        var likelihood = model.LogLikelihood(fit, "hits", token);
        Assert.Equal("Binomial", likelihood.Distribution);
        Assert.Equal(LikelihoodKind.Probability, likelihood.Kind);
        var loo = likelihood.Loo(token);
        Assert.Equal(0, loo.WarningCount);
        for (var i = 0; i < s_hits.Length; i++)
        {
            // Without row i the count has a beta-binomial distribution. The weights vary by less than 0.4.
            var (k, m) = (s_hits[i], Trials - s_hits[i]);
            var expected = BetaBinomial(k, m, alpha - k, beta - m);
            Assert.InRange(Math.Abs(loo.Pointwise[i].Elpd - expected), 0, 0.03);
        }

        static double BetaBinomial(int successes, int failures, double alpha, double beta)
        {
            var result = LogChoose(successes + failures, successes);
            for (var j = 0; j < successes + failures; j++)
            {
                result += Math.Log((j < successes ? alpha + j : beta + j - successes) / (alpha + beta + j));
            }

            return result;
        }
    }

    [Fact]
    public void AnUpdateWeightsDrawsByTheNewCountsAndPredictsMore()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("rate", new Beta(2, 2));
        var source = model.SamplePrior(500, 3, token);
        var batch = source.BeginUpdate();
        var rate = batch.Retain("rate");
        var shift = Functions.Log(rate) - Functions.Log(1 - rate) + 0.5;
        batch.Observe("product", new Binomial(rate * 0.9), Response.Binomial([4, 0], [10, 5]));
        batch.Observe("logit", new Binomial(Functions.Logistic(shift)), Response.Binomial([7], 10));
        batch.Outcome("future", new Binomial(rate * Expr.Constant([0.9, 0.2])), [20, 30]);
        var updated = batch.Update(smooth: false, cancellationToken: token);
        var weights = source["rate"].Draws().Select(p => Math.Exp(LogProbability(4, 10, 0.9 * p)
            + LogProbability(0, 5, 0.9 * p) + LogProbability(7, 10, Logistic(Math.Log(p / (1 - p)) + 0.5)))).ToArray();
        var expected = source["rate"].Draws().Zip(weights, (p, w) => p * w).Sum() / weights.Sum();
        Assert.Equal(expected, updated["rate"].Summary(0, 0.9, token).Mean, 11);
        var means = batch.PredictExpectedResponse(updated, token)["future"];
        Assert.Equal(18 * source["rate"].Draws()[9], means.Draws(0)[9], 12);
        Assert.Equal(6 * source["rate"].Draws()[9], means.Draws(1)[9], 12);
        Assert.All(batch.Simulate(updated, 4, token)["future"].Draws(0), k => Assert.InRange(k, 0, 20));
    }

    [Theory]
    [InlineData(0.3, 12)]
    [InlineData(0.02, 40)]
    [InlineData(0.95, 60)]
    public void SimulatedCountsHaveTheExpectedMeanAndVariance(double p, int trials)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        model.Outcome("probability", new Binomial(p), [trials]);
        model.Outcome("logit", new Binomial(Functions.Logistic(Math.Log(p / (1 - p)))), [trials]);
        model.Outcome("limits", new Binomial(Expr.Constant([0, 1])), [trials, trials]);
        var draws = model.SamplePrior(50_000, 41, token);
        var means = model.PredictExpectedResponse(draws, token);
        var counts = model.Simulate(draws, 42, token);
        var variance = trials * p * (1 - p);
        var fourth = variance * (1 + (3 * (trials - 2) * p * (1 - p)));
        foreach (var name in new[] { "probability", "logit" })
        {
            Assert.Equal(trials * p, means[name].Draws()[0], 12);
            var values = counts[name].Draws();
            Assert.All(values, k => Assert.True(k >= 0 && k <= trials && k == Math.Floor(k)));
            PositiveAndUnitPriorTests.CheckMoments(values, trials * p, variance, fourth);
        }

        Assert.All(counts["limits"].Draws(0), k => Assert.Equal(0, k));
        Assert.All(counts["limits"].Draws(1), k => Assert.Equal(trials, k));
    }

    [Fact]
    public void AFailedDeclarationLeavesTheModelUnchanged()
    {
        var model = new Model();
        var x = model.Parameter("x", new Beta(1, 1));
        var counts = Response.Binomial([1, 2], 3);
        var before = Density.Evaluate(model, [0.2]);
        Assert.Throws<ArgumentNullException>("probability", () => new Binomial(null!));
        Assert.Throws<ArgumentOutOfRangeException>("probability", () => new Binomial(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>("probability",
            () => new Binomial(Expr.Constant([0.5, 1.1])));
        var valid = new Binomial(x);
        var foreign = new Binomial(new Model().Parameter("x", new Beta(1, 1)));
        var three = new Binomial(Functions.Logistic(x + Expr.Constant([1, 2, 3])));
        var missing = Response.Binomial<double>([1, double.NaN], 3);
        Assert.Throws<ArgumentNullException>("distribution", () => model.Observe("hits", (Binomial)null!, counts));
        Assert.Throws<ArgumentNullException>("counts", () => model.Observe("hits", valid, null!));
        Assert.Throws<ArgumentNullException>("distribution", () => model.Outcome("hits", (Binomial)null!, [3]));
        Assert.Throws<ArgumentException>(() => model.Observe("hits", foreign, counts));
        Assert.Throws<ArgumentException>(() => model.Observe("hits", three, counts));
        Assert.Throws<ArgumentException>("counts", () => model.Observe("hits", valid, missing));
        Assert.Throws<ArgumentException>(() => model.Outcome("hits", foreign, [3]));
        Assert.Throws<ArgumentException>(() => model.Outcome("hits", three, [3, 4]));
        Assert.Throws<ArgumentException>("trials", () => model.Outcome("hits", valid, []));
        Assert.Throws<ArgumentException>("trials", () => model.Outcome("hits", valid, [3, -1]));
        Assert.Equal(before, Density.Evaluate(model, [0.2]));
        model.Scope("study").Observe("hits", valid, counts);
        model.Observe("hits", valid, counts);
    }

    private static double Logistic(double x) => 1 / (1 + Math.Exp(-x));

    private static double LogProbability(int successes, int trials, double p) =>
        LogChoose(trials, successes) + (successes * Math.Log(p)) + ((trials - successes) * Math.Log(1 - p));

    private static double LogChoose(int trials, int successes) =>
        Enumerable.Range(1, successes).Sum(j => Math.Log((trials - successes + j) / (double)j));
}
