// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class CustomCountDistributionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static NutsOptions Short => new(37) { Chains = 1, Warmup = 80, Draws = 100 };

    // Writes the probability out, without the library's Poisson likelihood.
    private static CustomCountDistribution WrittenOut(Expr rate) =>
        new("My Poisson", [rate], (counts, p) =>
        {
            var k = counts.Counts.ToArray();
            double[] logFactorials = [.. k.Select(count => Enumerable.Range(1, count).Sum(i => Math.Log(i)))];
            return ((Expr.Constant<int>(k) * Log(p[0])) - p[0]) - logFactorials;
        }, (p, rng) => new PoissonDistribution(p[0]).Sample(rng), rate);

    private static CustomCountDistribution Reused(Expr rate, string name = "My Poisson") =>
        new(name, [rate], (counts, p) => new Poisson(p[0]).LogProbabilities(counts),
            (p, rng) => new PoissonDistribution(p[0]).Sample(rng), rate);

    private static CustomCountDistribution ZeroInflatedPoisson(Expr idle, Expr rate) =>
        new("Zero-inflated Poisson", [idle, rate],
            (counts, p) =>
            {
                double[] isZero = [.. counts.Counts.ToArray().Select(count => count == 0 ? 1.0 : 0.0)];
                var noWork = Log(p[0]) + Log(Expr.Constant(isZero));
                var work = Log(1 - p[0]) + new Poisson(p[1]).LogProbabilities(counts);
                return LogAddExp(noWork, work);
            },
            draw: (p, rng) => rng.NextDouble() < p[0] ? 0 : new PoissonDistribution(p[1]).Sample(rng),
            mean: (1 - idle) * rate);

    // Lists every draw of the first row, then those of the next.
    private static double[] AllDraws(VariableDraws rows) =>
        [.. Enumerable.Range(0, rows.Length).SelectMany(row => rows.Draws(row))];

    // The formula that calls Poisson builds the same graph, so nothing can differ. The other rounds in another order. A
    // rounding error of about 1e-15 per evaluation grows along a trajectory, so allow more for the draws than for the density.
    [Theory]
    [InlineData(true, 0, 0)]
    [InlineData(false, 1e-12, 1e-6)]
    public void ACopyOfPoissonHasTheSameTargetDrawsAndScores(bool reuse, double densityTolerance, double drawTolerance)
    {
        static Model Build(Func<Expr, CountDistribution> poisson)
        {
            var model = new Model();
            var rate = model.Parameter("rate", new Gamma(2, 1));
            var effect = model.Parameter("effect", new Normal(0, 1));
            model.Observe("common", poisson(rate), Response.Poisson([2, 0, 5]));
            model.Observe("rows", poisson(rate * Exp(effect * Expr.Constant([-1.0, 0, 1]))), Response.Poisson([1, 3, 0]));
            model.Outcome("next", poisson(rate), 2);
            return model;
        }

        var reference = Build(rate => new Poisson(rate));
        var model = Build(rate => reuse ? Reused(rate) : WrittenOut(rate));
        double[][] positions = [[0.3, -0.4], [-2, 1.5], [2.5, 0]];
        foreach (var position in positions)
        {
            AssertClose(Density.Evaluate(reference, position), Density.Evaluate(model, position), densityTolerance);
        }

        // Prior draws do not depend on the likelihood, so the simulated counts must be identical.
        var prior = model.SamplePrior(50, 35, Token);
        var other = reference.SamplePrior(50, 35, Token);
        Assert.Equal(other["rate"].Draws(), prior["rate"].Draws());
        var simulated = model.Simulate(prior, 36, Token);
        var expected = reference.Simulate(other, 36, Token);
        var means = model.PredictExpectedResponse(prior, Token);
        var expectedMeans = reference.PredictExpectedResponse(other, Token);
        foreach (var name in (string[])["common", "rows", "next"])
        {
            Assert.Equal(AllDraws(expected[name]), AllDraws(simulated[name]));
            Assert.Equal(AllDraws(expectedMeans[name]), AllDraws(means[name]));
        }

        var fit = model.Sample(Short, cancellationToken: Token);
        var baseline = reference.Sample(Short, cancellationToken: Token);
        AssertClose(baseline["rate"].Draws(), fit["rate"].Draws(), drawTolerance);
        AssertClose(baseline["effect"].Draws(), fit["effect"].Draws(), drawTolerance);
        var rows = model.LogLikelihood(fit, "rows", Token);
        var expectedRows = reference.LogLikelihood(baseline, "rows", Token);
        Assert.Equal("My Poisson", rows.Distribution);
        Assert.Equal(LikelihoodKind.Probability, rows.Kind);
        Assert.Equal(3, rows.Units.Count);
        AssertClose(Flatten(expectedRows), Flatten(rows), drawTolerance);
        var loo = rows.Loo(Token);
        Assert.Equal(expectedRows.Loo(Token).Elpd, loo.Elpd, drawTolerance);
        Assert.Equal(0, ModelComparison.Compare(expectedRows.Loo(Token), loo).ElpdDifference, drawTolerance);

        static double[] Flatten(PointwiseLogLikelihood terms)
        {
            var values = new double[terms.AsTensorSpan().FlattenedLength];
            terms.AsTensorSpan().FlattenTo(values);
            return values;
        }

        static void AssertClose(double[] expected, double[] actual, double tolerance)
        {
            Assert.Equal(expected.Length, actual.Length);
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], actual[i], tolerance);
            }
        }
    }

    [Theory]
    // With a chance of 1/4 that nobody works and a rate of 2, P(0) = 1/4 + 3/4 exp(-2) = 0.35150146242745953.
    // Its slopes are (1 - exp(-2)) / P(0) and -3/4 exp(-2) / P(0).
    [InlineData(0, -1.0455414072067595, 2.4599178358805006, -0.28876540577240614)]
    // P(3) = 3/4 exp(-2) 2³ / 3! = exp(-2). The slopes of its logarithm are -1 / (3/4) and 3/2 - 1.
    [InlineData(3, -2, -4.0 / 3, 0.5)]
    public void TheZeroInflatedExampleMatchesProbabilitiesCalculatedByHand(int count, double logProbability,
        double idleSlope, double rateSlope)
    {
        var model = new Model();
        var idle = model.FreeParameter("idle");
        var rate = model.FreeParameter("rate");
        model.Observe("y", ZeroInflatedPoisson(idle, rate), Response.Poisson([count]));
        var actual = Density.Evaluate(model, 0.25, 2);
        Assert.Equal(logProbability, actual[0], 1e-13);
        Assert.Equal(idleSlope, actual[1], 1e-13);
        Assert.Equal(rateSlope, actual[2], 1e-13);
    }

    [Fact]
    public void TheSimulatedShareOfZerosMatchesTheExactShare()
    {
        var model = new Model();
        var idle = model.Parameter("idle", new Beta(2, 6));
        var rate = model.Parameter("rate", new Exponential(1));
        model.Outcome("y", ZeroInflatedPoisson(idle, rate), 1);
        const int Draws = 20_000;
        var prior = model.SamplePrior(Draws, 41, Token);
        var counts = model.Simulate(prior, 42, Token)["y"].Draws();

        // The mean of the beta prior is 1/4. Averaged over the exponential prior, exp(-rate) is 1/2.
        const double Share = 0.25 + (0.75 * 0.5);
        // Each draw has its own parameters, so the zeros are independent. Five standard errors are 0.017. Without idle days
        // the share would be 0.5.
        var bound = 5 * Math.Sqrt(Share * (1 - Share) / Draws);
        Assert.Equal(Share, counts.Count(count => count == 0) / (double)Draws, bound);

        var idles = prior["idle"].Draws();
        var rates = prior["rate"].Draws();
        var means = model.PredictExpectedResponse(prior, Token)["y"].Draws();
        Assert.All(Enumerable.Range(0, Draws), i => Assert.Equal((1 - idles[i]) * rates[i], means[i]));
    }

    [Fact]
    public void AModelFitsTheZeroInflatedExampleAndSimulatesIt()
    {
        var model = new Model();
        var idle = model.Parameter("idle", new Beta(2, 6));
        var rate = model.Parameter("rate", new Exponential(1));
        int[] data = [0, 0, 1, 0, 2, 0, 3, 0, 1, 0];
        model.Observe("y", ZeroInflatedPoisson(idle, rate), Response.Poisson(data));
        var fit = model.Sample(Short, cancellationToken: Token);
        var simulated = AllDraws(model.Simulate(fit, 13, Token)["y"]);
        Assert.Equal(data.Length * fit.Draws, simulated.Length);
        Assert.All(simulated, count => Assert.True(count >= 0 && double.IsInteger(count)));

        // The same terms without a distribution give the same fit and score, but no simulation.
        var supplied = new Model();
        var p = supplied.Parameter("idle", new Beta(2, 6));
        var events = supplied.Parameter("rate", new Exponential(1));
        supplied.ObserveLogLikelihoods("y", ZeroInflatedPoisson(p, events).LogProbabilities(Response.Poisson(data)),
            LikelihoodKind.Probability, [.. data.Select(count => (double)count)]);
        var other = supplied.Sample(Short, cancellationToken: Token);
        Assert.Equal(other["rate"].Draws(), fit["rate"].Draws());
        Assert.Equal(supplied.LogLikelihood(other, "y", Token).Loo(Token).Elpd,
            model.LogLikelihood(fit, "y", Token).Loo(Token).Elpd);
        Assert.Throws<InvalidOperationException>(() => supplied.Simulate(other, 13, Token));
    }

    [Fact]
    public void AProbabilityThatRoundsToZeroKeepsItsLogarithm()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.Observe("y", ZeroInflatedPoisson(Logistic(x), 1000), Response.Poisson([0]));
        Assert.Equal(0, Math.Exp(-800));

        // A working day has the log probability -1000, so the idle day at -800 is the larger term by a factor of exp(200).
        // It would vanish if the formula took the logarithm of the rounded probability.
        var actual = Density.Evaluate(model, -800);
        Assert.Equal(-800, actual[0], 1e-12);
        Assert.Equal(1, actual[1], 1e-12);
    }

    [Fact]
    public void OnlyTheOperationThatNeedsAMissingPartFails()
    {
        static Expr Formula(PoissonResponse counts, IReadOnlyList<Expr> p) => new Poisson(p[0]).LogProbabilities(counts);
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        model.Observe("data", new CustomCountDistribution("No generator", [rate], Formula, mean: rate), Response.Poisson([1, 2, 0]));
        var fit = model.Sample(Short, cancellationToken: Token);
        Assert.True(double.IsFinite(model.LogLikelihood(fit, "data", Token).Loo(Token).Elpd));
        Assert.Equal(fit["rate"].Draws(), model.PredictExpectedResponse(fit, Token)["data"].Draws(2));
        Fails(() => model.Simulate(fit, 24, Token), "No generator", "data", "a draw function");

        var other = new Model();
        rate = other.Parameter("rate", new Gamma(2, 1));
        var noMean = new CustomCountDistribution("No mean", [rate], Formula, (p, rng) => new PoissonDistribution(p[0]).Sample(rng));
        other.Observe("data", noMean, Response.Poisson([1, 2, 0]));
        other.Outcome("future", noMean, 1);
        fit = other.Sample(Short, cancellationToken: Token);
        Assert.True(double.IsFinite(other.LogLikelihood(fit, "data", Token).Loo(Token).Elpd));
        Assert.Equal(fit.Draws, other.Simulate(fit, 26, Token)["future"].Draws().Length);
        Fails(() => other.PredictExpectedResponse(fit, Token), "No mean", "data", "a mean");

        static void Fails(Func<object> action, params string[] words)
        {
            var error = Assert.Throws<InvalidOperationException>(action);
            Assert.All(words, word => Assert.Contains(word, error.Message, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void AMeanTooLargeForAnIntegerDoesNotStopASimulation()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        // The mean overflows a double, and the draw function does not use it.
        model.Outcome("y", new CustomCountDistribution("Heavy tail", [x], (counts, _) => Expr.Constant(new double[counts.Count]),
            (_, _) => int.MaxValue, Exp(800 + (0 * x))), 1);
        var prior = model.SamplePrior(5, 51, Token);
        Assert.All(model.Simulate(prior, 52, Token)["y"].Draws(), count => Assert.Equal(int.MaxValue, count));
        Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(prior, Token));
    }

    [Fact]
    public void AFormulaMustReturnOneTermPerCount()
    {
        var counts = Response.Poisson([1, 2, 0]);
        Refused(p => Sum(p), "returned 1 for 3 rows");
        Refused(p => Concat(p, p[0]), "returned 4 for 3 rows");
        Refused(_ => null!, "are null");

        void Refused(Func<Expr, Expr> change, string reason)
        {
            var model = new Model();
            var rate = model.Parameter("rate", new Gamma(2, 1));
            var custom = new CustomCountDistribution("Wrong rows", [rate],
                (data, p) => change(new Poisson(p[0]).LogProbabilities(data)));
            var before = Density.Evaluate(model, 0.5);
            var error = Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", custom, counts));
            Assert.Contains("'Wrong rows'", error.Message, StringComparison.Ordinal);
            Assert.Contains(reason, error.Message, StringComparison.Ordinal);
            Assert.Throws<ArgumentException>("counts", () => custom.LogProbabilities(counts));

            // The failed call neither changed the density nor took the name.
            Assert.Equal(before, Density.Evaluate(model, 0.5));
            model.Observe("y", new Poisson(rate), counts);
        }
    }

    [Fact]
    public void AFormulaAndAMeanCannotUseAParameterThatNoInputDependsOn()
    {
        var counts = Response.Poisson([1, 2, 0]);
        var model = new Model();
        var center = model.Parameter("center", new Normal(0, 1));
        var x = model.Parameter("x", new Normal(center, 1));
        var y = model.Parameter("y", new Normal(0, 1));
        var rate = Exp(x);
        CustomCountDistribution Capture(Expr captured) => new("Captured", [rate], (data, _) => new Poisson(captured).LogProbabilities(data));

        Refused(Exp(y));
        Refused(rate + Exp(y));
        // The input reads x, whose prior reads the center. A draw does not see the center.
        Refused(Exp(center));
        // This parameter has the same position in another model.
        Refused(Exp(new Model().FreeParameter("center")));
        var error = Assert.Throws<ArgumentException>("mean", () => new CustomCountDistribution("Captured", [rate],
            (data, p) => new Poisson(p[0]).LogProbabilities(data), mean: Exp(y)));
        Assert.Contains("'Captured'", error.Message, StringComparison.Ordinal);

        // The argument of an input is not a new parameter, under any name.
        model.Observe("direct", Capture(Exp(x)), counts);
        model.Observe("named", Capture(Exp(model.Deterministic("copy", x, new Dimension("site", ["a"])))), counts);
        model.Observe("constant", Capture(2), counts);

        // A copy that only adds element names is the same parameter, whether it is an input or the mean.
        var copy = model.Deterministic("recorded", x, new Dimension("site", ["a"]));
        Assert.NotSame(x, copy);
        model.Observe("copied input", new CustomCountDistribution("Copy", [copy],
            (data, p) => new Poisson(Exp(p[0])).LogProbabilities(data), mean: Exp(x)), counts);
        model.Observe("copied mean", new CustomCountDistribution("Copy", [x],
            (data, p) => new Poisson(Exp(p[0])).LogProbabilities(data), mean: copy), counts);

        void Refused(Expr captured)
        {
            var error = Assert.Throws<ArgumentException>("distribution", () => model.Observe("counts", Capture(captured), counts));
            Assert.Contains("'Captured'", error.Message, StringComparison.Ordinal);
            Assert.Contains("no input depends on", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void ANegativeDrawFailsByName(int count)
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        model.Outcome("y", new CustomCountDistribution("Below zero", [rate],
            (counts, p) => new Poisson(p[0]).LogProbabilities(counts), (_, _) => count), 1);
        var prior = model.SamplePrior(1, 23, Token);
        var error = Assert.Throws<ArithmeticException>(() => model.Simulate(prior, 24, Token));
        Assert.Contains("'Below zero'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARangeIsRefusedByNameAndARowWithEqualLimitsIsACount()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        var custom = Reused(rate);
        CountRange[] ranges = [new(1), new(0, 4), new(2, 3)];
        var error = Assert.Throws<ArgumentException>("counts", () => model.Observe("y", custom, ranges));
        Assert.Contains("'My Poisson'", error.Message, StringComparison.Ordinal);
        Assert.Contains("Row 1 is a range from 0 to 4", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("counts", () => custom.LogProbabilities(ranges));

        model.Observe("y", custom, [new CountRange(1), new CountRange(4)]);
        var reference = new Model();
        reference.Observe("y", new Poisson(reference.Parameter("rate", new Gamma(2, 1))), Response.Poisson([1, 4]));
        Assert.Equal(Density.Evaluate(reference, 0.3), Density.Evaluate(model, 0.3));
    }

    [Fact]
    public void InputsAreCopiedAndMustFitTheRows()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1), new Dimension("site", 2));
        Expr[] inputs = [rate];
        var calls = 0;
        var custom = new CustomCountDistribution("By site", inputs, (counts, p) =>
        {
            calls++;
            Assert.Equal([3, 1], counts.Counts);
            Assert.Same(rate, Assert.Single(p));
            return new Poisson(p[0]).LogProbabilities(counts);
        }, (p, rng) => new PoissonDistribution(p[0]).Sample(rng), rate);
        inputs[0] = 10;
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", custom, Response.Poisson([3, 1, 2])));
        Assert.Throws<ArgumentException>("distribution", () => new Model().Observe("y", custom, Response.Poisson([3, 1])));
        Assert.Throws<ArgumentException>("counts", () => model.Observe("y", custom, Response.Poisson<double>([3, double.NaN])));
        Assert.Equal(0, calls);
        model.Observe("y", custom, Response.Poisson([3, 1]));
        Assert.Equal(1, calls);
        custom.LogProbabilities(Response.Poisson([3, 1]));
        Assert.Equal(2, calls);

        // Neither a fit nor a prediction calls the formula again.
        var fit = model.Sample(Short with { Warmup = 30, Draws = 20 }, cancellationToken: Token);
        model.Simulate(fit, 5, Token);
        Assert.Equal(2, calls);

        Assert.Throws<ArgumentException>("name", () => new CustomCountDistribution(" ", [], (_, _) => 0));
        Assert.Throws<ArgumentException>("inputs", () => new CustomCountDistribution("x", [null!], (_, _) => 0));
        Assert.Throws<ArgumentNullException>("inputs", () => new CustomCountDistribution("x", null!, (_, _) => 0));
        Assert.Throws<ArgumentNullException>("logProbabilities", () => new CustomCountDistribution("x", [], null!));
    }

    [Fact]
    public void AScopeAndAnUpdateAcceptTheDistribution()
    {
        var model = new Model();
        model.Parameter("rate", new Gamma(2, 1));
        var source = model.SamplePrior(60, 42, Token);
        (UpdatedPosterior Draws, double[] Next) Update(Func<Expr, CountDistribution> poisson)
        {
            var batch = source.BeginUpdate();
            var rate = batch.Retain("rate");
            batch.Observe("data", poisson(rate), Response.Poisson([1, 2]));
            batch.Outcome("next", poisson(rate), 2);
            var updated = batch.Update(smooth: false, cancellationToken: Token);
            return (updated, AllDraws(batch.Simulate(updated, 44, Token)["next"]));
        }

        var expected = Update(rate => new Poisson(rate));
        var actual = Update(rate => Reused(rate));
        Assert.Equal(expected.Draws.Weights(), actual.Draws.Weights());
        Assert.Equal(expected.Next, actual.Next);

        var capture = source.BeginUpdate();
        var fitted = capture.Fitted("rate");
        var custom = new CustomCountDistribution("Captured", [2], (counts, _) => new Poisson(fitted).LogProbabilities(counts));
        Assert.Throws<ArgumentException>("distribution", () => capture.Observe("data", custom, Response.Poisson([1])));

        var scope = new Model().Scope("site");
        scope.Observe("y", Reused(scope.Parameter("rate", new Gamma(2, 1))), Response.Poisson([1, 2]));
        scope.Outcome("next", Reused(3), 1);
    }

    [Fact]
    public void ARebuiltRefitAcceptsTheDistributionAndAnAutomaticOneRefusesIt()
    {
        static (Model Model, PredictiveScore Loo) Fit(Func<Expr, CountDistribution> poisson)
        {
            var model = new Model();
            model.Observe("y", poisson(model.Parameter("rate", new Gamma(2, 1))), Response.Poisson([1, 4, 0]));
            var fit = model.Sample(Short, cancellationToken: Token);
            return (model, model.LogLikelihood(fit, "y", Token).Loo(Token));
        }

        static double Score(PredictiveScore loo, Func<Expr, CountDistribution> poisson)
        {
            var fresh = new Model();
            var rate = fresh.Parameter("rate", new Gamma(2, 1));
            var refit = loo.LeaveOut(1).Prepare(fresh, poisson(rate), poisson(rate));
            return refit.LogPredictiveDensity(refit.Training.Sample(Short, cancellationToken: Token), Token);
        }

        var reference = Fit(rate => new Poisson(rate));
        var custom = Fit(rate => Reused(rate));
        Assert.Equal(Score(reference.Loo, rate => new Poisson(rate)), Score(custom.Loo, rate => Reused(rate)));

        var calls = new List<int[]>();
        Score(custom.Loo, rate => new CustomCountDistribution("Counted", [rate], (counts, p) =>
        {
            calls.Add(counts.Counts.ToArray());
            return new Poisson(p[0]).LogProbabilities(counts);
        }));
        Assert.Equal([[1, 0], [4]], calls);

        reference.Model.LeaveOut(reference.Loo, 1);
        Assert.Throws<InvalidOperationException>(() => custom.Model.LeaveOut(custom.Loo, 1));
        Assert.Throws<InvalidOperationException>(() => custom.Model.RefitFlagged(custom.Loo, Short, cancellationToken: Token));
        Assert.Throws<InvalidOperationException>(() => custom.Model.CrossValidate("y", [0, 1, 2], Short, cancellationToken: Token));
    }

    [Fact]
    public void EvidenceRefusesTheDistributionUnderAnyName()
    {
        static double LogEvidence(Func<Expr, CountDistribution> poisson)
        {
            var model = new Model();
            model.Observe("y", poisson(model.Parameter("rate", new Gamma(2, 1))), Response.Poisson([1, 4]));
            model.IdentifyObservations(new("y", ["a", "b"], "events", "baseline"));
            return model.Compile().EstimateEvidence(1000, 61, "identity", cancellationToken: Token).LogEvidence;
        }

        Assert.True(double.IsFinite(LogEvidence(rate => new Poisson(rate))));
        var error = Assert.Throws<InvalidOperationException>(() => LogEvidence(rate => Reused(rate, "Poisson")));
        Assert.Contains("built-in likelihoods", error.Message, StringComparison.Ordinal);
    }
}
