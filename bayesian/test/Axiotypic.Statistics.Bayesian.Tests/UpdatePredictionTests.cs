// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class UpdatePredictionTests
{
    [Fact]
    public void FutureObservationsIncludeNoiseAndPreserveTheWeightedEffect()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var c = model.Parameter("c", new Normal(0, 1));
        model.Outcome("original", new Normal(c, 1), 1);
        var prior = model.SamplePrior(5000, 105, token);
        var group = prior.BeginUpdate();
        // The population mean is needed to draw e, but is not needed to predict y given e.
        var e = group.Parameter("e", new Normal(group.Fitted("c"), 1));
        group.Observe("observed", new Normal(e, 1), [1.5]);
        var weighted = group.Update(4, 84, cancellationToken: token);
        group.Outcome("future", new Normal(e, 1), 2);
        var expected = group.PredictExpectedResponse(weighted, token);
        var replicated = group.Simulate(weighted, 53, token);
        Assert.Same(weighted, expected.Source);
        Assert.Equal(weighted.Weights(), replicated.Weights());
        Assert.Equal(weighted.Weights(), expected.Weights());
        Assert.Equal(weighted["e"].Draws(), expected["observed"].Draws());
        Assert.Equal(weighted["e"].Draws(), expected["future"].Draws(1));
        Assert.Equal(replicated["future"].Draws(0), group.Simulate(weighted, 53, token)["future"].Draws(0));
        Assert.NotEqual(replicated["future"].Draws(0), replicated["future"].Draws(1));
        Assert.NotEqual(replicated["future"].Draws(0), group.Simulate(weighted, 54, token)["future"].Draws(0));
        // Var(E[y|e]) = 2/3, Var(y) = 2/3 + 1.
        Assert.InRange(Math.Abs(expected["future"].Summary(0, 0.9, token).Mean - 1), 0, 0.04);
        Assert.InRange(Math.Abs(Math.Pow(expected["future"].Summary(0, 0.9, token).StandardDeviation, 2) - 2.0 / 3), 0, 0.05);
        Assert.InRange(Math.Abs(Math.Pow(replicated["future"].Summary(0, 0.9, token).StandardDeviation, 2) - 5.0 / 3), 0, 0.09);
        Assert.Throws<ArgumentException>(() => group.PredictExpectedResponse(prior, token));
        group.Outcome("requiresCenter", new Normal(group.Fitted("c"), 1), 1);
        Assert.Throws<ArgumentException>(() => group.Simulate(weighted, 53, token));
    }

    [Fact]
    public void PredictionUsesDeclaredFittedScalesAndSkipsImpossibleRows()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.Parameter("s", new HalfNormal(1));
        model.Outcome("base", new Normal(x, 1), 1);
        var cut = model.SamplePrior(500, 15, token).Reweight(
            d => d["x"] > 0 ? 0 : double.NegativeInfinity, cancellationToken: token);
        var group = cut.BeginUpdate();
        var parent = group.Retain("x");
        var spread = group.Retain("s");
        var scale = group.Parameter("scale", new HalfNormal(1));
        group.Outcome("copy", new Normal(parent, 1), 1);
        group.Outcome("positive", new Normal(spread + scale, parent), 1);
        var weighted = group.Update(2, cancellationToken: token);
        var predicted = group.PredictExpectedResponse(weighted, token);
        var simulated = group.Simulate(weighted, 36, token);
        Assert.NotEqual(model.Simulate(weighted, 36, token)["base"].Draws(), simulated["copy"].Draws());
        for (var i = 0; i < weighted.Draws; i++)
        {
            var row = weighted.GetDraw(0, i);
            if (row["x"] > 0)
            {
                Assert.Equal(row["s"] + row["scale"], predicted.GetDraw(0, i)["positive"]);
                Assert.True(double.IsFinite(simulated.GetDraw(0, i)["positive"]));
            }
            else
            {
                Assert.True(double.IsNaN(predicted.GetDraw(0, i)["positive"]));
                Assert.True(double.IsNaN(simulated.GetDraw(0, i)["positive"]));
            }
        }

        var repeated = weighted.Reweight(_ => 0, cancellationToken: token).Resample(cancellationToken: token);
        Assert.Equal(repeated["x"].Draws(), group.PredictExpectedResponse(repeated, token)["copy"].Draws());
        Assert.All(group.Simulate(repeated, 36, token)["positive"].Draws(), v => Assert.True(double.IsFinite(v)));
    }

    [Fact]
    public void WidePoissonEffectsWithZeroMassDoNotAbortSimulation()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("population", new Normal(0, 1));
        var batch = model.SamplePrior(4000, 47, token).BeginUpdate();
        var design = new DesignMatrixBuilder(1).Intercept().Build();
        var beta = batch.Coefficients("beta", design.Schema, new Normal(0, 1));
        var effect = batch.Parameter("effect", new Normal(0, 10));
        var spec = new RegressionSpec(design, Response.Poisson([2]), Link.Log);
        batch.Observe("count", spec, beta, additionalPredictor: effect);
        batch.Outcome("future", spec, design, beta, additionalPredictor: effect);
        var updated = batch.Update(8, 129, cancellationToken: token);
        var means = batch.PredictExpectedResponse(updated, token)["future"].Draws();
        var weights = updated.Weights();
        var large = Array.FindIndex(means, x => x > int.MaxValue);
        Assert.True(large >= 0);
        Assert.Equal(0, weights[large]);
        Assert.True(double.IsFinite(updated.RawLogWeights()[0, large]));

        var simulation = batch.Simulate(updated, 130, token);
        Assert.Equal(weights, simulation.Weights());
        var sample = simulation["future"].Draws();
        for (var i = 0; i < sample.Length; i++)
        {
            Assert.Equal(weights[i] == 0, double.IsNaN(sample[i]));
        }

        Assert.InRange(simulation["future"].Summary(0, 0.9, token).Mean, 1.8, 2.2);
        // The finite raw log ratios are recoverable. Overflow on a positive-mass row must still fail.
        var recovered = updated.Reweight(d => -updated.RawLogWeights()[d.Chain, d.Draw], cancellationToken: token);
        Assert.True(recovered.Weights()[large] > 0);
        Assert.Throws<OverflowException>(() => batch.Simulate(recovered, 130, token));
    }

    [Fact]
    public void CountOutcomesUseNewCoefficientsAndFutureTrialsAndExposures()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("population", new Normal(0, 1));
        var group = model.SamplePrior(800, 99, token).BeginUpdate();
        var design = new DesignMatrixBuilder(1).Intercept().Build();
        var beta = group.Coefficients("beta", design.Schema, new Normal(0, 0.4));
        var binomial = new RegressionSpec(design, Response.Binomial([2], 4), Link.Logit);
        var poisson = new RegressionSpec(design, Response.Poisson([1]), Link.Log, Offset.LogExposure([1d]));
        var effect = group.Parameter("group", new Normal(0, 0.2));
        group.Observe("count", poisson, beta, additionalPredictor: effect);
        group.Outcome("rate", poisson, design, beta, Offset.LogExposure([3d]), additionalPredictor: effect);
        group.Outcome("success", binomial, design, beta, trials: [7], additionalPredictor: effect);
        Assert.Throws<ArgumentException>(() => group.Outcome("bad", binomial, design, beta,
            trials: [7], additionalPredictor: Expr.Constant([1d, 2])));
        var updated = group.Update(cancellationToken: token);
        var moved = group.ResampleAndMove(updated, 2, 0.2, cancellationToken: token);
        var predicted = group.PredictExpectedResponse(moved, token);
        var simulated = group.Simulate(moved, 17, token);
        Assert.Same(design.Schema, moved["beta"].Schema);
        for (var i = 0; i < moved.Draws; i++)
        {
            var original = updated.GetDraw(0, i);
            var logRate = original["beta"] + original["group"];
            Assert.Equal(logRate - Math.Exp(logRate), updated.RawLogWeights()[0, i], 11);
            var eta = moved.GetDraw(0, i)["beta"] + moved.GetDraw(0, i)["group"];
            var mean = predicted.GetDraw(0, i);
            Assert.Equal(3 * Math.Exp(eta), mean["rate"], 11);
            Assert.Equal(7 / (1 + Math.Exp(-eta)), mean["success"], 11);
            var sample = simulated.GetDraw(0, i);
            Assert.InRange(sample["success"], 0, 7);
            Assert.Equal(Math.Truncate(sample["success"]), sample["success"]);
            Assert.True(sample["rate"] >= 0);
            Assert.Equal(Math.Truncate(sample["rate"]), sample["rate"]);
        }
    }
}
