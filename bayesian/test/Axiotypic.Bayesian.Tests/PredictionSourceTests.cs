// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using static Axiotypic.Bayesian.SavedPosteriorTests;

namespace Axiotypic.Bayesian;

public sealed class PredictionSourceTests
{
    private static readonly NutsOptions s_options = new(12) { Chains = 2, Warmup = 100, Draws = 50 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NewEvidenceInvalidatesEarlierDrawsForPredictionButNewRowsDoNot(bool observe)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("first", new Normal(mu, 1), [0d]);
        model.Deterministic("square", mu * mu);
        var original = model.Compile();
        var fit = original.Sample(s_options, cancellationToken: token);
        var kept = fit.Keep("mu");
        var scored = fit.WithLogLikelihoods(original.LogLikelihood(fit, "first", token));
        var before = original.Simulate(fit, 42, token)["first"].Draws();

        model.Deterministic("copy", mu);
        model.Outcome("future", new Normal(mu, 1), 1);
        var prediction = model.Compile();
        Assert.Equal(fit["mu"].Draws(), prediction.PredictExpectedResponse(kept, token)["copy"].Draws());
        Assert.Equal(fit["mu"].Draws(), prediction.PredictExpectedResponseWithNewGroups(kept, 42, token)["future"].Draws());

        if (observe)
        {
            model.Observe("second", new Normal(mu, 1), [9d]);
        }
        else
        {
            model.AddLogDensity(-0.5 * (mu - 9) * (mu - 9));
        }

        // This scalar declaration stores only a row count. Sizing its buffer before checking the fit would overflow.
        model.Outcome("large", new Normal(mu, 1), int.MaxValue);
        var changed = model.Compile();
        var error = Assert.Throws<ArgumentException>("source", () => model.PredictExpectedResponse(fit, token));
        Assert.Contains("Outcome", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("source", () => changed.PredictExpectedResponseWithNewGroups(kept, 42, token));
        Assert.Throws<ArgumentException>("source", () => model.Simulate(kept, 42, token));
        AssertRejected(changed, scored);
        Assert.Equal(before, original.Simulate(fit, 42, token)["first"].Draws());
        Assert.Equal(fit["mu"].Draws(), prediction.PredictExpectedResponse(kept, token)["future"].Draws());
    }

    [Fact]
    public void RefittingUsesBothObservations()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("first", new Normal(mu, 1), [0d]);
        var original = model.Compile();
        model.Observe("second", new Normal(mu, 1), [9d]);
        var options = new NutsOptions(12) { Chains = 4, Warmup = 400, Draws = 2000 };

        // Each observation adds one to the precision. Only the second adds to the precision times the mean.
        var earlier = original.Sample(options, cancellationToken: token);
        var refit = model.Sample(options, cancellationToken: token);
        var first = original.PredictExpectedResponse(earlier, token)["first"].Draws();
        var both = model.PredictExpectedResponse(refit, token)["second"].Draws();
        Assert.InRange(Math.Abs(first.Average()), 0, 0.1);
        Assert.InRange(Math.Abs(SpanPrimitives.Variance<double>(first) - 0.5), 0, 0.1);
        Assert.InRange(Math.Abs(both.Average() - 3), 0, 0.1);
        Assert.InRange(Math.Abs(SpanPrimitives.Variance<double>(both) - 1.0 / 3), 0, 0.08);
        AssertRejected(original, refit);
    }

    [Fact]
    public void UpdatesAndResamplingKeepTheIdentityOfTheOriginalFit()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("first", new Normal(mu, 1), [0d]);
        var original = model.Compile();
        var fit = original.Sample(s_options, cancellationToken: Token);
        var update = fit.BeginUpdate();
        update.Observe("second", new Normal(update.Retain("mu"), 1), [1d]);
        var weighted = update.Update(cancellationToken: Token);
        var selected = weighted.Resample(42, Token);

        // Registering even the same observation on the base model creates a different density.
        model.Observe("second", new Normal(mu, 1), [1d]);
        var changed = model.Compile();
        foreach (var source in (ParameterDraws[])[weighted, selected, weighted.Keep("mu"), selected.Keep("mu"),
            fit.Reweight(_ => 0, cancellationToken: Token), selected.Reweight(_ => 0, cancellationToken: Token)])
        {
            var prediction = original.PredictExpectedResponse(source, Token);
            Assert.Equal(source.Weights(), prediction.Weights());
            Assert.Equal(source["mu"].Draws(), prediction["first"].Draws());
            AssertRejected(changed, source);
        }

        Assert.Equal(weighted["mu"].Draws(), update.PredictExpectedResponse(weighted, Token)["second"].Draws());
        Assert.Equal(selected["mu"].Draws(), update.PredictExpectedResponse(selected, Token)["second"].Draws());
    }

    [Fact]
    public void PriorAndReloadedDrawsUseTheExistingParameterChecks()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("first", new Normal(mu, 1), [0d]);
        var prior = model.SamplePrior(32, 11, Token);
        var fit = model.Sample(s_options, cancellationToken: Token);
        var loaded = Reload(fit);
        var weighted = fit.Reweight(d => 0.1 * d["mu"], cancellationToken: Token);
        model.Observe("second", new Normal(mu, 1), [9d]);

        foreach (var source in (ParameterDraws[])[prior, prior.Reweight(_ => 0, cancellationToken: Token),
            loaded, loaded.Keep("mu"), loaded.Reweight(_ => 0, cancellationToken: Token),
            Reload(weighted), Reload(weighted.Resample(42, Token))])
        {
            var prediction = model.PredictExpectedResponse(source, Token);
            Assert.Equal(source["mu"].Draws(), prediction["second"].Draws());
            Assert.Equal(source.Weights(), prediction.Weights());
        }
    }

    [Fact]
    public void OnlyReloadedDrawsCanBindToAnIndependentlyDeclaredModel()
    {
        static CompiledModel Declare()
        {
            var model = new Model();
            var mu = model.Parameter("mu", new Normal(0, 1));
            model.Observe("first", new Normal(mu, 1), [0d]);
            return model.Compile();
        }

        var fit = Declare().Sample(s_options, cancellationToken: Token);
        var other = Declare();
        AssertRejected(other, fit);
        AssertRejected(other, fit.Reweight(_ => 0, cancellationToken: Token));
        Assert.Equal(fit["mu"].Draws(), other.PredictExpectedResponse(Reload(fit), Token)["first"].Draws());
    }

    [Fact]
    public void AnOversizedOutcomeStillReportsAMismatchedOriginalFitForDescendants()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        var fit = model.Sample(s_options, cancellationToken: Token);
        var weighted = fit.Reweight(d => 0.1 * d["mu"], cancellationToken: Token);
        var selected = weighted.Resample(42, Token);
        model.AddLogDensity(0);
        // The number of results per chain would overflow if prediction tried to allocate them.
        model.Outcome("large", new Normal(mu, 1), int.MaxValue / fit.Draws + 1);
        var changed = model.Compile();
        AssertRejected(changed, weighted);
        AssertRejected(changed, selected);
        Assert.Throws<OperationCanceledException>(() => model.PredictExpectedResponse(weighted, new CancellationToken(true)));
    }

    private static void AssertRejected(CompiledModel model, ParameterDraws draws)
    {
        Assert.Throws<ArgumentException>("source", () => model.PredictExpectedResponse(draws, Token));
        Assert.Throws<ArgumentException>("source", () => model.PredictExpectedResponseWithNewGroups(draws, 42, Token));
        Assert.Throws<ArgumentException>("source", () => model.Simulate(draws, 42, Token));
    }
}
