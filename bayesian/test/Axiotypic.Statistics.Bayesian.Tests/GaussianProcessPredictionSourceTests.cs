// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

public sealed class GaussianProcessPredictionSourceTests
{
    private static readonly NutsOptions s_options = new(12) { Chains = 2, Warmup = 100, Draws = 50 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ChangingTheBaseEvidenceInvalidatesTheFitAndItsDescendants()
    {
        var (model, mu) = Declare();
        var fit = model.Sample(s_options, cancellationToken: Token);
        var batch = fit.BeginUpdate();
        batch.Observe("later", new Normal(batch.Retain("mu"), 1), [2.5]);
        var updated = batch.Update(cancellationToken: Token);
        var selected = updated.Resample(42, Token);
        var child = selected.BeginUpdate();
        var effect = child.Parameter("effect", new Normal(child.Retain("mu"), 1));
        child.Observe("more", new Normal(effect, 1), [1d]);
        var expanded = child.Update(2, cancellationToken: Token);
        var moved = child.ResampleAndMove(expanded, 1, 0.2, cancellationToken: Token);
        ParameterDraws[] sources = [fit, fit.Keep("mu"), fit.Reweight(_ => 0, cancellationToken: Token),
            updated, updated.Keep("mu"), selected, selected.Keep("mu"), selected.Reweight(_ => 0, cancellationToken: Token),
            expanded, moved];

        var before = model.PredictGaussianProcess("y", updated, [0, 1], mu + 1, 42, Token);
        model.Deterministic("copy", mu);
        model.Outcome("future", new Normal(mu, 1), 1);
        var after = model.PredictGaussianProcess<int>("y", updated, [0, 1], mu + 1, 42, Token);
        Assert.Equal(before["observed"].Draws(1), after["observed"].Draws(1));
        foreach (var source in sources)
        {
            AssertConditionalPrediction(model, source);
        }

        Assert.Throws<ArgumentException>("source", () => Predict(model, expanded.Keep("effect")));

        // Even adding the very observation used in the batch changes the base density.
        model.Observe("later", new Normal(mu, 1), [2.5]);
        foreach (var source in sources)
        {
            Assert.Throws<ArgumentException>("source", () => Predict(model, source));
            Assert.Throws<ArgumentException>("source", () =>
                model.PredictGaussianProcess<int>("y", source, [0], seed: 42, cancellationToken: Token));
        }

        AssertConditionalPrediction(model, model.Sample(s_options, cancellationToken: Token));
    }

    [Fact]
    public void TheFitIsCheckedBeforeSizingTheQueryResults()
    {
        var (model, _) = Declare();
        var fit = model.Sample(s_options, cancellationToken: Token);
        var batch = fit.BeginUpdate();
        batch.Parameter("effect", new Normal(batch.Retain("mu"), 1));
        var updated = batch.Update(512, cancellationToken: Token);
        // Only the product of the draw count and the query length overflows.
        var query = new double[int.MaxValue / updated.Draws + 1];
        model.AddLogDensity(0);
        Assert.Throws<ArgumentException>("source", () => model.PredictGaussianProcess("y", updated, query, cancellationToken: Token));
        Assert.Throws<ArgumentException>("name", () => model.PredictGaussianProcess("other", updated, [0], cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() =>
            model.PredictGaussianProcess("y", updated, [0], cancellationToken: new CancellationToken(true)));
    }

    [Fact]
    public void PriorDrawsHaveNoFitAndReloadedDrawsStillUseTheSavedDensity()
    {
        var (model, mu) = Declare();
        var prior = model.SamplePrior(32, 11, Token);
        var fit = model.Sample(s_options, cancellationToken: Token);
        var loaded = Reload(fit);
        var weighted = fit.Reweight(_ => 0, cancellationToken: Token);
        ParameterDraws[] saved = [loaded, loaded.Reweight(_ => 0, cancellationToken: Token), Reload(weighted)];

        model.AddLogDensity(0);
        Assert.Throws<ArgumentException>("source", () => Predict(model, weighted));
        foreach (var source in saved)
        {
            AssertConditionalPrediction(model, source);
        }

        model.Observe("later", new Normal(mu, 1), [2.5]);
        AssertConditionalPrediction(model, prior);
        AssertConditionalPrediction(model, prior.Reweight(_ => 0, cancellationToken: Token));
        foreach (var source in saved)
        {
            var error = Assert.Throws<ArgumentException>(() => Predict(model, source));
            Assert.Contains("log density", error.Message, StringComparison.Ordinal);
        }
    }

    private static (Model Model, Expr Mean) Declare()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.ObserveGaussianProcess("y", [0], [0], 1, 1, 1, mu);
        return (model, mu);
    }

    private static Predictions Predict(Model model, ParameterDraws source) =>
        model.PredictGaussianProcess("y", source, [0], cancellationToken: Token);

    private static void AssertConditionalPrediction(Model model, ParameterDraws source)
    {
        var result = Predict(model, source);
        Assert.Same(source, result.Source);
        Assert.Equal(source.Weights(), result.Weights());
        // At the training point, a unit signal variance and unit noise variance give equal weight to mu and zero.
        var means = source["mu"].Draws();
        var predicted = result["mean"].Draws();
        for (var i = 0; i < means.Length; i++)
        {
            Assert.Equal(means[i] / 2, predicted[i], 1e-12);
        }

        Assert.All(result["latentVariance"].Draws(), value => Assert.Equal(0.5, value, 1e-12));
        Assert.All(result["observationVariance"].Draws(), value => Assert.Equal(1.5, value, 1e-12));
    }
}
