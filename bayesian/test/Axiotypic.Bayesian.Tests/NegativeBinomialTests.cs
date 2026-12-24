// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class NegativeBinomialTests
{
    private static readonly int[] s_counts = [0, 12, 3, 1, 25, 2, 0, 7, 4, 30];

    [Theory]
    [InlineData(2.5, 0.7)]
    [InlineData(0.3, 3)]
    [InlineData(40, 0.05)]
    [InlineData(40, 1e-12)]
    [InlineData(40, 0)]
    [InlineData(1e-3, 20)]
    public void SimulatedCountsHaveTheExpectedMeanAndVariance(double mean, double overdispersion)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        model.Outcome("future", new NegativeBinomial(mean, overdispersion), 1);
        var draws = model.SamplePrior(50_000, 43, token);
        Assert.Equal(mean, model.Predict(draws, token)["future"].Draws()[0]);
        var counts = model.Simulate(draws, 44, token)["future"].Draws();
        Assert.All(counts, y => Assert.True(y >= 0 && y == Math.Floor(y)));
        var probabilities = Probabilities(5000, mean, overdispersion);
        Assert.Equal(1, probabilities.Sum(), 12);
        var variance = mean + (overdispersion * mean * mean);
        Assert.Equal(variance, probabilities.Index().Sum(p => p.Item * Math.Pow(p.Index - mean, 2)), 1e-9 * variance);
        PositiveAndUnitPriorTests.CheckMoments(counts, mean, variance,
            probabilities.Index().Sum(p => p.Item * Math.Pow(p.Index - mean, 4)));
    }

    [Fact]
    public void SimulationsUseThePredictionStreamInRowOrder()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var size = model.Parameter("size", new LogNormal(0, 0.5));
        model.Observe("y", new NegativeBinomial(size, Expr.Constant([0.5, 3])), Response.Poisson([2, 7]));
        model.Outcome("future", new NegativeBinomial(4, size), 1);
        var draws = model.SamplePrior(30, 17, token);
        var simulated = model.Simulate(draws, 18, token);
        var rng = InferenceStreams.Create(18, InferenceOperation.Predict, 0, 0);
        for (var i = 0; i < 30; i++)
        {
            var x = draws["size"].Draws()[i];
            Assert.Equal(Next(x, 0.5), simulated["y"].Draws(0)[i]);
            Assert.Equal(Next(x, 3), simulated["y"].Draws(1)[i]);
            Assert.Equal(Next(4, x), simulated["future"].Draws()[i]);
        }

        // A gamma value with a mean of 1 for the row, then a count with that rate.
        double Next(double mean, double k) =>
            rng.NextPoisson(mean * k * Math.Exp(PositiveAndUnitPriorTests.NextLogGamma(rng, 1 / k)));
    }

    [Fact]
    public void WithoutOverdispersionTheModelIsAPoissonRegression()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Poisson([1, 0, 6]), Link.Log, Offset.LogExposure([1d, 2, 0.5]));
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("regression", spec, beta);
        model.Observe("y", new NegativeBinomial(spec.PredictMean(beta), 0), (PoissonResponse)spec.Response);
        var fit = model.Sample(new NutsOptions(3) { Chains = 1, Warmup = 200, Draws = 200 }, cancellationToken: token);
        var expected = model.LogLikelihood(fit, "regression", token).AsTensorSpan();
        var actual = model.LogLikelihood(fit, "y", token).AsTensorSpan();
        for (var draw = 0; draw < 200; draw++)
        {
            for (var row = 0; row < 3; row++)
            {
                Assert.Equal(expected[0, draw, row], actual[0, draw, row], 12);
            }
        }

        var means = model.Predict(fit, token);
        Assert.Equal(means["regression"].Draws(2), means["y"].Draws(2));
        var target = Single(m => m.Observe("y", spec, m.Coefficients("beta", design.Schema, new Normal(0, 1))));
        var other = Single(m => m.Observe("y", new NegativeBinomial(
            spec.PredictMean(m.Coefficients("beta", design.Schema, new Normal(0, 1))), 0), (PoissonResponse)spec.Response));
        foreach (var point in new double[][] { [0.4, -0.3], [-5, 4], [-900, 2], [3, 2] })
        {
            var gradient = new double[2];
            var expectedGradient = new double[2];
            Assert.Equal(target.Evaluate(point, expectedGradient), other.Evaluate(point, gradient), 10);
            Assert.Equal(expectedGradient[0], gradient[0], 10);
            Assert.Equal(expectedGradient[1], gradient[1], 10);
        }

        static CompiledModel Single(Action<Model> declare)
        {
            var model = new Model();
            declare(model);
            return model.Compile();
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFitAndLeaveOneOutAgreeWithIntegrationAndCompareWithAPoissonModel()
    {
        var token = TestContext.Current.CancellationToken;
        var counts = Response.Poisson(s_counts);
        var model = new Model();
        var mean = model.Parameter("mean", new LogNormal(1.5, 1));
        var overdispersion = model.Parameter("overdispersion", new HalfNormal(1.5));
        model.Observe("events", new NegativeBinomial(mean, overdispersion), counts);
        var fit = model.Sample(new NutsOptions(349) { Chains = 4, Warmup = 500, Draws = 4000 }, cancellationToken: token);
        var likelihood = model.LogLikelihood(fit, "events", token);
        Assert.Equal("NegativeBinomial", likelihood.Distribution);
        Assert.Equal(LikelihoodKind.Probability, likelihood.Kind);

        var all = Integrate(-1);
        Assert.InRange(Math.Abs(fit["mean"].Draws().Average(Math.Log) - all.LogMean), 0, 0.03);
        Assert.InRange(Math.Abs(fit["overdispersion"].Summary().Mean - all.Overdispersion), 0, 0.04);
        var loo = likelihood.Loo(token);
        Assert.Equal(0, loo.WarningCount);
        for (var i = 0; i < s_counts.Length; i++)
        {
            Assert.InRange(Math.Abs(loo.Pointwise[i].Elpd - (all.LogMass - Integrate(i).LogMass)), 0, 0.03);
        }

        // The same counts as a Poisson regression with one common mean. They vary far more than it allows.
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("x", [.. s_counts.Select((_, i) => i - 4.5)]).Build();
        var poisson = new Model();
        var beta = poisson.Coefficients("beta", design.Schema, new Normal(0, 2));
        poisson.Observe("events", new RegressionSpec(design, counts, Link.Log), beta);
        var reference = poisson.LogLikelihood(poisson.Sample(new NutsOptions(5) { Chains = 4, Warmup = 500, Draws = 1000 },
            cancellationToken: token), "events", token).Loo(token);
        var comparison = ModelComparison.Compare(reference, loo);
        Assert.True(comparison.ElpdDifference > 2 * comparison.StandardError);
        Assert.Equal(s_counts.Length, comparison.PointwiseDifferences.Count);

        // Integrate over the logarithm of the mean and the overdispersion itself.
        static (double LogMass, double LogMean, double Overdispersion) Integrate(int omitted)
        {
            double mass = 0, first = 0, second = 0;
            for (var u = -1.5; u < 5; u += 0.02)
            {
                for (var k = 0.01; k < 9; k += 0.02)
                {
                    var log = (-0.5 * (u - 1.5) * (u - 1.5)) - (0.5 * k * k / 2.25);
                    var probabilities = Probabilities(31, Math.Exp(u), k);
                    for (var i = 0; i < s_counts.Length; i++)
                    {
                        log += i == omitted ? 0 : Math.Log(probabilities[s_counts[i]]);
                    }

                    var weight = Math.Exp(log);
                    mass += weight;
                    first += weight * u;
                    second += weight * k;
                }
            }

            return (Math.Log(mass), first / mass, second / mass);
        }
    }

    [Fact]
    public void AComparisonNeedsTheSameCountsAndKindOfTerm()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new NutsOptions(5) { Chains = 2, Warmup = 100, Draws = 100 };
        PredictiveScore Score(Action<Model, Expr> observe)
        {
            var model = new Model();
            observe(model, model.Parameter("mean", new LogNormal(0, 1)));
            return model.LogLikelihood(model.Sample(options, cancellationToken: token), "y", token).Loo(token);
        }

        var reference = Score((m, mean) => m.Observe("y", new NegativeBinomial(mean, 0.5), Response.Poisson([2, 3])));
        var other = Score((m, mean) => m.Observe("y", new NegativeBinomial(mean, 0.5), Response.Poisson([2, 4])));
        var density = Score((m, mean) => m.Observe("y", new Normal(mean, 1), [2, 3]));
        var error = Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(reference, other));
        Assert.Contains("observed values", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(reference, density));
        Assert.Contains("densities", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUpdateWeightsDrawsByTheNewCountsAndPredictsMore()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("mean", new LogNormal(1, 0.5));
        var source = model.SamplePrior(500, 3, token);
        var batch = source.BeginUpdate();
        var mean = batch.Retain("mean");
        batch.Observe("y", new NegativeBinomial(mean, 0.6), Response.Poisson([4, 0, 9]));
        batch.Outcome("future", new NegativeBinomial(2 * mean, 0.6), 1);
        var updated = batch.Update(smooth: false, cancellationToken: token);
        var values = source["mean"].Draws();
        var weights = Array.ConvertAll(values, m =>
        {
            var p = Probabilities(10, m, 0.6);
            return p[4] * p[0] * p[9];
        });
        var actual = updated.Weights();
        Assert.All(actual.Zip(weights), pair => Assert.Equal(pair.Second / weights.Sum(), pair.First / actual.Sum(), 13));
        Assert.Equal(2 * values[7], batch.Predict(updated, token)["future"].Draws()[7], 13);
        Assert.All(batch.Simulate(updated, 9, token)["future"].Draws(), y => Assert.True(y >= 0));
    }

    [Fact]
    public void AScopeQualifiesTheNameAndARefusedCallChangesNothing()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new LogNormal(0, 1));
        var before = model.Compile().Evaluate([0.3], new double[1]);
        var foreign = new Model().Parameter("mean", new LogNormal(0, 1));
        var counts = Response.Poisson([1, 2]);
        var missing = Response.Poisson(Series.Create<NaInt<int>>([1, NaInt<int>.Na], name: "events"));
        Assert.Throws<ArgumentOutOfRangeException>("mean", () => new NegativeBinomial(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("mean", () => new NegativeBinomial(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>("overdispersion", () => new NegativeBinomial(1, -1e-9));
        Assert.Throws<ArgumentOutOfRangeException>("overdispersion", () => new NegativeBinomial(1, double.PositiveInfinity));
        Assert.Throws<ArgumentNullException>("overdispersion", () => new NegativeBinomial(1, null!));
        Assert.Throws<ArgumentException>("counts", () => model.Observe("y", new NegativeBinomial(mean, 1), missing));
        Assert.Throws<ArgumentException>("likelihood", () => model.Observe("y", new NegativeBinomial(foreign, 1), counts));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("y", new NegativeBinomial(mean, foreign), 2));
        Assert.Throws<ArgumentException>("likelihood",
            () => model.Observe("y", new NegativeBinomial(mean, Expr.Constant([1, 2, 3])), counts));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => model.Outcome("y", new NegativeBinomial(mean, 1), 0));
        Assert.Equal(before, model.Compile().Evaluate([0.3], new double[1]));

        var scope = model.Scope("study");
        scope.Observe("y", new NegativeBinomial(mean, 1), counts);
        scope.Outcome("next", new NegativeBinomial(mean, 1), 2);
        model.Observe("y", new NegativeBinomial(mean, 1), counts);
        var p = Probabilities(3, Math.Exp(0.3), 1);
        Assert.Equal(before + (2 * Math.Log(p[1] * p[2])), model.Compile().Evaluate([0.3], new double[1]), 12);
        var token = TestContext.Current.CancellationToken;
        var prior = model.SamplePrior(3, 1, token);
        Assert.Equal(prior["mean"].Draws(), model.Predict(prior, token)["study.next"].Draws(1));
    }

    [Fact]
    public void AnExpressionOutOfRangeRejectsTheFitAndStopsAPrediction()
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var isMean in new[] { true, false })
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(0, 1));
            var distribution = isMean ? new NegativeBinomial(x, 1) : new NegativeBinomial(1, x);
            model.Observe("y", distribution, Response.Poisson([0, 2]));
            Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([-0.1], new double[1]));
            Assert.True(double.IsFinite(model.Compile().Evaluate([0.1], new double[1])));
            var prior = model.SamplePrior(20, 1, token);
            var error = Assert.Throws<ArithmeticException>(() => model.Simulate(prior, 2, token));
            Assert.Contains("mean or overdispersion for 'y'", error.Message, StringComparison.Ordinal);
            Assert.Throws<ArithmeticException>(() => model.Predict(prior, token));
            var batch = prior.BeginUpdate();
            var fitted = batch.Retain("x");
            batch.Observe("z", isMean ? new NegativeBinomial(fitted, 1) : new NegativeBinomial(1, fitted), Response.Poisson([2]));
            Assert.Throws<ArithmeticException>(() => batch.Update(cancellationToken: token));
        }
    }

    [Fact]
    public void AnExtremeInputNeverGivesAProbabilityThatIsNotANumber()
    {
        foreach (var overdispersion in new[] { 0, 1e-320, 1e-300, 1e-17, 1e-5, 1, 1e5, 1e300, 1.7e308 })
        {
            foreach (var logMean in new[] { -1e6, -745, -300, 0, 20, 300, 699, 701, 709.9, 1e4 })
            {
                foreach (var count in new[] { 0, 1, 5, 1_000_000, int.MaxValue })
                {
                    var model = new Model();
                    var likelihood = new NegativeBinomial(Functions.Exp(model.Parameter("x")), overdispersion);
                    model.Observe("y", likelihood, Response.Poisson([count]));
                    var value = model.Compile().Evaluate([logMean], new double[1]);
                    // The size of the log probability is close to the mean, or to the logarithm of 1 + k m over k.
                    var size = logMean + Math.Log(overdispersion) < 0 ? logMean
                        : Math.Log(logMean + Math.Log(overdispersion) + 1) - Math.Log(overdispersion);
                    if (size < 700)
                    {
                        Assert.True(double.IsFinite(value) && value <= 1e-15,
                            $"{count} with {logMean:R} and {overdispersion:R} gives {value:R}.");
                    }
                    else
                    {
                        Assert.True(value <= 0);
                    }
                }
            }
        }
    }

    [Fact]
    public void AFitGivesTheSameDrawsForAnyNumberOfWorkers()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new LogNormal(1, 1));
        var overdispersion = model.Parameter("overdispersion", new HalfNormal(1));
        model.Observe("y", new NegativeBinomial(mean, overdispersion),
            Response.Poisson([.. Enumerable.Range(0, 5000).Select(i => i * i % 11)]));
        StudentTTests.AssertSameDraws(model, TestContext.Current.CancellationToken);
    }

    // Each probability from the one before it, without a gamma function: p(0) = (1 + k m)^(-1 / k), and
    // p(y) / p(y - 1) = m (1 + k (y - 1)) / (y (1 + k m)).
    private static double[] Probabilities(int count, double mean, double k)
    {
        var result = new double[count];
        result[0] = k < 1e-9 ? Math.Exp(-mean * (1 - (0.5 * k * mean))) : Math.Pow(1 + (k * mean), -1 / k);
        for (var y = 1; y < count; y++)
        {
            result[y] = result[y - 1] * (mean * (1 + (k * (y - 1))) / (y * (1 + (k * mean))));
        }

        return result;
    }
}
