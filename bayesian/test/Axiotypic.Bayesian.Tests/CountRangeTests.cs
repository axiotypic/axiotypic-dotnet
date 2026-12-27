// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

public sealed class CountRangeTests
{
    [Fact]
    public void AReportingRuleIncludesBothLimitsAndOnlyWholeCounts()
    {
        var range = new CountRange(1, 9);
        Assert.True(range.Contains(1));
        Assert.True(range.Contains(9));
        Assert.False(range.Contains(0));
        Assert.False(range.Contains(10));
        Assert.False(range.Contains(3.5));
        Assert.False(range.Contains(double.NaN));
        Assert.Equal(new CountRange(0), default(CountRange));
        Assert.Equal(new CountRange(5), new CountRange(5, 5));
        Assert.Throws<ArgumentOutOfRangeException>("count", () => new CountRange(-1));
        Assert.Throws<ArgumentOutOfRangeException>("lower", () => new CountRange(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("upper", () => new CountRange(2, 1));
    }

    [Fact]
    public void AnInvalidResponseLeavesTheNameAvailable()
    {
        var model = new Model();
        var rate = model.FreeParameter("rate");
        CountRange[] counts = [new(0), new(1, 9)];
        var foreign = new Poisson(new Model().FreeParameter("other"));
        var three = new Poisson(rate * Expr.Constant([1, 2, 3]));
        Assert.Throws<ArgumentNullException>("distribution", () => model.Observe("y", (Poisson)null!, counts));
        Assert.Throws<ArgumentOutOfRangeException>("counts", () => model.Observe("y", new Poisson(rate), []));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", three, counts));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", foreign, counts));
        model.Observe("y", new Poisson(rate), counts);
        counts[1] = new CountRange(0);
        // The second row still rules out a zero rate.
        Assert.Equal([double.NegativeInfinity, double.NaN], Evaluate(model, 0));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, double.NegativeInfinity, double.NaN)]
    public void AZeroRateRequiresZeroInTheRange(int lower, double density, double slope)
    {
        var model = new Model();
        model.Observe("y", new Poisson(model.FreeParameter("rate")), [new CountRange(lower, 9)]);
        Assert.Equal([density, slope], Evaluate(model, 0));
        Assert.Equal([double.NegativeInfinity, double.NaN], Evaluate(model, -double.Epsilon));
    }

    [Fact]
    public void TheLargestUpperLimitDoesNotRequireExpandingTheRange()
    {
        var model = new Model();
        model.Observe("y", new Poisson(model.FreeParameter("rate")), [new CountRange(1, int.MaxValue)]);
        // At rate one, the omitted upper tail is smaller than the smallest double. Only zero matters.
        var actual = Evaluate(model, 1);
        Assert.Equal(Math.Log(1 - Math.Exp(-1)), actual[0], 1e-14);
        Assert.Equal(1 / (Math.E - 1), actual[1], 1e-14);
        Assert.Equal([-double.MaxValue, -1], Evaluate(model, double.MaxValue));
    }

    [Fact]
    public void ASharedRateAndGatheredLogRatesHaveTheGradientOfTheSum()
    {
        var model = new Model();
        var pair = model.FreeParameter("pair", new Dimension("site", 2));
        var rates = Functions.Gather(Functions.Exp(pair), [1, 0, 0, 1]);
        CountRange[] counts = [new(0, 2), new(3), new(1, 9), new(4, 6)];
        model.Observe("sites", new Poisson(rates), counts);
        model.Observe("common", new Poisson(Functions.Sum(rates)), counts);
        GraphTests.CheckGradient(model.Compile(), [-0.5, 1.2]);
    }

    [Fact]
    public void AHiddenCountHasOneLikelihoodAndAnUnrestrictedSimulation()
    {
        var token = TestContext.Current.CancellationToken;
        var hidden = new CountRange(1, 2);
        var model = new Model();
        var rate = model.Parameter("rate", new LogNormal(0, 0.5));
        model.Scope("table").Observe("y", new Poisson(rate), [new CountRange(0), hidden, new CountRange(3)]);
        var prior = model.SamplePrior(256, 41, token);
        var simulated = model.Simulate(prior, 42, token)["table.y"].Draws(1);
        Assert.All(simulated, k => Assert.True(k >= 0 && double.IsInteger(k)));
        Assert.Contains(simulated, hidden.Contains);
        Assert.Contains(simulated, k => k < hidden.Lower);
        Assert.Contains(simulated, k => k > hidden.Upper);
        Assert.Equal(prior["rate"].Draws(), model.PredictExpectedResponse(prior, token)["table.y"].Draws(1));

        var fit = model.Sample(new NutsOptions(61) { Chains = 1, Warmup = 100, Draws = 100 }, cancellationToken: token);
        var likelihood = model.LogLikelihood(fit, "table.y", token);
        Assert.Equal(LikelihoodKind.Probability, likelihood.Kind);
        Assert.Equal([0, 1, 2], likelihood.Units);
        var terms = likelihood.AsTensorSpan();
        for (var d = 0; d < fit.Draws; d++)
        {
            var x = fit["rate"].ChainValues(0)[d, 0];
            Assert.Equal(-x, terms[0, d, 0], 1e-13);
            Assert.Equal(Math.Log(x + (x * x / 2)) - x, terms[0, d, 1], 1e-13);
            Assert.Equal(Math.Log(x * x * x / 6) - x, terms[0, d, 2], 1e-13);
        }

        var loo = likelihood.Loo(token);
        Assert.Equal(3, loo.Pointwise.Count);
        Assert.All(loo.Pointwise, score => Assert.True(double.IsFinite(score.Elpd)));
        var batch = fit.BeginUpdate();
        batch.Observe("more", new Poisson(batch.Retain("rate")), [hidden]);
        var updated = batch.Update(smooth: false, cancellationToken: token);
        for (var d = 0; d < fit.Draws; d++)
        {
            Assert.Equal(terms[0, d, 1], updated.RawLogWeights()[0, d], 1e-13);
        }
    }

    [Fact]
    public void ScoringChecksBothLimitsAndTreatsASingletonAsAnExactCount()
    {
        var token = TestContext.Current.CancellationToken;
        var exact = Fit(null);
        var singletons = Fit(new CountRange(1, 1));
        Assert.Equal(Evaluate(exact.Model, -800), Evaluate(singletons.Model, -800));
        Assert.Equal(Evaluate(exact.Model, 1.25), Evaluate(singletons.Model, 1.25));
        Assert.Equal(0, ModelComparison.Compare(exact.Score, singletons.Score).ElpdDifference);
        var range = Fit(new CountRange(1, 9)).Score;
        Assert.Equal(0, ModelComparison.Compare(range, Fit(new CountRange(1, 9)).Score).ElpdDifference);
        Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(range, exact.Score));
        Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(range, Fit(new CountRange(1, 8)).Score));
        Assert.Throws<ArgumentException>("candidate", () => ModelComparison.Compare(range, Fit(new CountRange(2, 9)).Score));

        (Model Model, PredictiveScore Score) Fit(CountRange? first)
        {
            var model = new Model();
            var distribution = new Poisson(model.Parameter("x", new LogNormal(0, 1)));
            if (first.HasValue)
            {
                model.Observe("y", distribution, [first.Value, new CountRange(2)]);
            }
            else
            {
                model.Observe("y", distribution, Response.Poisson([1, 2]));
            }

            var fit = model.Sample(new NutsOptions(83) { Chains = 1, Warmup = 50, Draws = 32 }, cancellationToken: token);
            return (model, model.LogLikelihood(fit, "y", token).ByGroup([0, 0]).Loo(token));
        }
    }

    private static double[] Evaluate(Model model, double x)
    {
        var gradient = new double[1];
        return [model.Compile().Evaluate([x], gradient), gradient[0]];
    }
}
