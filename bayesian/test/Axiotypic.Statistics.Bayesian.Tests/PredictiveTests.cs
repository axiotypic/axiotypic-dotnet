// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class PredictiveTests
{
    [Fact]
    public void PriorsUseDeclaredDependenciesAndIgnoreAllObservations()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var location = model.Parameter("mu", new Normal(3, 2));
        var scale = model.Parameter("sigma", new HalfNormal(0.5));
        var groups = new Dimension("group", 2);
        var effects = model.Parameter("effect", new Normal(location, scale), groups);
        model.Deterministic("logSigma", Functions.Log(scale));
        var earlier = model.Compile();
        model.Observe("y", new Normal(Functions.Gather(effects, [1, 0, 1]), scale), [90d, -90, 90]);
        var draws = model.SamplePrior(64, 812, token);
        Assert.Equal(1, draws.Chains);
        Assert.Equal(64, draws.Draws);
        Assert.Same(groups, draws["effect"].Dimension);
        Assert.Equal(earlier.SamplePrior(64, 812, token)["effect"].Draws(1), draws["effect"].Draws(1));
        var expected = model.PredictExpectedResponse(draws, token);
        Assert.Equal(draws["logSigma"].Draws(), expected["logSigma"].Draws());
        Assert.Equal(draws["effect"].Draws(1), expected["y"].Draws(0));
        Assert.Equal(draws["effect"].Draws(0), expected["y"].Draws(1));
        Assert.Equal(expected["y"].Draws(0), expected["y"].Draws(2));
        var reference = InferenceStreams.Create(812, InferenceOperation.Prior, 0, 0);
        for (var i = 0; i < draws.Draws; i++)
        {
            var mu = Math.FusedMultiplyAdd(2, NormalDistribution.Standard.Sample(reference), 3);
            var sd = Math.Exp(Math.Log(Math.Abs(0.5 * NormalDistribution.Standard.Sample(reference))));
            Assert.Equal(mu, draws["mu"].ChainValues(0)[i, 0]);
            Assert.Equal(sd, draws["sigma"].ChainValues(0)[i, 0]);
            for (var j = 0; j < groups.Length; j++)
            {
                var value = Math.FusedMultiplyAdd(sd, NormalDistribution.Standard.Sample(reference), mu);
                Assert.Equal(value, draws["effect"].ChainValues(0)[i, j]);
            }
        }

        Assert.Throws<InvalidOperationException>(() => earlier.Simulate(draws, 10, token));
    }

    [Fact]
    public void AnOutcomeThatOverflowsNamesItsDraw()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Outcome("future", new Normal(Functions.Exp(1000 * x), 1), 1);
        var draws = model.SamplePrior(40, 3, token);

        // The exponential function overflows above 709.78.
        var first = Array.FindIndex(draws["x"].Draws(), value => value > 0.70979);
        Assert.InRange(first, 1, 39);
        var error = Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(draws, token));
        Assert.Equal($"The mean of 'future' does not exist or is not finite at chain 0, draw {first}.", error.Message);
        error = Assert.Throws<ArithmeticException>(() => model.Simulate(draws, 5, token));
        Assert.Equal($"Invalid 'future' at chain 0, draw {first}.", error.Message);
    }

    [Fact]
    public void AnOutcomeTooLargeForAnArrayNamesItself()
    {
        var model = new Model();
        model.Outcome("wide", new Normal(model.Parameter("mu", new Normal(0, 1)), 1), 1_000_000);
        var draws = model.SamplePrior(3000, 1, TestContext.Current.CancellationToken);
        var error = Assert.Throws<OverflowException>(() => model.Simulate(draws, 2, TestContext.Current.CancellationToken));
        Assert.Contains("'wide' has 1000000 values and 3000 draws", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ScalarGaussianBroadcastsWithSharedUncertaintyAndIndependentNoise()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(3, 2));
        model.Observe("y", new Normal(mu, 1), [4d, 3, 2]);
        var prior = model.SamplePrior(20000, 673, token);
        var predicted = model.PredictExpectedResponse(prior, token);
        var repeated = model.Simulate(prior, 673, token);
        Assert.Same(prior, repeated.Source);
        Assert.Null(predicted.Seed);
        Assert.Equal(673UL, repeated.Seed);
        Assert.Equal(3, repeated["y"].Length);
        Assert.Equal(prior["mu"].Draws(), predicted["y"].Draws(2));
        Assert.Equal(repeated["y"].Draws(1), model.Simulate(prior, 673, token)["y"].Draws(1));
        var y = repeated["y"].Draws(0);
        var other = repeated["y"].Draws(1);
        // Marginal variance 4 + 1. Differencing cancels mu and leaves two independent errors.
        Assert.InRange(y.Average(), 2.94, 3.06);
        Assert.InRange(Stats.Variance<double>(y), 4.75, 5.25);
        Assert.InRange(Stats.Variance<double>(y.Zip(other, (a, b) => a - b).ToArray()), 1.9, 2.1);
    }

    [Fact]
    public void GroupedPredictionRecoversTheBetaBinomialVarianceAndKeepsPairedDraws()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Binomial([3, 7], 10), Link.Logit);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var x = beta.Values;
        // Replace the standard normal kernel by Beta(2,2) on p with the logit Jacobian.
        model.AddLogDensity(0.5 * x * x + 2 * (Functions.LogLogistic(x) + Functions.Log1mLogistic(x)));
        model.Observe("hits", spec, beta);
        model.Deterministic("p", Functions.Logistic(x));
        var target = model.Compile();
        var settings = new NutsOptions(207) { Chains = 4, Warmup = 400, Draws = 4000 };
        var fit = target.Sample(settings, cancellationToken: token);
        int[] trials = [20];
        model.Outcome("future", spec, design.Schema.Transform(1), beta, trials: trials);
        trials[0] = 1;
        var expected = model.PredictExpectedResponse(fit.Keep("beta"), token);
        var repeated = model.Simulate(fit, 207, token);
        Assert.Equal(fit["p"].Draws(), expected["p"].Draws());
        Assert.Equal(fit.Weights(), repeated.Weights());
        Assert.Equal(fit.Chains, repeated.Chains);
        Assert.Equal(fit.Draws, repeated.Draws);
        Assert.Equal(1, repeated["future"].Length);
        Assert.Equal(2, repeated["hits"].Length);
        var counts = new double[fit.Chains * fit.Draws];
        repeated["future"].CopyDrawsTo(new TensorSpan<double>(counts, [fit.Chains, fit.Draws, 1]));
        for (var c = 0; c < fit.Chains; c++)
        {
            var rng = InferenceStreams.Create(207, InferenceOperation.Predict, 0, c);
            for (var d = 0; d < fit.Draws; d++)
            {
                var p = fit.GetDraw(c, d)["p"];
                Assert.Equal(20 * p, expected["future"].ChainValues(c)[d, 0]);
                Assert.Equal(rng.NextBinomial(10, p), repeated["hits"].ChainValues(c)[d, 0]);
                Assert.Equal(rng.NextBinomial(10, p), repeated["hits"].ChainValues(c)[d, 1]);
                Assert.Equal(rng.NextBinomial(20, p), counts[c * fit.Draws + d]);
            }
        }

        // p | y ~ Beta(12,12). Var(20p) = 4 and E[20p(1-p)] = 4.8.
        Assert.InRange(Stats.Variance<double>(expected["future"].Draws()), 3.5, 4.5);
        Assert.InRange(Stats.Variance<double>(counts), 8.1, 9.5);
        Assert.Throws<ArgumentException>(() => model.Simulate(fit.Keep("p"), 1, token));
        Assert.Throws<ArgumentException>(() => model.Outcome("invalid", spec, design.Schema.Transform(1), beta));
        Assert.Throws<InvalidOperationException>(() => target.SamplePrior(1, 5, token));
    }

    [Fact]
    public void NewRowsRequireTrainingSchemaAndFreshExposureAndLeaveTheFitUntouched()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Poisson([1, 4]), Link.Log, Offset.LogExposure([1d, 2]));
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 0.3));
        model.Observe("events", spec, beta);
        var options = new NutsOptions(123) { Chains = 2, Draws = 60, Warmup = 100 };
        var fit = model.Sample(options, cancellationToken: token);
        var rows = design.Schema.Transform(1);
        Assert.Throws<ArgumentException>(() => model.Outcome("new", spec, rows, beta));
        Assert.Throws<ArgumentException>(() => model.Outcome("new", spec, rows, beta, Offset.Fixed([1d])));
        Assert.Throws<ArgumentException>(() => model.Outcome("new", spec,
            new DesignMatrixBuilder(1).Intercept().Build(), beta, Offset.LogExposure([4d])));
        model.Outcome("new", spec, rows, beta, Offset.LogExposure([4d]));
        var expected = model.PredictExpectedResponse(fit, token);
        var simulated = model.Simulate(fit, 123, token);
        Assert.Same(design.Schema, model.SamplePrior(1, 123, token)["beta"].Schema);
        for (var c = 0; c < fit.Chains; c++)
        {
            var rng = InferenceStreams.Create(123, InferenceOperation.Predict, 0, c);
            for (var d = 0; d < fit.Draws; d++)
            {
                var rate = Math.Exp(fit.GetDraw(c, d)["beta"]);
                // The model evaluates exp(beta + log(4)). Allow for rounding the logarithm, the sum
                // and both exponentials, even when the answers straddle a decimal rounding boundary.
                var mean = rate * 4;
                Assert.Equal(mean, expected["new"].ChainValues(c)[d, 0], 8 * (Math.BitIncrement(mean) - mean));
                Assert.Equal(rng.NextPoisson(rate), simulated["events"].ChainValues(c)[d, 0]);
                Assert.Equal(rng.NextPoisson(rate * 2), simulated["events"].ChainValues(c)[d, 1]);
                Assert.Equal(rng.NextPoisson(rate * 4), simulated["new"].ChainValues(c)[d, 0]);
            }
        }

        var replay = model.Sample(options with { MaxDegreeOfParallelism = 1 }, cancellationToken: token);
        Assert.Equal(fit["beta"].Draws(), replay["beta"].Draws());
    }

    [Fact]
    public void NewGaussianObservationAddsTheKnownConditionalVariance()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 4, 4]), Link.Identity);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("value", spec, beta, 1);
        var data = new DataFrame();
        data.Add(Series.Create([2d], name: "x"));
        var rows = design.Schema.Transform(data);
        model.Outcome("next", spec, rows, beta, standardDeviation: 1);
        var compiled = model.Compile();
        var fit = compiled.Sample(new NutsOptions(411) { Chains = 4, Warmup = 400, Draws = 4000 },
            cancellationToken: token);
        var means = compiled.PredictExpectedResponse(fit, token)["next"].Draws();
        var values = compiled.Simulate(fit, 17, token)["next"].Draws();
        // Posterior precision diag(4,3), mean (9/4,1). Evaluate the row (1,2).
        Assert.InRange(Math.Abs(means.Average() - 17.0 / 4), 0, 0.1);
        Assert.InRange(Math.Abs(Stats.Variance<double>(means) - 19.0 / 12), 0, 0.2);
        Assert.InRange(Math.Abs(Stats.Variance<double>(values) - 31.0 / 12), 0, 0.25);
    }

    [Fact]
    public void ExtremePredictorsGiveExactEndpointsOrAnExplicitOverflow()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var trials = new RegressionSpec(design, Response.Binomial([0, 2], 2), Link.Logit,
            Offset.Fixed([-1000d, 1000]));
        model.Observe("hits", trials, beta);
        var prior = model.SamplePrior(3, 132, token);
        var y = model.Simulate(prior, 47, token)["hits"];
        Assert.Equal([0d, 0, 0], y.Draws(0));
        Assert.Equal([2d, 2, 2], y.Draws(1));

        var events = new RegressionSpec(design, Response.Poisson([0, 1]), Link.Log, Offset.Fixed([-1000d, 40]));
        model.Observe("events", events, beta);
        Assert.Equal([0d, 0, 0], model.PredictExpectedResponse(prior, token)["events"].Draws(0));
        Assert.Throws<OverflowException>(() => model.Simulate(prior, 47, token));
    }

    [Fact]
    public void InvalidLawsAndUnrelatedDrawsAreRejectedWithoutPartialResults()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var prior = model.SamplePrior(2, 1, token);
        model.Outcome("y", new Normal(x, x - x), 1);
        Assert.Throws<ArithmeticException>(() => model.Simulate(prior, 1, token));
        Assert.Throws<ArgumentOutOfRangeException>(() => model.SamplePrior(0, 1, token));
        var other = new Model();
        var free = other.FreeParameter("x");
        other.Observe("y", new Normal(free, 1), [1d]);
        Assert.Throws<ArgumentException>(() => other.PredictExpectedResponse(prior, token));
        Assert.Throws<InvalidOperationException>(() => other.SamplePrior(2, 1, token));
        var canceled = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => model.SamplePrior(2, 1, canceled));
        Assert.Throws<OperationCanceledException>(() => model.Simulate(prior, 1, canceled));
    }
}
