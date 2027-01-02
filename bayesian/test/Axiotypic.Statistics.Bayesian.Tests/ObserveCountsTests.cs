// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ObserveCountsTests
{
    private static readonly int[] s_counts = [0, 1, 2];

    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static NutsOptions Short => new(61) { Chains = 1, Warmup = 80, Draws = 100 };

    // The counts are the failures before the first success, with the success probability 1 / (1 + mean).
    private static CustomCountDistribution Geometric(Expr mean) =>
        new("Geometric", [mean], (counts, p) =>
            (Expr.Constant<int>(counts.Counts) * Functions.Log(p[0] / (1 + p[0]))) - Functions.Log(1 + p[0]),
            (p, rng) => new PoissonDistribution(new GammaDistribution(1, 1 / p[0]).Sample(rng)).Sample(rng), mean);

    private static CountDistribution Create(string name, Expr mean) => name switch
    {
        "Poisson" => new Poisson(mean),
        "NegativeBinomial" => new NegativeBinomial(mean, 2),
        _ => Geometric(mean),
    };

    // With a mean of 3 and the counts 0, 1 and 2, the probabilities are
    //   Poisson:            exp(-3) times 1, 3 and 9/2. Their product is 13.5 exp(-9).
    //   negative binomial:  (2/5)² times 1, 2 (3/5) and 3 (3/5)², which are 0.16, 0.192 and 0.1728.
    //   geometric:          1/4 times 1, 3/4 and (3/4)², which are 0.25, 0.1875 and 0.140625.
    // The slopes for the mean m are the sums of k/m - 1, k/m - (k + 2)/(m + 2) and k/m - (k + 1)/(m + 1).
    [Theory]
    [InlineData("Poisson", 13.5, -9, -2)]
    [InlineData("NegativeBinomial", 0.16 * 0.192 * 0.1728, 0, -0.8)]
    [InlineData("Geometric", 0.25 * 0.1875 * 0.140625, 0, -0.5)]
    public void TheDistributionAloneChoosesTheLikelihood(string name, double product, double logFactor, double slope)
    {
        var model = new Model();
        model.ObserveCounts("events", Create(name, model.FreeParameter("mean")), s_counts);
        var actual = Density.Evaluate(model, 3);
        Assert.Equal(Math.Log(product) + logFactor, actual[0], 1e-12);
        Assert.Equal(slope, actual[1], 1e-12);
    }

    [Theory]
    [InlineData("Poisson")]
    [InlineData("NegativeBinomial")]
    [InlineData("Geometric")]
    public void CountsAndAResponseGiveTheSameFitScoresAndPredictions(string name)
    {
        var model = Build((m, law) => m.ObserveCounts("events", law, s_counts));
        var reference = Build((m, law) => m.Observe("events", law, Response.Poisson(s_counts)));
        var fit = model.Sample(Short, cancellationToken: Token);
        var other = reference.Sample(Short, cancellationToken: Token);
        Assert.Equal(other["mean"].Draws(), fit["mean"].Draws());

        var terms = model.LogLikelihood(fit, "events", Token);
        var expected = reference.LogLikelihood(other, "events", Token);
        Assert.Equal(name, terms.Distribution);
        Assert.Equal(expected.Distribution, terms.Distribution);
        Assert.Equal(LikelihoodKind.Probability, terms.Kind);
        Assert.Equal(expected.Units, terms.Units);
        Assert.Equal(0, ModelComparison.Compare(expected.Loo(Token), terms.Loo(Token)).ElpdDifference);

        var means = model.PredictExpectedResponse(fit, Token)["events"];
        var simulated = model.Simulate(fit, 62, Token)["events"];
        var expectedCounts = reference.Simulate(other, 62, Token)["events"];
        for (var row = 0; row < s_counts.Length; row++)
        {
            Assert.Equal(fit["mean"].Draws(), means.Draws(row));
            Assert.Equal(expectedCounts.Draws(row), simulated.Draws(row));
            Assert.All(simulated.Draws(row), count => Assert.True(count >= 0 && double.IsInteger(count)));
        }

        Model Build(Action<Model, CountDistribution> observe)
        {
            var built = new Model();
            observe(built, Create(name, built.Parameter("mean", new Gamma(2, 1))));
            return built;
        }
    }

    [Fact]
    public void ScoresCompareWithAPoissonRegressionOfTheSameCountsOnly()
    {
        var design = new DesignMatrixBuilder(s_counts.Length).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Poisson(s_counts), Link.Log);
        var regression = new Model();
        regression.Observe("events", spec, regression.Coefficients("beta", design.Schema, new Normal(0, 1)));
        var score = regression.LogLikelihood(regression.Sample(Short, cancellationToken: Token), "events", Token);
        Assert.Equal("Poisson", score.Distribution);

        Assert.True(double.IsFinite(ModelComparison.Compare(score.Loo(Token), Score([0, 1, 2])).ElpdDifference));
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(score.Loo(Token), Score([0, 1, 3])));

        static PredictiveScore Score(ReadOnlySpan<int> counts)
        {
            var model = new Model();
            model.ObserveCounts("events", new NegativeBinomial(model.Parameter("mean", new Gamma(2, 1)), 2), counts);
            return model.LogLikelihood(model.Sample(Short, cancellationToken: Token), "events", Token).Loo(Token);
        }
    }

    [Theory]
    [InlineData("Poisson")]
    [InlineData("NegativeBinomial")]
    [InlineData("Geometric")]
    public void AScopeQualifiesTheNameAndAnUpdateAddsTheSameEvidence(string name)
    {
        var model = new Model();
        var desk = model.Scope("desk");
        desk.ObserveCounts("calls", Create(name, desk.Parameter("mean", new Gamma(2, 1))), s_counts);
        var fit = model.Sample(Short, cancellationToken: Token);
        Assert.Equal(s_counts.Length, model.LogLikelihood(fit, "desk.calls", Token).Units.Count);

        int[] more = [4, 0];
        var actual = Update((batch, law) => batch.ObserveCounts("more", law, more));
        var expected = Update((batch, law) => batch.Observe("more", law, Response.Poisson(more)));
        Assert.Equal(expected.Mean, actual.Mean);
        Assert.Equal(expected.Predicted, actual.Predicted);

        // Without the new counts the weighted mean would stay as it was.
        Assert.NotEqual(fit["desk.mean"].Summary().Mean, actual.Mean);

        (double Mean, double[] Predicted) Update(Action<UpdateModel, CountDistribution> observe)
        {
            var batch = fit.BeginUpdate();
            observe(batch, Create(name, batch.Retain("desk.mean")));
            var updated = batch.Update(cancellationToken: Token);
            return (updated["desk.mean"].Summary().Mean, batch.Simulate(updated, 63, Token)["more"].Draws(1));
        }
    }

    [Fact]
    public void RefusedCountsLeaveEachModelUnchanged()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Gamma(2, 1));
        var law = new NegativeBinomial(mean, 2);
        var scope = model.Scope("desk");
        var fit = model.SamplePrior(20, 64, Token);
        var batch = fit.BeginUpdate();
        var fitted = new NegativeBinomial(batch.Retain("mean"), 2);
        var before = Density.Evaluate(model, 0.5);

        Refuses(counts => model.ObserveCounts("events", law, counts));
        Refuses(counts => scope.ObserveCounts("events", law, counts));
        Refuses(counts => batch.ObserveCounts("events", fitted, counts));
        Assert.Throws<ArgumentNullException>("distribution", () => model.ObserveCounts("events", null!, [1]));
        Assert.Throws<ArgumentException>("distribution", () =>
            model.ObserveCounts("events", new Poisson(mean * Expr.Constant([1.0, 2])), [1, 0, 2]));
        Assert.Equal(before, Density.Evaluate(model, 0.5));

        // A refused call does not reserve the name.
        model.ObserveCounts("events", law, [1]);
        scope.ObserveCounts("events", law, [1]);
        batch.ObserveCounts("events", fitted, [1]);
        Assert.Throws<ArgumentException>(() => model.ObserveCounts("events", law, [1]));

        static void Refuses(Action<int[]> observe)
        {
            Assert.Throws<ArgumentOutOfRangeException>("counts", () => observe([]));
            var error = Assert.Throws<ArgumentException>("counts", () => observe([2, -1]));
            Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("Poisson")]
    [InlineData("NegativeBinomial")]
    [InlineData("Geometric")]
    public void ChangingTheArrayAfterwardsDoesNotChangeTheModel(string name)
    {
        int[] counts = [.. s_counts];
        var model = new Model();
        var mean = model.Parameter("mean", new Gamma(2, 1));
        model.ObserveCounts("events", Create(name, mean), counts);
        model.Scope("desk").ObserveCounts("events", Create(name, mean), counts);
        var expected = Density.Evaluate(model, 0.5);
        var fit = model.Sample(Short, cancellationToken: Token);
        var batch = fit.BeginUpdate();
        batch.ObserveCounts("more", Create(name, batch.Retain("mean")), counts);
        var unchanged = fit.BeginUpdate();
        unchanged.ObserveCounts("more", Create(name, unchanged.Retain("mean")), s_counts);

        Array.Fill(counts, 50);
        Assert.Equal(expected, Density.Evaluate(model, 0.5));
        Assert.Equal(unchanged.Update(cancellationToken: Token)["mean"].Summary().Mean,
            batch.Update(cancellationToken: Token)["mean"].Summary().Mean);
    }
}
