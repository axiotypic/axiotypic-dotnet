// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

public sealed class PredictionSourceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NewEvidenceInvalidatesEarlierDrawsForPredictionButNewRowsDoNot(bool observe)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("first", new Normal(mu, 1), [0d]);
        var original = model.Compile();
        var options = new NutsOptions(12) { Chains = 2, Warmup = 100, Draws = 50 };
        var fit = original.Sample(options, cancellationToken: token);
        var kept = fit.Keep("mu");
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
        Assert.Throws<ArgumentException>("source", () => model.PredictExpectedResponse(fit, token));
        Assert.Throws<ArgumentException>("source", () => changed.PredictExpectedResponseWithNewGroups(kept, 42, token));
        Assert.Throws<ArgumentException>("source", () => model.Simulate(kept, 42, token));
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
    }

    [Fact]
    public void PriorUpdatedResampledAndReloadedDrawsKeepTheirOwnPredictionRules()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("first", new Normal(mu, 1), [0d]);
        var prior = model.SamplePrior(32, 11, token);
        var fit = model.Sample(new NutsOptions(12) { Chains = 2, Warmup = 100, Draws = 50 }, cancellationToken: token);
        var loaded = SavedPosteriorTests.Reload(fit);
        Assert.Equal(fit["mu"].Draws(), model.PredictExpectedResponse(loaded.Keep("mu"), token)["first"].Draws());

        var update = fit.BeginUpdate();
        update.RetainAll();
        update.Observe("second", new Normal(update.Fitted("mu"), 1), [1d]);
        var weighted = update.Update(cancellationToken: token);
        var resampled = weighted.Resample(42, token);
        model.Observe("second", new Normal(mu, 1), [1d]);

        Assert.Equal(prior["mu"].Draws(), model.PredictExpectedResponse(prior, token)["second"].Draws());
        var expected = model.PredictExpectedResponse(weighted, token);
        Assert.Equal(weighted.Weights(), expected.Weights());
        Assert.Equal(weighted["mu"].Draws(), expected["second"].Draws());
        Assert.Equal(resampled["mu"].Draws(), model.PredictExpectedResponse(resampled, token)["second"].Draws());
    }
}
