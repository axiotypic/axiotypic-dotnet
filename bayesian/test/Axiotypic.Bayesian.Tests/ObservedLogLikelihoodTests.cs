// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Checks log likelihoods that a caller writes for each observation, with a zero-inflated Poisson model.</summary>
public sealed class ObservedLogLikelihoodTests
{
    // Invented numbers of fish that 20 groups of visitors caught. Some groups did not fish.
    private static readonly int[] s_caught = [0, 3, 0, 2, 5, 0, 0, 1, 4, 0, 2, 0, 3, 0, 6, 0, 1, 0, 2, 0];
    private static readonly NutsOptions s_options = new(12) { Chains = 2, Warmup = 200, Draws = 300 };

    [Fact]
    public void AZeroInflatedPoissonModelHasTheExpectedDensityAndLogLikelihoods()
    {
        var token = TestContext.Current.CancellationToken;
        var model = ZeroInflated("fish");
        var target = model.Compile();
        foreach (var point in new double[][] { [0.3, 0.5], [-1.2, 1.4], [2, -0.7] })
        {
            var share = 1 / (1 + Math.Exp(-point[0]));
            // A Beta(2, 2) prior with its change of variables, and a standard normal prior.
            var prior = Math.Log(6) + (2 * Math.Log(share)) + (2 * Math.Log(1 - share))
                - (0.5 * point[1] * point[1]) - (0.5 * Math.Log(2 * Math.PI));
            var expected = prior + s_caught.Sum(count => LogProbability(count, share, Math.Exp(point[1])));
            Assert.Equal(expected, target.Evaluate(point, new double[2]), 11);
            GraphTests.CheckGradient(target, point);
        }

        var fit = model.Sample(s_options, cancellationToken: token);
        var log = model.LogLikelihood(fit, "fish", token);
        Assert.Equal(LikelihoodKind.Probability, log.Kind);
        Assert.Equal("Custom", log.Distribution);
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            var share = fit["idle"].ChainValues(1)[draw, 0];
            var rate = Math.Exp(fit["logRate"].ChainValues(1)[draw, 0]);
            for (var row = 0; row < s_caught.Length; row++)
            {
                Assert.Equal(LogProbability(s_caught[row], share, rate), log.AsTensorSpan()[1, draw, row], 11);
            }
        }
    }

    [Fact]
    public void TheScoreComparesWithAPoissonModelOfTheSameCounts()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", new double[s_caught.Length]).Build();
        var plain = new Model();
        plain.Observe("fish", new RegressionSpec(design, Response.Poisson(s_caught), Link.Log),
            plain.Coefficients("beta", design.Schema, new Normal(0, 1)));
        var reference = plain.LogLikelihood(plain.Sample(s_options, cancellationToken: token), "fish", token).Loo(token);
        var model = ZeroInflated("fish");
        var score = model.LogLikelihood(model.Sample(s_options, cancellationToken: token), "fish", token).Loo(token);
        Assert.True(ModelComparison.Compare(reference, score).ElpdDifference > 0);

        // The same terms called densities cannot be compared, and neither can other counts.
        var density = ZeroInflated("fish", LikelihoodKind.Density);
        var other = density.LogLikelihood(density.Sample(s_options, cancellationToken: token), "fish", token).Loo(token);
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(reference, other));
        var changed = ZeroInflated("fish", observed: [.. s_caught.Reverse()]);
        var last = changed.LogLikelihood(changed.Sample(s_options, cancellationToken: token), "fish", token).Loo(token);
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(reference, last));
    }

    [Fact]
    public void PriorDrawsWorkButASimulationFailsByName()
    {
        var token = TestContext.Current.CancellationToken;
        var model = ZeroInflated("fish");
        model.Deterministic("active", 1 - model.Parameter("other", new Beta(1, 1)));
        var prior = model.SamplePrior(50, 3, token);
        Assert.All(prior["idle"].Draws(), share => Assert.InRange(share, 0, 1));
        var error = Assert.Throws<InvalidOperationException>(() => model.Simulate(prior, 4, token));
        Assert.Contains("only the log likelihoods of 'fish'", error.Message, StringComparison.Ordinal);
        var means = model.Predict(prior, token);
        Assert.Equal(["active"], means.Variables.Select(variable => variable.Name));
        Assert.Contains("'fish'", Assert.Throws<InvalidOperationException>(() => means["fish"]).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AScopeAndAnUpdateAcceptLogLikelihoods()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var scope = model.Scope("lake");
        var idle = scope.Parameter("idle", new Beta(2, 2));
        var logRate = scope.Parameter("logRate", new Normal(0, 1));
        scope.ObserveLogLikelihoods<int>("fish", Terms(idle, logRate), LikelihoodKind.Probability, s_caught);
        double[] point = [0.3, 0.5];
        Assert.Equal(ZeroInflated("fish").Compile().Evaluate(point, new double[2]),
            model.Compile().Evaluate(point, new double[2]));
        var fit = model.Sample(s_options, cancellationToken: token);
        Assert.Equal("lake.fish", model.LogLikelihood(fit, "lake.fish", token).Name);

        var source = new Model();
        source.Parameter("idle", new Beta(2, 2));
        source.Parameter("logRate", new Normal(0, 1));
        var draws = source.SamplePrior(200, 8, token);
        var batch = draws.BeginUpdate();
        batch.ObserveLogLikelihoods<int>("fish", Terms(batch.Retain("idle"), batch.Retain("logRate")),
            LikelihoodKind.Probability, s_caught);
        var updated = batch.Update(smooth: false, cancellationToken: token);
        var expected = draws["idle"].Draws().Zip(draws["logRate"].Draws(), (share, log) =>
            Math.Exp(s_caught.Sum(count => LogProbability(count, share, Math.Exp(log))))).ToArray();
        var actual = updated.Weights();
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i] / expected.Sum(), actual[i] / actual.Sum(), 12);
        }

        Assert.Throws<InvalidOperationException>(() => batch.Simulate(updated, 1, token));
    }

    [Fact]
    public void AWrongDeclarationLeavesTheModelUnchanged()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var foreign = new Model().Parameter("x", new Normal(0, 1));
        var before = model.Compile().Evaluate([0.4], new double[1]);
        double[] two = [1, 2];
        var terms = x * Expr.Constant(two);
        Assert.Throws<ArgumentException>("logLikelihoods", () => Observe(Functions.Sum(terms), two));
        Assert.Throws<ArgumentException>("logLikelihoods", () => Observe(foreign * Expr.Constant(two), two));
        Assert.Throws<ArgumentNullException>("logLikelihoods", () => Observe(null!, two));
        Assert.Throws<ArgumentException>("observed", () => Observe(terms, [1, double.NaN]));
        Assert.Throws<ArgumentException>("observed", () => Observe(terms, []));
        Assert.Throws<ArgumentOutOfRangeException>("kind", () => Observe(terms, two, (LikelihoodKind)7));
        Assert.Throws<ArgumentException>("name", () => Observe(terms, two, name: "x"));
        Assert.Equal(before, model.Compile().Evaluate([0.4], new double[1]));

        void Observe(Expr logLikelihoods, double[] observed, LikelihoodKind kind = LikelihoodKind.Density, string name = "y") =>
            model.ObserveLogLikelihoods<double>(name, logLikelihoods, kind, observed);
    }

    private static Model ZeroInflated(string name, LikelihoodKind kind = LikelihoodKind.Probability, int[]? observed = null)
    {
        var model = new Model();
        var idle = model.Parameter("idle", new Beta(2, 2));
        var logRate = model.Parameter("logRate", new Normal(0, 1));
        model.ObserveLogLikelihoods<int>(name, Terms(idle, logRate, observed), kind, observed ?? s_caught);
        return model;
    }

    // The README has the same terms. The logarithm of zero marks a group that caught something, so it was not idle.
    private static Expr Terms(Expr idle, Expr logRate, int[]? observed = null)
    {
        var caught = observed ?? s_caught;
        var response = Response.Poisson(caught);
        var counts = Expr.Constant<int>(caught);
        var logFactorials = Expr.Constant([.. Enumerable.Range(0, caught.Length).Select(response.LogFactorial)]);
        var isZero = Expr.Constant([.. caught.Select(count => count == 0 ? 1.0 : 0)]);
        var fished = Functions.Log(1 - idle) + (counts * logRate) - Functions.Exp(logRate) - logFactorials;
        return Functions.LogAddExp(Functions.Log(idle * isZero), fished);
    }

    // The probability with scalars and no logarithm of a sum.
    private static double LogProbability(int count, double idle, double rate)
    {
        var poisson = Math.Exp(-rate) * Math.Pow(rate, count);
        for (var i = 2; i <= count; i++)
        {
            poisson /= i;
        }

        return Math.Log((count == 0 ? idle : 0) + ((1 - idle) * poisson));
    }
}
