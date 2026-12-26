// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

public sealed class PoissonLikelihoodTests
{
    private static readonly int[] s_events = [5, 3, 9, 2, 6, 1, 4, 5];
    private static readonly double[] s_hours = [2, 1, 3, 1, 2, 1, 1, 2];

    [Fact]
    public void APoissonRegressionMatchesTheOneFromASpecification()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0.5, 2]).Build();
        var counts = Response.Poisson([2, 0, 7]);
        var spec = new RegressionSpec(design, counts, Link.Log, Offset.LogExposure([1d, 2, 0.5]));
        double[] point = [-0.4, 1.3];
        var regression = Build((model, beta) => model.Observe("events", spec, beta));
        var log = Build((model, beta) => model.Observe("events", PoissonLikelihood.FromLog(Predictor(beta)), counts));
        var mean = Build((model, beta) =>
            model.Observe("events", PoissonLikelihood.FromRate(spec.PredictMean(beta)), counts));
        // The product hides the exponential, so this takes the logarithm of the rate.
        var rate = Build((model, beta) =>
            model.Observe("events", PoissonLikelihood.FromRate(Functions.Exp(Predictor(beta)) * 1), counts));
        var expected = Evaluate(regression, point);
        Assert.Equal(expected, Evaluate(log, point));
        Assert.Equal(expected, Evaluate(mean, point));

        // The rates have a few rounding errors. With 9 events and rates up to 5 they change a result by less than 1e-12.
        var actual = Evaluate(rate, point);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 1e-12);
        }

        var options = new NutsOptions(23) { Chains = 2, Warmup = 200, Draws = 200 };
        var fit = regression.Sample(options, cancellationToken: token);
        var other = log.Sample(options, cancellationToken: token);
        Assert.Equal(fit["beta"].Draws(1), other["beta"].Draws(1));
        Assert.Equal(regression.Predict(fit, token)["events"].Draws(2), log.Predict(other, token)["events"].Draws(2));
        Assert.Equal(regression.Simulate(fit, 5, token)["events"].Draws(2), log.Simulate(other, 5, token)["events"].Draws(2));
        var reference = regression.LogLikelihood(fit, "events", token);
        var candidate = log.LogLikelihood(other, "events", token);
        Assert.Equal(reference.Distribution, candidate.Distribution);
        Assert.Equal(reference.Kind, candidate.Kind);
        Assert.Equal(0, ModelComparison.Compare(reference.Loo(token), candidate.Loo(token)).ElpdDifference);

        Expr Predictor(CoefficientExpr beta) =>
            Functions.Dot(design, beta) + Expr.Constant([Math.Log(1), Math.Log(2), Math.Log(0.5)]);

        Model Build(Action<Model, CoefficientExpr> observe)
        {
            var model = new Model();
            observe(model, model.Coefficients("beta", design.Schema, new Normal(0, 1)));
            return model;
        }
    }

    [Theory]
    [InlineData(0.7, 1.3)]
    [InlineData(3, -0.4)]
    [InlineData(10, 4)]
    public void ABackgroundPlusASlopeHasTheRightDensityAndGradient(double background, double slope)
    {
        var counts = Response.Poisson([3, 0, 9]);
        double[] x = [0.5, 1, 2.5];
        var model = new Model();
        var b = model.FreeParameter("background");
        var s = model.FreeParameter("slope");
        model.Observe("rows", PoissonLikelihood.FromRate(b + (s * Expr.Constant(x))), counts);
        model.Observe("common", PoissonLikelihood.FromRate(b), counts);
        model.Observe("log", PoissonLikelihood.FromLog(0.1 * (b + (s * Expr.Constant(x)))), counts);
        model.Observe("common log", PoissonLikelihood.FromLog(0.1 * b), counts);

        double[] point = [background, slope];
        var expected = 0.0;
        for (var i = 0; i < counts.Count; i++)
        {
            var rate = background + (slope * x[i]);
            foreach (var mean in new[] { rate, background, Math.Exp(0.1 * rate), Math.Exp(0.1 * background) })
            {
                expected += LogProbability(counts.Counts[i], mean);
            }
        }

        // The terms add up to less than 300, and a few rounding errors of each are below 1e-12.
        Assert.Equal(expected, model.Compile().Evaluate(point, new double[2]), 1e-11);
        GraphTests.CheckGradient(model.Compile(), point);
    }

    [Theory]
    [InlineData(0, 0, 0, -1)]
    [InlineData(1, 0, double.NegativeInfinity, double.NaN)]
    [InlineData(3, 0, double.NegativeInfinity, double.NaN)]
    [InlineData(0, -5e-324, double.NegativeInfinity, double.NaN)]
    [InlineData(3, -5e-324, double.NegativeInfinity, double.NaN)]
    [InlineData(0, -0.5, double.NegativeInfinity, double.NaN)]
    [InlineData(2, -0.5, double.NegativeInfinity, double.NaN)]
    public void ARateOfZeroAllowsOnlyACountOfZeroAndANegativeRateAllowsNone(int count, double rate, double density,
        double derivative)
    {
        var model = new Model();
        model.Observe("events", PoissonLikelihood.FromRate(model.FreeParameter("rate")), Response.Poisson([count]));
        Assert.Equal([density, derivative], Evaluate(model, [rate]));
    }

    // The count divided by the rate overflows, so only the logarithm has a gradient.
    [Fact]
    public void ATinyExposureNeedsTheLogarithm()
    {
        Assert.Equal([double.NegativeInfinity, double.NaN], Evaluate(Build(x => PoissonLikelihood.FromRate(x * 1e-310)), [1]));
        var actual = Evaluate(Build(x => PoissonLikelihood.FromLog(Functions.Log(x) + Math.Log(1e-310))), [1]);
        Assert.Equal(-310 * Math.Log(10), actual[0], 1e-11);
        Assert.Equal(1, actual[1], 1e-14);

        static Model Build(Func<Expr, PoissonLikelihood> create)
        {
            var model = new Model();
            model.Observe("events", create(model.FreeParameter("x")), Response.Poisson([1]));
            return model;
        }
    }

    [Fact]
    public void ARowWithoutExposureAllowsOnlyACountOfZero()
    {
        var possible = Evaluate(Build([0, 2, 3]), [1.5]);
        Assert.Equal(LogProbability(2, 1.5) + LogProbability(3, 3), possible[0], 1e-14);
        // The derivatives for the rates are −1, 2 / 1.5 − 1 and 3 / 3 − 1. The first exposure is zero.
        Assert.Equal((2 / 1.5) - 1, possible[1], 1e-14);
        Assert.Equal([double.NegativeInfinity, double.NaN], Evaluate(Build([1, 2, 3]), [1.5]));

        static Model Build(int[] counts)
        {
            var model = new Model();
            var rate = model.FreeParameter("rate");
            model.Observe("events", PoissonLikelihood.FromRate(rate * Expr.Constant([0, 1, 2])), Response.Poisson(counts));
            return model;
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(0)]
    [InlineData(1)]
    public void AFitLeavesOutThePositionsWithANegativeRate(int count)
    {
        // About a third of the prior is negative. With a count of zero the density jumps to zero at a rate of 0.
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var rate = model.Parameter("rate", new Normal(0.5, 1));
        model.Observe("events", PoissonLikelihood.FromRate(rate), Response.Poisson([count]));
        var fit = model.Sample(new NutsOptions(71) { Chains = 4, Warmup = 500, Draws = 4000 }, cancellationToken: token);
        double mass = 0, mean = 0;
        const int steps = 100_000;
        for (var i = 0; i < steps; i++)
        {
            // The prior beyond 10 is below 1e-20.
            var x = 10 * (i + 0.5) / steps;
            var weight = Math.Exp((-0.5 * (x - 0.5) * (x - 0.5)) - x) * Math.Pow(x, count);
            mass += weight;
            mean += weight * x;
        }

        // The standard deviation is below 0.8, so 1000 effective draws give five standard errors of 0.13.
        Assert.All(fit["rate"].Draws(), x => Assert.True(x >= 0));
        Assert.InRange(Math.Abs(fit["rate"].Summary().Mean - (mean / mass)), 0, 0.13);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(1, false)]
    [InlineData(-1, true)]
    [InlineData(1, true)]
    public void AnUpdateDropsTheDrawsThatCannotGiveTheCounts(int sign, bool isLog)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var source = model.SamplePrior(1000, 3, token);
        var batch = source.BeginUpdate();
        // For a large x this rounds to 0 with the first sign and overflows with the second. For a small x it rounds to 1.
        // The product hides the exponential, which would otherwise keep the logarithm.
        var rate = Functions.Exp(sign * Functions.Exp(20 * batch.Retain("x"))) * 1;
        batch.Observe("events", isLog ? PoissonLikelihood.FromLog(Functions.Log(rate)) : PoissonLikelihood.FromRate(rate),
            Response.Poisson([2]));
        var weights = batch.Update(smooth: false, cancellationToken: token).RawLogWeights();
        var seen = new int[3];
        for (var d = 0; d < source.Draws; d++)
        {
            var x = source["x"].ChainValues(0)[d, 0];
            if (x > 0.4)
            {
                seen[0]++;
                Assert.Equal(double.NegativeInfinity, weights[0, d]);
            }
            else if (x < -2.2)
            {
                seen[1]++;
                Assert.Equal(-1 - Math.Log(2), weights[0, d], 1e-14);
            }
            else if (Math.Abs(x) < 0.3)
            {
                // The logarithm of the rate is at most 404, so its rounding changes the rate by less than one part in 1e12.
                seen[2]++;
                var log = sign * Math.Exp(20 * x);
                var expected = (2 * log) - Math.Exp(log) - Math.Log(2);
                Assert.Equal(expected, weights[0, d], 1e-11 * Math.Max(1, Math.Abs(expected)));
            }
        }

        Assert.All(seen, count => Assert.True(count > 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUpdateKeepsTheDrawsWithARateOfZeroIfThereAreNoEvents(bool isLog)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var source = model.SamplePrior(200, 3, token);
        var batch = source.BeginUpdate();
        // This is 1 for a small x and rounds to 0 for a large one, where the logarithm is minus infinity.
        var rate = Functions.Exp(-Functions.Exp(20 * batch.Retain("x"))) * 1;
        batch.Observe("events", isLog ? PoissonLikelihood.FromLog(Functions.Log(rate)) : PoissonLikelihood.FromRate(rate),
            Response.Poisson([0]));
        var weights = batch.Update(smooth: false, cancellationToken: token).RawLogWeights();
        for (var d = 0; d < source.Draws; d++)
        {
            Assert.Equal(-Math.Exp(-Math.Exp(20 * source["x"].ChainValues(0)[d, 0])), weights[0, d], 1e-12);
        }

        Assert.Contains(source["x"].Draws(), x => x > 0.4);
    }

    [Fact]
    public void AnUpdateOrPredictionRefusesANegativeRate()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Outcome("future", PoissonLikelihood.FromRate(x), 1);
        var draws = model.SamplePrior(50, 3, token);
        var error = Assert.Throws<ArithmeticException>(() => model.Predict(draws, token));
        Assert.Contains("Invalid rate for 'future'", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArithmeticException>(() => model.Simulate(draws, 4, token));
        var batch = draws.BeginUpdate();
        batch.Observe("more", PoissonLikelihood.FromRate(batch.Retain("x")), Response.Poisson([0]));
        Assert.Throws<ArithmeticException>(() => batch.Update(cancellationToken: token));
    }

    // The rate rounds to 0 at −800, where only the logarithm still tells the counts apart.
    [Theory]
    [InlineData(-800)]
    [InlineData(-1.3)]
    [InlineData(4)]
    public void AnExponentialUsesItsLogarithm(double x)
    {
        var counts = Response.Poisson([2, 0, 1]);
        double[] point = [x, x + 0.5];
        var expected = Evaluate(Build(u => PoissonLikelihood.FromLog(Functions.Gather(u, [1, 0, 0]))), point);
        Assert.True(double.IsFinite(expected[0]));
        Check(u => Functions.Exp(Functions.Gather(u, [1, 0, 0])));
        Check(u => Functions.Gather(Functions.Exp(u), [1, 0, 0]));

        void Check(Func<Expr, Expr> rate)
        {
            var actual = Evaluate(Build(u => PoissonLikelihood.FromRate(rate(u))), point);
            for (var i = 0; i < expected.Length; i++)
            {
                // Two rows share an element, and the order of a lookup changes the order of their sum.
                Assert.Equal(expected[i], actual[i], 1e-14 * Math.Max(1, Math.Abs(expected[i])));
            }
        }

        Model Build(Func<Expr, PoissonLikelihood> create)
        {
            var model = new Model();
            model.Observe("events", create(model.FreeParameter("log", new Dimension("site", 2))), counts);
            return model;
        }
    }

    // At 40 the complement of the inverse logit rounds to 0, and at 35 it has lost most of its digits.
    [Theory]
    [InlineData(40)]
    [InlineData(35)]
    [InlineData(-0.7)]
    public void AProbabilityUsesItsLogOdds(double x)
    {
        // The logarithm of the rate is −ln(1 + exp(x)), and its derivative is −1 / (1 + exp(−x)).
        var log = x > 0 ? -x - double.LogP1(Math.Exp(-x)) : -double.LogP1(Math.Exp(x));
        double[] expected = [log - Math.Exp(log), (Math.Exp(log) - 1) / (1 + Math.Exp(-x))];
        Check(u => 1 - Functions.Logistic(u), x);
        Check(u => Functions.Logistic(-u), x);
        Check(u => Functions.Gather(1 - Functions.Logistic(u), [0]), x);

        void Check(Func<Expr, Expr> rate, double at)
        {
            var model = new Model();
            model.Observe("events", PoissonLikelihood.FromRate(rate(model.FreeParameter("x"))), Response.Poisson([1]));
            var actual = Evaluate(model, [at]);
            Assert.Equal(expected[0], actual[0], 1e-14 * Math.Max(1, Math.Abs(expected[0])));
            Assert.Equal(expected[1], actual[1], 1e-14);
        }
    }

    [Fact]
    public void ALookupIgnoresTheRowsItLeavesOut()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var log = model.Parameter("log", new Normal(Expr.Constant([0, 800]), 1e-3), new Dimension("site", 2));
        var rate = Functions.Gather(Functions.Exp(log), [0]);
        model.Observe("events", PoissonLikelihood.FromRate(rate), Response.Poisson([1]));
        model.Outcome("next", PoissonLikelihood.FromRate(rate), 1);
        Assert.True(double.IsFinite(Evaluate(model, [0, 800])[0]));
        var draws = model.SamplePrior(20, 5, token);
        Assert.Equal(draws["log"].Draws(0).Select(Math.Exp), model.Predict(draws, token)["next"].Draws(0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void AnUpdateDropsTheDrawsWhoseLogarithmOverflows(int count)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var source = model.SamplePrior(1000, 3, token);
        var batch = source.BeginUpdate();
        // The logarithm is about 0 for a negative x and 1e308 for a positive one. Twice that overflows, like the rate.
        var log = 1e308 * Functions.Logistic(1000 * batch.Retain("x"));
        batch.Observe("events", PoissonLikelihood.FromLog(log), Response.Poisson([count]));
        var weights = batch.Update(smooth: false, cancellationToken: token).RawLogWeights();
        var seen = new int[2];
        for (var d = 0; d < source.Draws; d++)
        {
            var x = source["x"].ChainValues(0)[d, 0];
            if (x > 0)
            {
                seen[0]++;
                Assert.Equal(double.NegativeInfinity, weights[0, d]);
            }
            else if (x < -0.72)
            {
                seen[1]++;
                Assert.Equal(-1 - Math.Log(Math.Max(1, count)), weights[0, d], 1e-3);
            }
        }

        Assert.All(seen, n => Assert.True(n > 0));
    }

    [Theory]
    [InlineData("HalfNormal")]
    [InlineData("LogNormal")]
    public void APositiveParameterKeepsItsLogarithmWhereItRoundsToZero(string prior)
    {
        var expected = Evaluate(Build(rate => PoissonLikelihood.FromLog(Functions.Log(rate))), [-800]);
        Assert.True(double.IsFinite(expected[0]));
        Assert.Equal(expected, Evaluate(Build(PoissonLikelihood.FromRate), [-800]));

        Model Build(Func<Expr, PoissonLikelihood> create)
        {
            var model = new Model();
            var rate = model.Parameter("rate", prior == "HalfNormal" ? new HalfNormal(1) : new LogNormal(0, 1));
            model.Observe("events", create(rate), Response.Poisson([2]));
            return model;
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFitAndLeaveOneOutAgreeWithTheExactPosterior()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var rate = model.Parameter("rate", new LogNormal(1, 0.5));
        model.Observe("events", PoissonLikelihood.FromRate(rate * Expr.Constant(s_hours)), Response.Poisson(s_events));
        var fit = model.Sample(new NutsOptions(347) { Chains = 4, Warmup = 500, Draws = 4000 }, cancellationToken: token);

        // The posterior standard deviation is 0.4, so 4000 effective draws give five standard errors of 0.032.
        var (mass, mean) = Integrate(leftOut: -1);
        Assert.InRange(Math.Abs(fit["rate"].Summary().Mean - mean), 0, 0.035);
        var likelihood = model.LogLikelihood(fit, "events", token);
        Assert.Equal("Poisson", likelihood.Distribution);
        Assert.Equal(LikelihoodKind.Probability, likelihood.Kind);
        var loo = likelihood.Loo(token);
        Assert.Equal(0, loo.WarningCount);
        for (var i = 0; i < s_events.Length; i++)
        {
            // The probability of row i given the others is a ratio of two marginal likelihoods.
            var expected = Math.Log(mass / Integrate(i).Mass);
            Assert.InRange(Math.Abs(loo.Pointwise[i].Elpd - expected), 0, 0.03);
        }

        // A sum over the logarithm of the rate, where the prior is normal. It spans 12 prior standard deviations.
        static (double Mass, double Mean) Integrate(int leftOut)
        {
            const int steps = 20_000;
            double mass = 0, total = 0;
            for (var j = 0; j < steps; j++)
            {
                var log = 1 + (6 * (((j + 0.5) / steps) - 0.5) * 2 * 0.5);
                var terms = -2 * (log - 1) * (log - 1);
                for (var i = 0; i < s_events.Length; i++)
                {
                    terms += i == leftOut ? 0 : LogProbability(s_events[i], Math.Exp(log) * s_hours[i]);
                }

                mass += Math.Exp(terms);
                total += Math.Exp(terms + log);
            }

            return (mass, total / mass);
        }
    }

    [Fact]
    public void AnUpdateWeightsDrawsByTheNewCountsAndPredictsMore()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("rate", new LogNormal(0, 0.5));
        var source = model.SamplePrior(500, 3, token);
        var batch = source.BeginUpdate();
        var rate = batch.Retain("rate");
        batch.Observe("sum", PoissonLikelihood.FromRate(rate + 0.5), Response.Poisson([4, 0]));
        batch.Observe("log", PoissonLikelihood.FromLog(Functions.Log(rate) + 0.5), Response.Poisson([2]));
        batch.Outcome("future", PoissonLikelihood.FromRate(rate * Expr.Constant([3, 0.5])), 2);
        batch.Outcome("common", PoissonLikelihood.FromRate(rate), 3);
        var updated = batch.Update(smooth: false, cancellationToken: token);
        var weights = source["rate"].Draws().Select(x => Math.Exp(LogProbability(4, x + 0.5)
            + LogProbability(0, x + 0.5) + LogProbability(2, x * Math.Exp(0.5)))).ToArray();
        var expected = source["rate"].Draws().Zip(weights, (x, w) => x * w).Sum() / weights.Sum();
        Assert.Equal(expected, updated["rate"].Summary().Mean, 11);
        var means = batch.Predict(updated, token);
        Assert.Equal(3 * source["rate"].Draws()[9], means["future"].Draws(0)[9], 12);
        Assert.Equal(0.5 * source["rate"].Draws()[9], means["future"].Draws(1)[9], 12);
        Assert.Equal(source["rate"].Draws()[9], means["common"].Draws(2)[9], 12);
        Assert.All(batch.Simulate(updated, 4, token)["future"].Draws(0), k => Assert.True(k >= 0 && k == Math.Floor(k)));
    }

    [Theory]
    [InlineData(0.4)]
    [InlineData(6)]
    [InlineData(35)]
    public void SimulatedCountsHaveTheExpectedMeanAndVariance(double rate)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        model.Outcome("rate", PoissonLikelihood.FromRate(rate), 1);
        model.Outcome("log", PoissonLikelihood.FromLog(Math.Log(rate)), 1);
        model.Outcome("none", PoissonLikelihood.FromRate(0), 2);
        var draws = model.SamplePrior(50_000, 41, token);
        var means = model.Predict(draws, token);
        var counts = model.Simulate(draws, 42, token);
        foreach (var name in new[] { "rate", "log" })
        {
            Assert.Equal(rate, means[name].Draws()[0], 12);
            var values = counts[name].Draws();
            Assert.All(values, k => Assert.True(k >= 0 && k == Math.Floor(k)));
            PositiveAndUnitPriorTests.CheckMoments(values, rate, rate, rate * (1 + (3 * rate)));
        }

        Assert.All(counts["none"].Draws(1), k => Assert.Equal(0, k));
    }

    [Fact]
    public void ARateAboveTheLargestCountHasAMeanButNoSimulation()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        model.Outcome("many", PoissonLikelihood.FromRate(3e9), 1);
        var draws = model.SamplePrior(1, 1, token);
        Assert.Equal([3e9], model.Predict(draws, token)["many"].Draws());
        var error = Assert.Throws<OverflowException>(() => model.Simulate(draws, 2, token));
        Assert.Contains("Poisson mean too large for 'many'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedDeclarationLeavesTheModelUnchanged()
    {
        var model = new Model();
        var x = model.Parameter("x", new HalfNormal(1));
        var counts = Response.Poisson([1, 2]);
        var before = Evaluate(model, [0.2]);
        Assert.Throws<ArgumentNullException>("log", () => PoissonLikelihood.FromLog(null!));
        Assert.Throws<ArgumentNullException>("rate", () => PoissonLikelihood.FromRate(null!));
        Assert.Throws<ArgumentOutOfRangeException>("rate", () => PoissonLikelihood.FromRate(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>("rate", () => PoissonLikelihood.FromRate(Expr.Constant([0.5, -5e-324])));
        var valid = PoissonLikelihood.FromRate(x);
        var foreign = PoissonLikelihood.FromRate(new Model().Parameter("x", new HalfNormal(1)));
        var three = PoissonLikelihood.FromLog(x + Expr.Constant([1, 2, 3]));
        var missing = Response.Poisson<double>([1, double.NaN]);
        Assert.Throws<ArgumentNullException>("likelihood", () => model.Observe("events", (PoissonLikelihood)null!, counts));
        Assert.Throws<ArgumentNullException>("counts", () => model.Observe("events", valid, null!));
        Assert.Throws<ArgumentNullException>("distribution", () => model.Outcome("events", (PoissonLikelihood)null!, 1));
        Assert.Throws<ArgumentException>("likelihood", () => model.Observe("events", foreign, counts));
        Assert.Throws<ArgumentException>("likelihood", () => model.Observe("events", three, counts));
        var error = Assert.Throws<ArgumentException>("counts", () => model.Observe("events", valid, missing));
        Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("events", foreign, 1));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("events", three, 2));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => model.Outcome("events", valid, 0));
        Assert.Equal(before, Evaluate(model, [0.2]));
        model.Scope("study").Observe("events", valid, counts);
        model.Observe("events", valid, counts);
    }

    private static double[] Evaluate(Model model, double[] point)
    {
        var gradient = new double[point.Length];
        return [model.Compile().Evaluate(point, gradient), .. gradient];
    }

    private static double LogProbability(int count, double rate) =>
        (count * Math.Log(rate)) - rate - Enumerable.Range(1, count).Sum(j => Math.Log(j));
}
