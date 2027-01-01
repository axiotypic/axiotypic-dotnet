// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class ModelAverageTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EqualOddsKeepWholePathsAndPairedOutputsInReplayOrder()
    {
        var low = Constant("low", 10);
        var high = Constant("high", 20);
        var result = Predict(low, high);
        var paths = Assert.IsType<MixedPredictions>(result.Predictions);
        Assert.Equal(0.5, result.Probabilities!["high"]);
        Assert.Equal(1024, paths.Draws);
        Assert.Equal(512, paths.Models.Count(id => id == "low"));
        Assert.Equal(512, paths.Models.Count(id => id == "high"));
        var level = paths["level"].Draws(0);
        Assert.Equal(15, level.Average());
        Assert.DoesNotContain(15.0, level);
        Assert.Equal(level, paths["level"].Draws(1));
        var first = paths["signal"].Draws(0);
        var second = paths["signal"].Draws(1);
        var paired = paths["paired"].Draws(0);
        var later = paths["paired"].Draws(1);
        for (var i = 0; i < paths.Draws; i++)
        {
            Assert.Equal(paths.Models[i] == "low" ? 10 : 20, level[i]);
            Assert.InRange(first[i], level[i], level[i] + 1);
            Assert.Equal(2 * first[i], second[i]);
            Assert.Equal(-first[i], paired[i]);
            Assert.Equal(-second[i], later[i]);
        }

        Assert.Equal("cm", result.Targets[0].Scale);
        Assert.Equal(["week5", "week6"], result.Targets[0].RowKeys);
        Assert.Equal(3, paths.Variables.Count);
        var replay = Predict(high, low).Predictions!;
        Assert.Equal(paths.Models.ToArray(), replay.Models.ToArray());
        foreach (var variable in paths.Variables)
        {
            for (var i = 0; i < variable.Length; i++)
            {
                Assert.Equal(variable.Draws(i), replay[variable.Name].Draws(i));
            }
        }
    }

    [Fact]
    public void RelativeMassesAndExtremeLogEvidenceStayOnScale()
    {
        var a = Constant("a", 10, double.MaxValue, mean: 1e10);
        var b = Constant("b", 20, double.MaxValue / 2, mean: 1e10);
        var zero = Constant("zero", 30, 0);
        var result = Predict(a, b, zero);
        Assert.Equal(2.0 / 3, result.Probabilities!["a"], 1e-12);
        Assert.Equal(1.0 / 3, result.Probabilities["b"], 1e-12);
        Assert.Equal(0, result.Probabilities["zero"]);
        Assert.DoesNotContain("zero", result.Predictions!.Models);
        Assert.InRange(result.Predictions.Models.Count(id => id == "a"), 682, 683);

        var small = Constant("small", 40, double.Epsilon);
        var extreme = Predict(a, b, zero, small);
        Assert.Equal(1, extreme.Probabilities!["small"]);
        Assert.All(extreme.Predictions!.Models, id => Assert.Equal("small", id));
    }

    [Fact]
    public void FailedIntegrationWithholdsTheMixtureAndKeepsDiagnostics()
    {
        var good = Constant("good", 10);
        var bad = Constant("bad", 20, noise: 1e-8);
        var result = Predict(good, bad);
        Assert.True(result.Evidence["good"].Passed);
        Assert.False(result.Evidence["bad"].Passed);
        Assert.True(result.Evidence["bad"].Batches[0].Weights.MaximumWeight > 0.99);
        Assert.Null(result.Probabilities);
        Assert.Null(result.Predictions);

        var excluded = Predict(good, Constant("excluded", 20, 0, noise: 1e-8));
        Assert.False(excluded.Evidence["excluded"].Passed);
        Assert.Equal(1, excluded.Probabilities!["good"]);
        Assert.All(excluded.Predictions!.Models, id => Assert.Equal("good", id));
    }

    [Fact]
    public void AWellResolvedFinalBatchCannotEraseAnEarlierFailure()
    {
        var model = new Model();
        var u = model.Parameter("u", new Uniform(0, 1));
        // The first reading concentrates weight near one. Together they favor the middle of the prior.
        model.Observe("early", new Normal(u, 1), [50.0]);
        model.IdentifyObservations(new("early", ["week1"], "cm", "baseline"));
        model.Observe("late", new Normal(u, 1), [-49.0]);
        model.IdentifyObservations(new("late", ["week2"], "cm", "through week 1"));
        model.Outcome("level", new Normal(u, 1), 2);
        var result = Predict(new ModelCandidate("both", 1, model.Compile(), 82310, "identity", [Target()]));
        var batches = result.Evidence["both"].Batches;
        Assert.False(batches[0].Passed);
        Assert.True(batches[1].Passed);
        Assert.Null(result.Probabilities);
        Assert.Null(result.Predictions);
    }

    [Fact]
    public void SimulationsAddFreshObservationNoiseAfterPosteriorSelection()
    {
        var model = Constant("only", 10, noise: 0.05);
        var means = Predict(model).Predictions!;
        Assert.InRange(means["signal"].Draws(0).Average(), 10.78, 10.82);
        var paths = ModelAverage.Predict([model], 1024, 82309, simulate: true, cancellationToken: Token).Predictions!;
        var level = paths["level"].Draws(0);
        Assert.Equal(1024, level.Distinct().Count());
        Assert.InRange(level.Average(), 9.85, 10.15);
        Assert.InRange(paths["signal"].Draws(0).Average(), 10.65, 10.95);
    }

    [Fact]
    public void RejectsInvalidMassesNamesAndTargets()
    {
        var a = Constant("a", 10);
        Assert.Throws<ArgumentException>(() => Predict());
        Assert.Throws<ArgumentException>(() => Predict(a, a));
        Assert.Throws<ArgumentException>(() => Predict(Constant("zero", 10, 0)));
        Assert.Throws<ArgumentException>(() => Constant(" ", 10));
        foreach (var mass in new[] { -1.0, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Constant("invalid", 10, mass));
        }

        Assert.Throws<ArgumentException>(() => new ModelCandidate("x", 1, a.Model, 1, "identity", []));
        Assert.Throws<ArgumentException>(() => new ModelCandidate("x", 1, a.Model, 1, "identity", [Target(), Target()]));
        Assert.Throws<ArgumentException>(() => Predict(Constant("b", 10, target: Target(name: "missing"))));
        Assert.Throws<ArgumentException>(() => Predict(Constant("b", 10, target: Target(keys: ["week5"]))));
    }

    [Fact]
    public void RejectsDifferentDataHistoryTransformationOrPredictionQuestion()
    {
        var a = Constant("a", 10);
        Assert.Throws<ArgumentException>(() => Predict(a, Constant("b", 20, observed: 0.7)));
        Assert.Throws<ArgumentException>(() => Predict(a, Constant("b", 20, history: "after intervention")));
        Assert.Throws<ArgumentException>(() => Predict(a, Constant("b", 20, transformation: "log")));
        Assert.Throws<ArgumentException>(() => Predict(a, Constant("b", 20, target: Target(name: "different"))));
        Assert.Throws<ArgumentException>(() => Predict(a, Constant("b", 20, target: Target(scale: "mm"))));
        Assert.Throws<ArgumentException>(() => Predict(a, Constant("b", 20, target: Target(horizon: "two days"))));
        var reversed = Target(keys: ["week6", "week5"]);
        Assert.Throws<ArgumentException>(() => Predict(a, Constant("b", 20, 0, target: reversed)));
    }

    private static ModelAverage Predict(params ModelCandidate[] models)
        => ModelAverage.Predict(models, 1024, 82309, cancellationToken: Token);

    private static ObservationTarget Target(string name = "level", string scale = "cm", string[]? keys = null,
        string horizon = "two weeks") => new(name, keys ?? ["week5", "week6"], scale, "through week 4", horizon);

    private static ModelCandidate Constant(string name, int level, double mass = 1, double mean = 0, double? noise = null,
        double observed = 0.8, string history = "baseline", string transformation = "identity", ObservationTarget? target = null)
    {
        var model = new Model();
        var u = model.Parameter("u", new Uniform(0, 1));
        model.Observe("reading", new Normal(noise is null ? Expr.Constant(mean) : u, noise ?? 1), [observed]);
        model.IdentifyObservations(new("reading", ["week4"], "cm", history));
        var signal = (level + u) * Expr.Constant([1, 2]);
        model.Outcome("level", new Normal(level, 1), 2);
        model.Outcome("signal", new Normal(signal, 1), 2);
        model.Outcome("paired", new Normal(-signal, 1), 2);
        return new ModelCandidate(name, mass, model.Compile(), (ulong)(82300 + level), transformation,
            [Target("signal"), target ?? Target(), Target("paired")]);
    }
}
