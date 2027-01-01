// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class CustomDistributionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static CustomDistribution Gaussian(Expr mean, Expr scale) =>
        new("My normal", DistributionSupport.Real, [mean, scale], (x, p) =>
        {
            var z = (x - p[0]) / p[1];
            return -0.5 * z * z - Functions.Log(p[1]) - (0.5 * Math.Log(2 * Math.PI));
        }, (p, rng) => Math.FusedMultiplyAdd(p[1], NormalDistribution.Standard.Sample(rng), p[0]), mean);

    [Fact]
    public void ACopyOfNormalHasTheSameTargetDrawsAndScores()
    {
        static Model Build(Func<Expr, Expr, RealDistribution> normal)
        {
            var model = new Model();
            var scale = model.Parameter("scale", new HalfNormal(1));
            var mu = model.Parameter("mu", normal(0, scale));
            model.Observe("y", normal(mu, 1.5), [0.25, -0.5, 1.0]);
            model.Outcome("next", normal(mu, scale), 2);
            return model;
        }

        var reference = Build((mean, scale) => new Normal(mean, scale));
        var model = Build(Gaussian);
        var expected = new double[2];
        var actual = new double[2];
        Assert.Equal(reference.Compile().Evaluate([0.3, -0.1], expected), model.Compile().Evaluate([0.3, -0.1], actual));
        Assert.Equal(expected, actual);
        var draws = model.SamplePrior(50, 35, Token);
        var other = reference.SamplePrior(50, 35, Token);
        Assert.Equal(other["mu"].Draws(), draws["mu"].Draws());
        Assert.Equal(reference.Simulate(other, 36, Token)["next"].Draws(1), model.Simulate(draws, 36, Token)["next"].Draws(1));
        Assert.Equal(draws["mu"].Draws(), model.PredictExpectedResponse(draws, Token)["y"].Draws(2));

        var options = new NutsOptions(37) { Chains = 1, Warmup = 80, Draws = 100 };
        var fit = model.Sample(options, cancellationToken: Token);
        var baseline = reference.Sample(options, cancellationToken: Token);
        Assert.Equal(baseline["mu"].Draws(), fit["mu"].Draws());
        var a = model.LogLikelihood(fit, "y", Token);
        var b = reference.LogLikelihood(baseline, "y", Token);
        Assert.Equal("My normal", a.Distribution);
        Assert.Equal(LikelihoodKind.Density, a.Kind);
        Assert.Equal(3, a.Units.Count);
        for (var i = 0; i < fit.Draws; i++)
        {
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(b.AsTensorSpan()[0, i, j], a.AsTensorSpan()[0, i, j]);
            }
        }

        Assert.Equal(b.Loo(Token).Elpd, a.Loo(Token).Elpd);
    }

    [Fact]
    public void AConstantDensityGetsOneJacobianPerParameterAndNoneInScores()
    {
        var uniform = new CustomDistribution("Flat", DistributionSupport.Between(10, 50), [],
            (_, _) => -Math.Log(40), (_, rng) => 10 + (40 * OpenUnit(rng)), 30);
        var model = new Model();
        model.Parameter("x", uniform, new Dimension("site", 2));
        model.Observe("y", uniform, [10, 17, 50]);
        var target = model.Compile();
        var block = Assert.Single(target.Parameters);
        Assert.Equal(ParameterTransform.ScaledLogit, block.Transform);
        Assert.Equal(10, block.LowerBound);
        Assert.Equal(50, block.UpperBound);
        var gradient = new double[2];
        // At 0 the slope of the logistic function is 1/4. At log(3) it is 3/16.
        var expected = Math.Log(3.0 / 64) - (3 * Math.Log(40));
        Assert.Equal(expected, target.Evaluate([0, Math.Log(3)], gradient), 12);
        Assert.Equal(0, gradient[0], 13);
        Assert.Equal(-0.5, gradient[1], 13);
        Assert.Equal(-2000 - (3 * Math.Log(40)), target.Evaluate([-1000, 1000], gradient), 10);
        var prior = model.SamplePrior(50, 91, Token);
        Assert.All(prior["x"].Draws(1), value => Assert.InRange(value, 10, 50));
        var fit = model.Sample(new NutsOptions(92) { Chains = 1, Warmup = 60, Draws = 40 }, cancellationToken: Token);
        Assert.Equal(-2 * Math.Log(40), model.LogPrior(fit, Token)["x"][0, 0], 13);
        var terms = model.LogLikelihood(fit, "y", Token);
        Assert.Equal(3, terms.Units.Count);
        Assert.Equal(-Math.Log(40), terms.AsTensorSpan()[0, 0, 2], 13);
    }

    [Fact]
    public void APositiveScaleAndAUnitProbabilityUseStableCoordinates()
    {
        var halfCauchy = new CustomDistribution("Half Cauchy", DistributionSupport.Positive, [],
            (x, _) => Math.Log(2 / Math.PI) - Functions.Log(1 + (x * x)),
            (_, rng) => Math.Tan(Math.PI / 2 * OpenUnit(rng)));
        Assert.Same(halfCauchy, Assert.Single(GaussianGroupPrior.Diagonal(halfCauchy).Scales));
        var model = new Model();
        model.Parameter("s", halfCauchy);
        var gradient = new double[1];
        // At log(2) the half-Cauchy density is 2/(5 pi) and the Jacobian is 2.
        Assert.Equal(Math.Log(4 / (5 * Math.PI)), model.Compile().Evaluate([Math.Log(2)], gradient), 13);
        Assert.Equal(-0.6, gradient[0], 13);
        Assert.All(model.SamplePrior(20, 93, Token)["s"].Draws(), value => Assert.True(value > 0));

        var beta = new CustomDistribution("Beta(2,2)", DistributionSupport.Unit, [],
            (x, _) => Math.Log(6) + Functions.Log(x) + Functions.Log(1 - x));
        var other = new Model();
        other.Parameter("p", beta);
        Assert.Equal(Math.Log(6) - 2000, other.Compile().Evaluate([1000], gradient), 12);
        Assert.Equal(-2, gradient[0], 13);
        Assert.Throws<ArgumentException>("observed", () => other.Observe("y", beta, [0, 0.5]));
        Assert.Throws<ArgumentException>("observed", () => other.Observe("y", beta, [1]));
        other.Observe("y", beta, [0.5]);
    }

    [Fact]
    public void OnlyTheOperationThatNeedsAMissingFunctionFails()
    {
        static Expr Density(Expr x, IReadOnlyList<Expr> _) => -0.5 * x * x - (0.5 * Math.Log(2 * Math.PI));
        var noDraw = new CustomDistribution("No generator", DistributionSupport.Real, [], Density, mean: 0);
        var model = new Model();
        model.Parameter("x", new Normal(1, 2));
        model.Observe("data", noDraw, [1, 2]);
        var prior = model.SamplePrior(20, 23, Token);
        Assert.All(model.PredictExpectedResponse(prior, Token)["data"].Draws(0), value => Assert.Equal(0, value));
        var error = Assert.Throws<InvalidOperationException>(() => model.Simulate(prior, 24, Token));
        Assert.Contains("No generator", error.Message, StringComparison.Ordinal);
        Assert.Contains("data", error.Message, StringComparison.Ordinal);

        var noMean = new CustomDistribution("No mean", DistributionSupport.Real, [], Density,
            (_, rng) => NormalDistribution.Standard.Sample(rng));
        var predicted = new Model();
        predicted.Parameter("x", noMean);
        predicted.Outcome("future", noMean, 1);
        var sample = predicted.SamplePrior(10, 25, Token);
        Assert.Equal(10, predicted.Simulate(sample, 26, Token)["future"].Draws().Length);
        error = Assert.Throws<InvalidOperationException>(() => predicted.PredictExpectedResponse(sample, Token));
        Assert.Contains("No mean", error.Message, StringComparison.Ordinal);
        Assert.Contains("future", error.Message, StringComparison.Ordinal);

        var densityOnly = new Model();
        densityOnly.Parameter("a", noDraw);
        var fit = densityOnly.Sample(new NutsOptions(27) { Chains = 1, Warmup = 40, Draws = 30 }, cancellationToken: Token);
        Assert.True(double.IsFinite(densityOnly.LogPrior(fit, Token).Total[0, 0]));
        error = Assert.Throws<InvalidOperationException>(() => densityOnly.SamplePrior(1, 28, Token));
        Assert.Contains("No generator", error.Message, StringComparison.Ordinal);
        var batch = prior.BeginUpdate();
        batch.Parameter("b", noDraw);
        error = Assert.Throws<InvalidOperationException>(() => batch.Update(cancellationToken: Token));
        Assert.Contains("No generator", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUpdateDrawsConditionalPriorsAndScoresOnlyTheData()
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        var source = model.SamplePrior(60, 42, Token);
        UpdatedPosterior Update(Func<Expr, Expr, RealDistribution> normal)
        {
            var batch = source.BeginUpdate();
            var shift = batch.Parameter("shift", normal(batch.Fitted("mu"), 2));
            batch.Observe("data", normal(shift, 1.5), [1, 2]);
            return batch.Update(2, 43, smooth: false, cancellationToken: Token);
        }

        var expected = Update((mu, sd) => new Normal(mu, sd));
        var actual = Update(Gaussian);
        Assert.Equal(expected["shift"].Draws(), actual["shift"].Draws());
        Assert.Equal(expected.Weights(), actual.Weights());
    }

    [Fact]
    public void InputsAreCopiedAndCheckedBeforeTheModelChanges()
    {
        var model = new Model();
        var a = model.Parameter("a", new Normal(1, 2), new Dimension("site", ["a", "b"]));
        Expr[] inputs = [a];
        var custom = new CustomDistribution("Conditional", DistributionSupport.Real, inputs,
            (x, p) => -0.5 * (x - p[0]) * (x - p[0]) - (0.5 * Math.Log(2 * Math.PI)),
            (p, rng) => p[0] + NormalDistribution.Standard.Sample(rng), a);
        inputs[0] = 10;
        Assert.Throws<ArgumentException>("prior", () => new Model().Parameter("x", custom, new Dimension("site", 2)));
        Assert.Throws<ArgumentException>("prior", () => model.Parameter("x", custom));
        Assert.Throws<ArgumentException>("prior", () =>
            model.Parameter("x", custom, new Dimension("site", ["b", "a"])));
        model.Parameter("x", custom, new Dimension("site", ["a", "b"]));
        var reference = new Model();
        var dimension = new Dimension("site", ["a", "b"]);
        var location = reference.Parameter("a", new Normal(1, 2), dimension);
        reference.Parameter("x", new Normal(location, 1), dimension);
        Assert.Equal(reference.SamplePrior(8, 77, Token)["x"].Draws(1), model.SamplePrior(8, 77, Token)["x"].Draws(1));
        var schema = new DesignMatrixBuilder(1).Intercept().Build().Schema;
        var missing = new CustomDistribution("No draws", DistributionSupport.Positive, [], (x, _) => -x);
        model.CoefficientsByColumn("beta", schema, [], missing);
        var error = Assert.Throws<InvalidOperationException>(() => model.SamplePrior(1, 78, Token));
        Assert.Contains("No draws", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NamedLogProbabilitiesScoreTheSameRowsAsBinomialObservations()
    {
        var model = new Model();
        var scope = model.Scope("site");
        var p = scope.Parameter("p", new Beta(2, 2));
        double[] observed = [1, 0];
        int[] trials = [1, 1];
        var terms = Functions.Concat(Functions.Log(p), Functions.Log(1 - p));
        scope.ObserveLogLikelihoods("y", terms, LikelihoodKind.Probability, observed, trials);
        observed[0] = 0;
        trials[0] = 2;
        var prior = model.SamplePrior(30, 94, Token);
        var error = Assert.Throws<InvalidOperationException>(() => model.Simulate(prior, 95, Token));
        Assert.Contains("site.y", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => model.PredictExpectedResponse(prior, Token));

        var reference = new Model();
        var probability = reference.Parameter("site.p", new Beta(2, 2));
        reference.Observe("site.y", new Binomial(probability), Response.Binomial([1, 0], 1));
        var actual = new double[1];
        var expected = new double[1];
        Assert.Equal(reference.Compile().Evaluate([0.6], expected), model.Compile().Evaluate([0.6], actual), 12);
        Assert.Equal(expected[0], actual[0], 12);
        var options = new NutsOptions(96) { Chains = 1, Warmup = 60, Draws = 80 };
        var fit = model.Sample(options, cancellationToken: Token);
        var rows = model.LogLikelihood(fit, "site.y", Token);
        Assert.Equal(LikelihoodKind.Probability, rows.Kind);
        Assert.Equal([0, 1], rows.Units);
        var values = fit["site.p"].Draws();
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(Math.Log(values[i]), rows.AsTensorSpan()[0, i, 0], 12);
            Assert.Equal(Math.Log(1 - values[i]), rows.AsTensorSpan()[0, i, 1], 12);
        }

        var baseline = reference.LogLikelihood(reference.Sample(options, cancellationToken: Token), "site.y", Token);
        var comparison = ModelComparison.Compare(baseline.Loo(Token), rows.Loo(Token));
        Assert.Equal(2, comparison.PointwiseDifferences.Count);
        var batch = prior.BeginUpdate();
        var q = batch.Retain("site.p");
        batch.ObserveLogLikelihoods("new", Functions.Log(q), LikelihoodKind.Probability, [1], [1]);
        var updated = batch.Update(smooth: false, cancellationToken: Token);
        var samples = prior["site.p"].Draws();
        var sum = samples.Sum();
        var weights = updated.Weights();
        for (var i = 0; i < samples.Length; i++)
        {
            Assert.Equal(samples[i] / sum, weights[i], 13);
        }
    }

    [Fact]
    public void InvalidScoresDoNotReserveTheResponseName()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        var foreign = new Model().FreeParameter("other");
        Assert.Throws<ArgumentException>("logLikelihoods", () =>
            model.ObserveLogLikelihoods("y", foreign, LikelihoodKind.Density, [1]));
        Assert.Throws<ArgumentException>("logLikelihoods", () =>
            model.ObserveLogLikelihoods("y", mu, LikelihoodKind.Density, [1, 2]));
        Assert.Throws<ArgumentException>("observed", () =>
            model.ObserveLogLikelihoods("y", mu, LikelihoodKind.Density, [double.NaN]));
        Assert.Throws<ArgumentOutOfRangeException>("kind", () =>
            model.ObserveLogLikelihoods("y", mu, (LikelihoodKind)42, [0]));
        Assert.Throws<ArgumentException>("trials", () =>
            model.ObserveLogLikelihoods("y", mu, LikelihoodKind.Probability, [2], [1]));
        model.ObserveLogLikelihoods("y", -0.5 * mu * mu - (0.5 * Math.Log(2 * Math.PI)), LikelihoodKind.Density, [0]);
        Assert.Equal(-1 - Math.Log(2 * Math.PI), model.Compile().Evaluate([1], new double[1]), 12);
    }

    [Fact]
    public void AFormulaCannotUseAnotherParameterOrCombineElements()
    {
        var foreign = new Model().FreeParameter("a");
        Assert.Throws<ArgumentException>("logDensity", () =>
            new CustomDistribution("Foreign", DistributionSupport.Real, [], (_, _) => foreign));
        Assert.Throws<ArgumentException>("logDensity", () =>
            new CustomDistribution("Vector", DistributionSupport.Real, [], (x, _) => x + Expr.Constant([1, 2])));
        Assert.Throws<ArgumentException>("logDensity", () =>
            new CustomDistribution("Sum", DistributionSupport.Real, [], (x, _) => Functions.Sum(x)));
        Assert.Throws<ArgumentException>("logDensity", () =>
            new CustomDistribution("Missing", DistributionSupport.Real, [], (_, _) => null!));
        Assert.Throws<ArgumentOutOfRangeException>("upper", () => DistributionSupport.Between(1, 1));
    }

    // The midpoint of one of the 2^32 equal subintervals is strictly inside the unit interval.
    private static double OpenUnit(IRandomSource rng) => (rng.NextUInt32() + 0.5) / (uint.MaxValue + 1.0);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ADrawOutsideTheInteriorFailsByName(double value)
    {
        var model = new Model();
        model.Parameter("p", new CustomDistribution("My uniform", DistributionSupport.Between(0, 1), [],
            (_, _) => 0, (_, _) => value));
        var error = Assert.Throws<ArithmeticException>(() => model.SamplePrior(1, 23, Token));
        Assert.Contains("My uniform", error.Message, StringComparison.Ordinal);
    }
}
