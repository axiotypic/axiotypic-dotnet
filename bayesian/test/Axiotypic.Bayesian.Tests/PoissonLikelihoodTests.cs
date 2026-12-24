// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Bayesian;

public sealed class PoissonLikelihoodTests
{
    private static readonly int[] s_events = [3, 5, 0, 2, 6, 4];
    private static readonly double[] s_hours = [1, 2, 0.5, 1, 1.5, 2];

    [Fact]
    public void APoissonRegressionMatchesTheOneFromASpecification()
    {
        var token = TestContext.Current.CancellationToken;
        // The regression starts from a formula, whose name `Poisson` must work beside the name of the likelihood.
        var x = Series.Create([-1, 0.5, 2], name: "x");
        var hours = Offset.LogExposure([1d, 2, 0.5]);
        var spec = Poisson(Series.Create([2, 0, 7], name: "events")).On(Intercept + x, offset: hours);
        var counts = (PoissonResponse)spec.Response;
        double[] point = [-0.4, 1.3];
        var regression = Build((model, beta) => model.Observe("events", spec, beta));
        var log = Build((model, beta) => model.Observe("events", PoissonLikelihood.FromLogRate(Predictor(beta)), counts));
        var mean = Build((model, beta) => model.Observe("events", PoissonLikelihood.FromRate(spec.PredictMean(beta)), counts));
        // The product hides the exponential, so this uses the formula for a rate.
        var rate = Build((model, beta) =>
            model.Observe("events", PoissonLikelihood.FromRate(spec.PredictMean(beta) * 1), counts));
        var expected = Evaluate(regression, point);
        Assert.Equal(expected, Evaluate(log, point));
        Assert.Equal(expected, Evaluate(mean, point));

        // Three terms with sizes below 30 and a few rounding errors each give less than 1e-13.
        var actual = Evaluate(rate, point);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 1e-12);
        }

        var options = new NutsOptions(23) { Chains = 2, Warmup = 200, Draws = 200 };
        var fit = regression.Sample(options, cancellationToken: token);
        var other = log.Sample(options, cancellationToken: token);
        Assert.Equal(fit["beta"].Draws(0), other["beta"].Draws(0));
        Assert.Equal(fit["beta"].Draws(1), other["beta"].Draws(1));
        var (means, others) = (regression.Predict(fit, token)["events"], log.Predict(other, token)["events"]);
        var simulated = regression.Simulate(fit, 5, token)["events"];
        var again = log.Simulate(other, 5, token)["events"];
        for (var i = 0; i < counts.Count; i++)
        {
            Assert.Equal(means.Draws(i), others.Draws(i));
            Assert.Equal(simulated.Draws(i), again.Draws(i));
        }

        var reference = regression.LogLikelihood(fit, "events", token);
        var candidate = log.LogLikelihood(other, "events", token);
        Assert.Equal(reference.Distribution, candidate.Distribution);
        Assert.Equal(reference.Kind, candidate.Kind);
        var (loo, second) = (reference.Loo(token), candidate.Loo(token));
        Assert.Equal(loo.Pointwise, second.Pointwise);
        Assert.Equal(0, ModelComparison.Compare(loo, second).ElpdDifference);

        Expr Predictor(CoefficientExpr beta) => Functions.Dot(spec.Design, beta) + Expr.Constant(hours.Values);

        Model Build(Action<Model, CoefficientExpr> observe)
        {
            var model = new Model();
            observe(model, model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1)));
            return model;
        }
    }

    [Theory]
    [InlineData(0.4, -1.1)]
    [InlineData(-2.5, 1.8)]
    [InlineData(2, 0.2)]
    public void ABackgroundPlusASignalHasTheRightDensityAndGradient(double first, double second)
    {
        var counts = Response.Poisson([0, 6, 9]);
        double[] x = [0, 1, 2.5];
        double[] hours = [1, 0.5, 4];
        var model = new Model();
        var background = Functions.Exp(model.Parameter("background"));
        var slope = Functions.Exp(model.Parameter("slope"));
        var rate = background + (slope * Expr.Constant(x));
        model.Observe("common", PoissonLikelihood.FromRate(background + slope), counts);
        model.Observe("rows", PoissonLikelihood.FromRate(rate), counts);
        model.Observe("exposure", PoissonLikelihood.FromRate(rate * Expr.Constant(hours)), counts);
        model.Observe("log", PoissonLikelihood.FromLogRate(
            Functions.Log(rate) + Functions.Log(Expr.Constant(hours))), counts);

        double[] point = [first, second];
        var (b, s) = (Math.Exp(first), Math.Exp(second));
        var expected = 0.0;
        for (var i = 0; i < counts.Count; i++)
        {
            var r = b + (s * x[i]);
            foreach (var value in new[] { b + s, r, r * hours[i], r * hours[i] })
            {
                expected += LogProbability(counts.Counts[i], value);
            }
        }

        // The terms add up to less than 500, so a few rounding errors in each give about 1e-13.
        Assert.Equal(expected, model.Compile().Evaluate(point, new double[2]), 1e-11);
        GraphTests.CheckGradient(model.Compile(), point);
    }

    [Fact]
    public void TheGradientFollowsTheUseOfEachLogProbability()
    {
        // An observation adds up the log probabilities. Another calculation can give each one its own weight.
        var model = new Model();
        var rate = Functions.Exp(model.Parameter("a")) + 1;
        var logRate = Math.Log(20_000) + (0.01 * model.Parameter("b"));
        var weights = Expr.Constant([0.5, -2, 3]);
        model.AddLogDensity(Functions.Sum(weights * PoissonLikelihood.FromRate(rate).LogTerms(Response.Poisson([0, 2, 5]))));
        model.AddLogDensity(Functions.Sum(
            weights * PoissonLikelihood.FromLogRate(logRate).LogTerms(Response.Poisson([20_000, 19_950, 20_100]))));
        GraphTests.CheckGradient(model.Compile(), [0.3, -0.4]);
    }

    [Theory]
    [InlineData(0, 0, 0, -1)]
    [InlineData(0, 5e-324, -5e-324, -1)]
    [InlineData(2, 0, double.NegativeInfinity, double.NaN)]
    [InlineData(0, -5e-324, double.NegativeInfinity, double.NaN)]
    [InlineData(2, -0.5, double.NegativeInfinity, double.NaN)]
    [InlineData(0, double.PositiveInfinity, double.NegativeInfinity, double.NaN)]
    [InlineData(2, double.NaN, double.NegativeInfinity, double.NaN)]
    // The derivative is 1e310, which no double can hold.
    [InlineData(1, 1e-310, double.NegativeInfinity, double.NaN)]
    public void ARateAtALimitIsPossibleOnlyIfTheCountAllowsIt(int count, double rate, double density, double derivative)
    {
        var model = new Model();
        model.Observe("events", PoissonLikelihood.FromRate(model.Parameter("rate")), Response.Poisson([count]));
        Assert.Equal([density, derivative], Evaluate(model, [rate]));
        if (rate == 0)
        {
            // A negative zero is not a negative rate.
            Assert.Equal([density, derivative], Evaluate(model, [-rate]));
        }
    }

    [Theory]
    [InlineData(0, 709.79)]
    [InlineData(20_000, 709.79)]
    [InlineData(3, 709.79)]
    [InlineData(3, double.NaN)]
    [InlineData(3, double.NegativeInfinity)]
    [InlineData(20_000, double.PositiveInfinity)]
    public void AFitRejectsALogRateWithoutAFiniteRate(int count, double logRate)
    {
        var model = new Model();
        model.Observe("events", PoissonLikelihood.FromLogRate(model.Parameter("x")), Response.Poisson([count]));
        Assert.Equal([double.NegativeInfinity, double.NaN], Evaluate(model, [logRate]));
    }

    [Theory]
    [InlineData(3, -800)]
    [InlineData(20_000, -800)]
    [InlineData(3, 1.1)]
    [InlineData(3, 705)]
    public void AnExponentialUsesItsLogarithm(int count, double x)
    {
        // A double rounds e^-800 to 0, where a positive count would be impossible.
        var counts = Response.Poisson([count, count]);
        var expected = Evaluate(Build(PoissonLikelihood.FromLogRate), [x]);
        Assert.True(double.IsFinite(expected[0]) && double.IsFinite(expected[1]));
        Assert.Equal(expected, Evaluate(Build(value => PoissonLikelihood.FromRate(Functions.Exp(value))), [x]));
        // One row and two rows can round differently in the last digit, so compare lookups with each other.
        Assert.Equal(Evaluate(Build(value => PoissonLikelihood.FromLogRate(Functions.Gather(value, [0, 0]))), [x]),
            Evaluate(Build(value => PoissonLikelihood.FromRate(Functions.Gather(Functions.Exp(value), [0, 0]))), [x]));

        Model Build(Func<Expr, PoissonLikelihood> create)
        {
            var model = new Model();
            model.Observe("events", create(model.Parameter("x")), counts);
            return model;
        }
    }

    [Theory]
    [InlineData(10_000)]
    [InlineData(10_001)]
    [InlineData(int.MaxValue)]
    public void ARegressionKeepsItsFormulaForLargeCounts(int count)
    {
        // The two formulas agree up to the rounding of the regression, which is about y ln y times 2⁻⁵³ in each of a few
        // steps. They give the same bits while every count is at most 10,000.
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var counts = Response.Poisson([3, count]);
        double[] point = [Math.Log(count) + (0.3 / Math.Sqrt(count))];
        var regression = Build((model, beta) => model.Observe("events", new RegressionSpec(design, counts, Link.Log), beta));
        var likelihood = Build((model, beta) => model.Observe("events",
            PoissonLikelihood.FromLogRate(Functions.Dot(design, beta)), counts));
        // The product hides the exponential, so this uses the other formula on both sides of the limit.
        var rate = Build((model, beta) => model.Observe("events",
            PoissonLikelihood.FromRate(Functions.Exp(Functions.Dot(design, beta)) * 1), counts));
        var (expected, actual) = (Evaluate(regression, point), Evaluate(likelihood, point));
        var other = Evaluate(rate, point);
        Assert.Equal(expected[0], other[0], count * Math.Log(count) * 1e-15);
        Assert.Equal(expected[1], other[1], count * 1e-14);
        Assert.Equal(count <= 10_000, expected[0].Equals(actual[0]));
        Assert.Equal(expected[0], actual[0], count * Math.Log(count) * 1e-15);
        Assert.Equal(expected[1], actual[1], count * 1e-15);

        Model Build(Action<Model, CoefficientExpr> observe)
        {
            var model = new Model();
            observe(model, model.Coefficients("beta", design.Schema, new Normal(0, 1)));
            return model;
        }
    }

    [Fact]
    public void AllTheWaysToGiveTheTimeOfEachRowAgree()
    {
        var counts = Response.Poisson(s_events);
        var expected = Math.Log(1.3);
        var sum = 0.0;
        for (var i = 0; i < s_events.Length; i++)
        {
            sum += LogProbability(s_events[i], 1.3 * s_hours[i]);
        }

        foreach (var create in new Func<Expr, PoissonLikelihood>[]
        {
            x => PoissonLikelihood.FromRate(Functions.Exp(x) * Expr.Constant(s_hours)),
            x => PoissonLikelihood.FromLogRate(x + Functions.Log(Expr.Constant(s_hours))),
            x => PoissonLikelihood.FromLogRate(x + Expr.Constant(Offset.LogExposure(s_hours).Values)),
        })
        {
            var model = new Model();
            model.Observe("events", create(model.Parameter("x")), counts);
            var actual = Evaluate(model, [expected]);
            Assert.Equal(sum, actual[0], 1e-12);
            Assert.Equal(s_events.Sum() - (1.3 * s_hours.Sum()), actual[1], 1e-12);
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(0)]
    [InlineData(1)]
    public void AFitLeavesOutThePositionsWithoutARate(int count)
    {
        // Much of the prior gives a negative rate. With a count of 0 the density jumps to zero at a rate of 0.
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var rate = model.Parameter("rate", new Normal(0.5, 1));
        model.Observe("events", PoissonLikelihood.FromRate(rate), Response.Poisson([count]));
        var fit = model.Sample(new NutsOptions(71) { Chains = 4, Warmup = 500, Draws = 4000 }, cancellationToken: token);
        var expected = Integrate(r => r * Weight(r)) / Integrate(Weight);

        // The standard deviation is below 0.8, so 1000 effective draws give five standard errors of 0.13.
        Assert.All(fit["rate"].Draws(), r => Assert.True(r >= 0));
        Assert.InRange(Math.Abs(fit["rate"].Summary().Mean - expected), 0, 0.13);

        double Weight(double r) => Math.Exp((-0.5 * (r - 0.5) * (r - 0.5)) - r) * Math.Pow(r, count);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFitAndLeaveOneOutAgreeWithTheExactPosterior()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var rate = model.Parameter("rate", new HalfNormal(5));
        model.Observe("events", PoissonLikelihood.FromRate(0.5 + (rate * Expr.Constant(s_hours))), Response.Poisson(s_events));
        var fit = model.Sample(new NutsOptions(347) { Chains = 4, Warmup = 500, Draws = 4000 }, cancellationToken: token);

        // The posterior standard deviation is about 0.6, so 4000 effective draws give five standard errors of 0.05.
        var mass = Integrate(r => Posterior(r, -1));
        Assert.InRange(Math.Abs(fit["rate"].Summary().Mean - (Integrate(r => r * Posterior(r, -1)) / mass)), 0, 0.05);
        var likelihood = model.LogLikelihood(fit, "events", token);
        Assert.Equal("Poisson", likelihood.Distribution);
        Assert.Equal(LikelihoodKind.Probability, likelihood.Kind);
        var loo = likelihood.Loo(token);
        Assert.Equal(0, loo.WarningCount);
        for (var i = 0; i < s_events.Length; i++)
        {
            var row = i;
            var expected = Math.Log(mass / Integrate(r => Posterior(r, row)));
            Assert.InRange(Math.Abs(loo.Pointwise[i].Elpd - expected), 0, 0.05);
        }

        double Posterior(double r, int omitted)
        {
            var sum = -r * r / 50;
            for (var i = 0; i < s_events.Length; i++)
            {
                sum += i == omitted ? 0 : LogProbability(s_events[i], 0.5 + (r * s_hours[i]));
            }

            return Math.Exp(sum);
        }
    }

    [Fact]
    public void AnUpdateDropsTheDrawsThatCannotGiveTheCount()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var source = model.SamplePrior(1000, 3, token);
        var none = Weights(0);
        var some = Weights(2);
        var seen = new int[3];
        for (var d = 0; d < source.Draws; d++)
        {
            // The rate rounds to 0 for a large x, and overflows for a small one.
            var x = source["x"].ChainValues(0)[d, 0];
            if (x > 0.4)
            {
                seen[0]++;
                Assert.Equal(0, none[0, d]);
                Assert.Equal(double.NegativeInfinity, some[0, d]);
            }
            else if (x < -0.4)
            {
                seen[1]++;
                Assert.Equal(double.NegativeInfinity, none[0, d]);
                Assert.Equal(double.NegativeInfinity, some[0, d]);
            }
            else if (Math.Abs(x) < 0.1)
            {
                seen[2]++;
                var rate = Math.Exp(-2000 * x);
                Assert.Equal(-rate, none[0, d], rate * 1e-12);
            }
        }

        Assert.All(seen, count => Assert.True(count > 0));

        ReadOnlyTensorSpan<double> Weights(int count)
        {
            var batch = source.BeginUpdate();
            // The product hides the exponential, which would otherwise keep the logarithm.
            var rate = Functions.Exp(-2000 * batch.Retain("x")) * 1;
            batch.Observe("events", PoissonLikelihood.FromRate(rate), Response.Poisson([count]));
            return batch.Update(smooth: false, cancellationToken: token).RawLogWeights();
        }
    }

    [Fact]
    public void AnUpdateOrPredictionRefusesAValueThatIsNotARate()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Outcome("future", PoissonLikelihood.FromRate(x), 1);
        var draws = model.SamplePrior(50, 3, token);
        Refuses("rate", () => model.Predict(draws, token));
        Refuses("rate", () => model.Simulate(draws, 4, token));
        foreach (var count in new[] { 0, 3 })
        {
            var batch = draws.BeginUpdate();
            batch.Observe("more", PoissonLikelihood.FromRate(batch.Retain("x")), Response.Poisson([count]));
            Assert.Throws<ArithmeticException>(() => batch.Update(cancellationToken: token));
        }

        // Neither an infinite rate nor one that is not a number has a mean.
        foreach (var (left, right) in new[] { (800.0, 0.0), (800.0, 800.0) })
        {
            var other = new Model();
            other.Parameter("x", new Normal(0, 1));
            other.Outcome("future", PoissonLikelihood.FromRate(Functions.Exp(left) - (right * Functions.Exp(right))), 1);
            Refuses("", () => other.Predict(other.SamplePrior(1, 1, token), token));
            Refuses("", () => other.Simulate(other.SamplePrior(1, 1, token), 2, token));
        }

        void Refuses(string what, Action action)
        {
            var error = Assert.Throws<ArithmeticException>(action);
            Assert.Contains("'future'", error.Message, StringComparison.Ordinal);
            Assert.Contains(what, error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(20_000)]
    public void ALogRateThatOverflowsHasNoWeightAndNoPrediction(int count)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var source = model.SamplePrior(40, 3, token);
        var batch = source.BeginUpdate();
        var logRate = 1000 * batch.Retain("x");
        batch.Observe("events", PoissonLikelihood.FromLogRate(logRate), Response.Poisson([count]));
        var weights = batch.Update(smooth: false, cancellationToken: token).RawLogWeights();
        var seen = 0;
        for (var d = 0; d < source.Draws; d++)
        {
            var overflows = 1000 * source["x"].ChainValues(0)[d, 0] > 709.79;
            seen += overflows ? 1 : 0;
            Assert.Equal(overflows, double.IsNegativeInfinity(weights[0, d]));
        }

        Assert.InRange(seen, 1, source.Draws - 1);
        model.Outcome("future", PoissonLikelihood.FromLogRate(709.79), 1);
        Assert.Throws<ArithmeticException>(() => model.Predict(source, token));
        Assert.Throws<ArithmeticException>(() => model.Simulate(source, 4, token));
    }

    [Fact]
    public void PredictionsAcceptEveryRateThatACountCanHave()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Outcome("zero", PoissonLikelihood.FromRate(0), 2);
        model.Outcome("tiny", PoissonLikelihood.FromLogRate(-800), 1);
        var draws = model.SamplePrior(20, 3, token);
        Assert.All(model.Predict(draws, token)["zero"].Draws(1), mean => Assert.Equal(0, mean));
        Assert.All(model.Predict(draws, token)["tiny"].Draws(), mean => Assert.Equal(0, mean));
        Assert.All(model.Simulate(draws, 4, token)["zero"].Draws(1), count => Assert.Equal(0, count));
        Assert.All(model.Simulate(draws, 4, token)["tiny"].Draws(), count => Assert.Equal(0, count));

        // A mean can exceed the largest count, but no simulated count can.
        model.Outcome("large", PoissonLikelihood.FromLogRate(700), 1);
        Assert.Equal(Math.Exp(700), model.Predict(draws, token)["large"].Draws()[0], 1e291);
        Assert.Throws<OverflowException>(() => model.Simulate(draws, 4, token));
    }

    [Fact]
    public void AScopeDeclaresTheSameCountsAndPredictions()
    {
        var token = TestContext.Current.CancellationToken;
        var direct = new Model();
        var scoped = new Model();
        var scope = scoped.Scope("site");
        var rates = Expr.Constant([1, 2.5]);
        var counts = Response.Poisson([4, 0]);
        var first = PoissonLikelihood.FromRate(direct.Parameter("site.rate", new LogNormal(1, 0.5)) * rates);
        direct.Observe("site.events", first, counts);
        direct.Outcome("site.next", first, 2);
        var second = PoissonLikelihood.FromRate(scope.Parameter("rate", new LogNormal(1, 0.5)) * rates);
        scope.Observe("events", second, counts);
        scope.Outcome("next", second, 2);
        Assert.Equal(Evaluate(direct, [0.7]), Evaluate(scoped, [0.7]));
        var expected = direct.Simulate(direct.SamplePrior(20, 3, token), 4, token);
        var actual = scoped.Simulate(scoped.SamplePrior(20, 3, token), 4, token);
        Assert.Equal(expected["site.events"].Draws(1), actual["site.events"].Draws(1));
        Assert.Equal(expected["site.next"].Draws(1), actual["site.next"].Draws(1));
    }

    [Fact]
    public void AnUpdateWeightsDrawsByTheNewCountsAndPredictsMore()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("rate", new LogNormal(1, 0.5));
        var source = model.SamplePrior(500, 3, token);
        var batch = source.BeginUpdate();
        var rate = batch.Retain("rate");
        batch.Observe("sum", PoissonLikelihood.FromRate(rate + 0.5), Response.Poisson([4, 0]));
        batch.Observe("log", PoissonLikelihood.FromLogRate(0.3 * rate), Response.Poisson([7]));
        batch.Outcome("future", PoissonLikelihood.FromRate(rate * Expr.Constant([1, 20])), 2);
        var updated = batch.Update(smooth: false, cancellationToken: token);
        var weights = source["rate"].Draws().Select(r => Math.Exp(LogProbability(4, r + 0.5) + LogProbability(0, r + 0.5)
            + LogProbability(7, Math.Exp(0.3 * r)))).ToArray();
        var expected = source["rate"].Draws().Zip(weights, (r, w) => r * w).Sum() / weights.Sum();
        Assert.Equal(expected, updated["rate"].Summary().Mean, 11);
        var means = batch.Predict(updated, token)["future"];
        Assert.Equal(source["rate"].Draws()[9], means.Draws(0)[9], 12);
        Assert.Equal(20 * source["rate"].Draws()[9], means.Draws(1)[9], 12);
        Assert.All(batch.Simulate(updated, 4, token)["future"].Draws(1), k => Assert.True(k >= 0 && k == Math.Floor(k)));
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(4)]
    [InlineData(60)]
    public void SimulatedCountsHaveTheExpectedMeanAndVariance(double rate)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        model.Outcome("rate", PoissonLikelihood.FromRate(rate), 1);
        model.Outcome("log", PoissonLikelihood.FromLogRate(Math.Log(rate)), 1);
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
    }

    [Fact]
    public void AFailedDeclarationLeavesTheModelUnchanged()
    {
        var model = new Model();
        var x = model.Parameter("x", new HalfNormal(1));
        var counts = Response.Poisson([1, 2]);
        var before = Evaluate(model, [0.2]);
        Assert.Throws<ArgumentNullException>("logRate", () => PoissonLikelihood.FromLogRate(null!));
        Assert.Throws<ArgumentNullException>("rate", () => PoissonLikelihood.FromRate(null!));
        Assert.Throws<ArgumentOutOfRangeException>("rate", () => PoissonLikelihood.FromRate(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>("rate", () => PoissonLikelihood.FromRate(Expr.Constant([0.5, -1])));
        var valid = PoissonLikelihood.FromRate(x);
        var foreign = PoissonLikelihood.FromRate(new Model().Parameter("x", new HalfNormal(1)));
        var three = PoissonLikelihood.FromLogRate(x + Expr.Constant([1, 2, 3]));
        var missing = Response.Poisson<double>([1, double.NaN]);
        Assert.Throws<ArgumentNullException>("likelihood", () => model.Observe("events", (PoissonLikelihood)null!, counts));
        Assert.Throws<ArgumentNullException>("counts", () => model.Observe("events", valid, null!));
        Assert.Throws<ArgumentNullException>("distribution", () => model.Outcome("events", (PoissonLikelihood)null!, 1));
        Assert.Throws<ArgumentException>("likelihood", () => model.Observe("events", foreign, counts));
        Assert.Throws<ArgumentException>("likelihood", () => model.Observe("events", three, counts));
        Assert.Throws<ArgumentException>("counts", () => model.Observe("events", valid, missing));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("events", foreign, 1));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("events", three, 2));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => model.Outcome("events", valid, 0));
        Assert.Equal(before, Evaluate(model, [0.2]));
        model.Scope("study").Observe("events", valid, counts);
        model.Observe("events", valid, counts);
        Assert.Throws<ArgumentException>("name", () => model.Outcome("events", valid, 1));
    }

    private static double[] Evaluate(Model model, double[] point)
    {
        var gradient = new double[point.Length];
        return [model.Compile().Evaluate(point, gradient), .. gradient];
    }

    // The midpoint rule over rates from 0 to 20, which hold nearly all of each posterior here.
    private static double Integrate(Func<double, double> function)
    {
        const int Steps = 100_000;
        const double Width = 20.0 / Steps;
        var sum = 0.0;
        for (var i = 0; i < Steps; i++)
        {
            sum += Width * function((i + 0.5) * Width);
        }

        return sum;
    }

    private static double LogProbability(int count, double rate) =>
        (count * Math.Log(rate)) - rate - Enumerable.Range(1, count).Sum(j => Math.Log(j));
}
