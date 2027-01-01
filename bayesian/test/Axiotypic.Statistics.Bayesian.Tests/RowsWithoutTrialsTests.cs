// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class RowsWithoutTrialsTests
{
    // The first row has no trials, so a value that is calculated once for all rows cannot depend on it.
    private static readonly int[] s_hits = [0, 3, 0, 9, 0, 0];
    private static readonly int[] s_trials = [0, 5, 0, 9, 4, 0];
    private static readonly int[] s_kept = [1, 3, 4];

    public static TheoryData<string> Forms => ["probability", "log odds", "logarithm", "beta-binomial"];

    [Theory]
    [MemberData(nameof(Forms))]
    public void TheyChangeNeitherTheDensityNorTheGradient(string form)
    {
        double[] position = [-0.7, -1.3, -0.2, -2.1, -0.9, -0.4];
        double[] kept = [.. s_kept.Select(i => position[i])];
        var all = Evaluate(form, s_hits, s_trials, position);
        var some = Evaluate(form, [3, 9, 0], [5, 9, 4], kept);
        Assert.Equal(some.Density, all.Density, 1e-13);
        for (var i = 0; i < position.Length; i++)
        {
            var row = Array.IndexOf(s_kept, i);
            Assert.Equal(row < 0 ? 0 : some.Gradient[row], all.Gradient[i]);
        }

        // One value for all rows takes another path.
        all = Evaluate(form, s_hits, s_trials, [-0.7]);
        some = Evaluate(form, [3, 9, 0], [5, 9, 4], [-0.7]);
        Assert.Equal(some.Density, all.Density, 1e-13);
        Assert.Equal(some.Gradient[0], all.Gradient[0], 1e-13);
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void TheirLogProbabilityAndScoresAreExactlyZero(string form)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(-1, 0.2), new Dimension("row", s_hits.Length));
        model.Observe("hits", Distribution(form, x), Response.Binomial(s_hits, s_trials));
        var fit = model.Sample(new NutsOptions(5) { Chains = 2, Warmup = 100, Draws = 100 }, cancellationToken: token);
        var likelihood = model.LogLikelihood(fit, "hits", token);
        var values = likelihood.AsTensorSpan();
        var (loo, waic) = (likelihood.Loo(token), likelihood.Waic(token));
        for (var i = 0; i < s_hits.Length; i++)
        {
            if (s_trials[i] != 0)
            {
                Assert.NotEqual(0, loo.Pointwise[i].Elpd);
                continue;
            }

            for (var d = 0; d < 200; d++)
            {
                Assert.Equal(0, values[d / 100, d % 100, i]);
            }

            Assert.Equal(new PointwiseScore(i, 0, 0, double.NegativeInfinity, false), loo.Pointwise[i]);
            Assert.Equal(new PointwiseScore(i, 0, 0, null, false), waic.Pointwise[i]);
        }

        Assert.Equal(s_kept.Sum(i => loo.Pointwise[i].Elpd), loo.Elpd, 1e-12);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(0.3, 0)]
    [InlineData(-0.5, double.NegativeInfinity)]
    [InlineData(1.5, double.NegativeInfinity)]
    public void TheyStillNeedAProbability(double probability, double density)
    {
        var model = new Model();
        model.Observe("hits", new Binomial(model.FreeParameter("p")), Response.Binomial([0], [0]));
        var gradient = new double[1];
        Assert.Equal(density, model.Compile().Evaluate([probability], gradient));
        Assert.Equal(density == 0 ? 0 : double.NaN, gradient[0]);
        if (probability > 0)
        {
            Assert.Equal(density, Evaluate("logarithm", [0], [0], [Math.Log(probability)]).Density);
        }
    }

    [Theory]
    [InlineData(0, double.NegativeInfinity)]
    [InlineData(-1, double.NegativeInfinity)]
    [InlineData(1e-300, 0)]
    [InlineData(1e300, 0)]
    public void TheyStillNeedPositiveShapes(double shape, double density)
    {
        var model = new Model();
        model.Observe("hits", new BetaBinomial(model.FreeParameter("x"), 2), Response.Binomial([0], [0]));
        var gradient = new double[1];
        Assert.Equal(density, model.Compile().Evaluate([shape], gradient));
        Assert.Equal(density == 0 ? 0 : double.NaN, gradient[0]);
    }

    [Theory]
    [InlineData("log gamma shape")]
    [InlineData("log gamma odds")]
    public void AnInfiniteLogGammaDerivativeContributesNothingWithoutTrials(string form)
    {
        // Log gamma is finite at the first input, but its derivative overflows.
        var all = Evaluate(form, [0, 1], [0, 2], [1e-310, 0.5]);
        var kept = Evaluate(form, [1], [2], [0.5]);
        Assert.True(double.IsFinite(all.Density));
        Assert.Equal(kept.Density, all.Density, 1e-13);
        Assert.Equal(0, all.Gradient[0]);
        Assert.Equal(kept.Gradient[0], all.Gradient[1], 1e-13);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1e-200)]
    public void AnInfiniteUpstreamDerivativeContributesNothingWithoutTrials(double shape)
    {
        // The log probability is zero for every shape, but the derivative of the quotient with respect to it overflows.
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(new BetaBinomial(x, 2).LogProbabilities(Response.Binomial([0], [0])) / 1e-310);
        var gradient = new double[1];
        Assert.Equal(0, model.Compile().Evaluate([shape], gradient));
        Assert.Equal(0, gradient[0]);
    }

    [Fact]
    public void SimulationsGiveZeroEvenForTinyBetaShapes()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        var distribution = new BetaBinomial(1e-310, 1e-310);
        model.Observe("hits", distribution, Response.Binomial([0], [0]));
        model.Outcome("future", distribution, [0]);
        var draws = model.SamplePrior(1, 3, token);
        var simulated = model.Simulate(draws, 4, token);
        Assert.Equal(0, Assert.Single(simulated["hits"].Draws()));
        Assert.Equal(0, Assert.Single(simulated["future"].Draws()));
    }

    [Fact]
    public void TheyHaveNoSuccessesInPredictionsAndSimulations()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var rate = model.Parameter("rate", new Beta(2, 2));
        model.Observe("hits", new Binomial(rate), Response.Binomial(s_hits, s_trials));
        model.Outcome("same", new Binomial(rate), [0, 40]);
        model.Outcome("varied", new BetaBinomial(rate * 5, (1 - rate) * 5), [0, 40]);
        var draws = model.SamplePrior(50, 3, token);
        var (expected, simulated) = (model.PredictExpectedResponse(draws, token), model.Simulate(draws, 4, token));
        foreach (var name in new[] { "hits", "same", "varied" })
        {
            Assert.All(expected[name].Draws(0), x => Assert.Equal(0, x));
            Assert.All(simulated[name].Draws(0), x => Assert.Equal(0, x));
            Assert.All(expected[name].Draws(1), x => Assert.True(x > 0));
            Assert.Contains(simulated[name].Draws(1), x => x > 0);
        }

        Assert.Throws<ArgumentException>("trials", () => model.Outcome("other", new Binomial(rate), [0, -1]));
    }

    [Fact]
    public void ARegressionAndAnUpdateAcceptThem()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [-1d, 0, 1, 2, 3, 4]).Build();
        var spec = new RegressionSpec(design, Response.Binomial(s_hits, s_trials), Link.Logit);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("hits", spec, beta);
        model.Outcome("next", spec, design, beta, trials: [0, 1, 2, 3, 4, 0]);
        var other = new Model();
        var rows = spec.SelectRows(s_kept);
        other.Observe("hits", rows, other.Coefficients("beta", design.Schema, new Normal(0, 1)));
        double[] position = [0.4, -0.3];
        var (all, some) = (new double[2], new double[2]);
        Assert.Equal(other.Compile().Evaluate(position, some), model.Compile().Evaluate(position, all), 1e-13);
        Assert.Equal(some[0], all[0], 1e-13);
        Assert.Equal(some[1], all[1], 1e-13);
        var draws = model.SamplePrior(20, 3, token);
        Assert.All(model.Simulate(draws, 4, token)["next"].Draws(5), x => Assert.Equal(0, x));

        // Every draw keeps its weight if the new row has no trials.
        var batch = draws.BeginUpdate();
        batch.Observe("more", new Binomial(Functions.Logistic(Functions.Gather(batch.Retain("beta"), [0]))),
            Response.Binomial([0], [0]));
        Assert.Equal(draws["beta"].Summary(0, 0.9, token).Mean,
            batch.Update(cancellationToken: token)["beta"].Summary(0, 0.9, token).Mean, 1e-14);
    }

    [Fact]
    public void AChainOfBetaBinomialsGivesTheDirichletMultinomial()
    {
        // Each category takes its share of the trials that the earlier ones left, which can be none.
        int[][] table = [[3, 4, 2, 1], [10, 0, 0, 0], [0, 0, 5, 2], [0, 0, 0, 0], [1, 7, 0, 9]];
        double[] shapes = [1.95, 2.6, 1.3, 0.65];
        var model = new Model();
        var alpha = Array.ConvertAll([0, 1, 2, 3], j => model.FreeParameter($"alpha{j}"));
        for (var j = 0; j < 3; j++)
        {
            var rest = alpha[(j + 1)..].Aggregate((a, b) => a + b);
            model.Observe($"category{j}", new BetaBinomial(alpha[j], rest),
                Response.Binomial([.. table.Select(row => row[j])], [.. table.Select(row => row[j..].Sum())]));
        }

        // The probability of a row is n! / (A)ₙ times the product of (αⱼ)ₖ / k!, where (x)ₙ is x (x + 1) … (x + n − 1).
        var expected = table.Sum(row => LogRising(1, row.Sum()) - LogRising(shapes.Sum(), row.Sum())
            + row.Zip(shapes, (count, shape) => LogRising(shape, count) - LogRising(1, count)).Sum());
        Assert.Equal(expected, model.Compile().Evaluate(shapes, new double[4]), 1e-12);
        GraphTests.CheckGradient(model.Compile(), shapes);

        static double LogRising(double x, int count) => Enumerable.Range(0, count).Sum(i => Math.Log(x + i));
    }

    private static (double Density, double[] Gradient) Evaluate(string form, int[] hits, int[] trials, double[] position)
    {
        var model = new Model();
        var x = model.FreeParameter("x", position.Length == 1 ? null : new Dimension("row", position.Length));
        model.Observe("hits", Distribution(form, x), Response.Binomial(hits, trials));
        var gradient = new double[position.Length];
        return (model.Compile().Evaluate(position, gradient), gradient);
    }

    private static SuccessDistribution Distribution(string form, Expr x) => form switch
    {
        // Half of exp(x) hides the logarithm, so the density uses the probability itself.
        "probability" => new Binomial(0.5 * Functions.Exp(x)),
        "log odds" => new Binomial(Functions.Logistic(x)),
        "logarithm" => new Binomial(Functions.Exp(x)),
        "log gamma shape" => new BetaBinomial(Functions.LogGamma(x), 2),
        "log gamma odds" => new Binomial(Functions.Logistic(Functions.LogGamma(x))),
        _ => new BetaBinomial(Functions.Exp(x), 0.3 * Functions.Exp(-x)),
    };
}
