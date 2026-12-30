// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.EvidenceReferenceTests;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ModelEvidenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void NormalPriorSimulationMatchesTheAnalyticProbabilityAndErrorScale()
    {
        var first = NormalModel(8, 1).EstimateEvidence(65536, 82201, "identity", cancellationToken: Token);
        var second = NormalModel(10, 4).EstimateEvidence(65536, 82202, "identity", cancellationToken: Token);
        Assert.True(first.Passed);
        Assert.True(second.Passed);
        var probability = first.ProbabilityAgainst(second, 0.5)!.Value;
        Assert.Equal(FirstProbability, probability, 0.004);
        Assert.Equal(1 - probability, second.ProbabilityAgainst(first, 0.5)!.Value, Tolerance);
        Assert.Equal(0.0, first.ProbabilityAgainst(second, 0));
        Assert.Equal(1.0, first.ProbabilityAgainst(second, 1));

        var a = first.LogEvidenceStandardError;
        var b = second.LogEvidenceStandardError;
        Assert.Equal(a, Assert.Single(first.Batches).LogIncrementStandardError);
        Assert.Equal(0.0005630901146566995, probability * (1 - probability) * double.Hypot(a, b), 0.00004);
        Assert.False(second.Batches[0].Weights.Smoothed);
        Assert.InRange(second.Batches[0].Weights.EffectiveSampleSize, 48000, 53000);
    }

    [Fact]
    public void ExactPredictiveDensitiesGiveTheAgreedOddsEvenForTinyLikelihoods()
    {
        // Integrate the normal parameter analytically before evaluating the constant likelihood.
        var first = Marginal(8, 10);
        var second = Marginal(10, 25);
        Assert.Equal(-2.270231079701696, first.LogEvidence, Tolerance);
        Assert.Equal(-2.528376445638773, second.LogEvidence, Tolerance);
        Assert.Equal(FirstProbability, first.ProbabilityAgainst(second, 0.5)!.Value, Tolerance);
        Assert.Equal(0, first.LogEvidenceStandardError, Tolerance);
        Assert.Equal(0.2, first.ProbabilityAgainst(first, 0.2)!.Value, Tolerance);
        var tiny = Marginal(1000, 1);
        Assert.True(tiny.LogEvidence < -1000);
        Assert.Equal(0.0, tiny.ProbabilityAgainst(first, 0.5));
        Assert.Equal(1.0, first.ProbabilityAgainst(tiny, 0.5));

        static ModelEvidence Marginal(double mean, double variance)
        {
            var model = new Model();
            model.Parameter("ancillary", new Normal(0, 1));
            model.Observe("y", new Normal(mean, Math.Sqrt(variance)), [10.0]);
            model.IdentifyObservations(new("y", ["reading"], "cm", "baseline"));
            return Estimate(model);
        }
    }

    [Fact]
    public void AnExactIntegrationRuleCarriesTheSameRateAcrossBatches()
    {
        var low = (3 - Math.Sqrt(2)) / 7;
        var high = (3 + Math.Sqrt(2)) / 7;
        var weight = (0.4 - low) / (high - low);
        double[] logWeights = [Math.Log(1 - weight), Math.Log(weight)];
        var remainders = new double[2];
        var first = CompiledModel.UpdateEvidence(logWeights,
            [Math.Log(low * (1 - low)), Math.Log(high * (1 - high))], remainders);
        var second = CompiledModel.UpdateEvidence(logWeights, [Math.Log(low), Math.Log(high)], remainders);
        Assert.Equal(Math.Log(1.0 / 5), first, Tolerance);
        Assert.Equal(Math.Log(3.0 / 7), second, Tolerance);
        Assert.Equal(Math.Log(3.0 / 35), first + second, Tolerance);
    }

    [Theory]
    [InlineData(-1000.0, 0.5)]
    [InlineData(-1e20, 0.5)]
    [InlineData(-1e20, 0.8)]
    public void LaterLikelihoodsCanRestoreWeightThatUnderflowedInAnEarlierBatch(double logLikelihood, double probability)
    {
        double[] logWeights = [Math.Log(probability), Math.Log(1 - probability)];
        var remainders = new double[2];
        var first = CompiledModel.UpdateEvidence(logWeights, [0, logLikelihood], remainders);
        Assert.Equal(0, Math.Exp(logWeights[1]));
        var second = CompiledModel.UpdateEvidence(logWeights, [logLikelihood, 0], remainders);
        Assert.Equal(logLikelihood, first + second, Tolerance);
        Assert.Equal(Math.Log(probability), logWeights[0], Tolerance);
        Assert.Equal(Math.Log(1 - probability), logWeights[1], Tolerance);
        Assert.Equal(0, CompiledModel.UpdateEvidence(logWeights, [0, 0], remainders), Tolerance);
    }

    [Fact]
    public void AnUnlikelyBatchPreservesTheOddsOfEquallyLikelyDraws()
    {
        // The third draw has the highest likelihood but negligible prior mass.
        double[] logWeights = [Math.Log(0.8), Math.Log(0.2), -2e20];
        Assert.Equal(-1e20, CompiledModel.UpdateEvidence(logWeights, [-1e20, -1e20, 0], new double[3]));
        Assert.Equal(Math.Log(0.8), logWeights[0], Tolerance);
        Assert.Equal(Math.Log(0.2), logWeights[1], Tolerance);
        Assert.Equal(0, Math.Exp(logWeights[2]));
    }

    [Fact]
    public void OpposingBatchesRestoreUnequalWeightsAfterUnderflow()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var sign = Functions.Min(1, Functions.Max(-1, x * 1e20));
        var extreme = new Binomial(Functions.Logistic(sign * 1e20));
        model.Observe("start", new Binomial(0.5 + 0.3 * sign), Response.Binomial([1], 1));
        model.Observe("success", extreme, Response.Binomial([1], 1));
        model.Observe("failure", extreme, Response.Binomial([0], 1));
        foreach (var name in new[] { "start", "success", "failure" })
        {
            model.IdentifyObservations(new(name, [name], "success", "baseline"));
        }

        // The first success gives positive draws four times the weight of negative draws.
        // The next two observations have the same joint probability at either sign.
        var evidence = model.Compile().EstimateEvidence(256, 82208, "identity", cancellationToken: Token);
        var initial = evidence.Batches[0].Weights.EffectiveSampleSize;
        Assert.True(initial < 256);
        Assert.Equal(initial, evidence.Batches[2].Weights.EffectiveSampleSize, 1e-10);
    }

    [Fact]
    public void ACommonLogLikelihoodSmallerThanOneUlpStillCounts()
    {
        double[] logWeights = [-Math.Log(2), -Math.Log(2)];
        Assert.Equal(-1e-20, CompiledModel.UpdateEvidence(logWeights, [-1e-20, -1e-20], new double[2]));
    }

    [Fact]
    public void EqualWeightsPassAnEffectiveSampleSizeMinimumOfAllDraws()
    {
        var model = new Model();
        model.Parameter("ancillary", new Normal(0, 1));
        model.Observe("y", new Normal(0, 1), [0.0]);
        model.IdentifyObservations(new("y", ["reading"], "cm", "baseline"));
        var evidence = model.Compile().EstimateEvidence(10, 82207, "identity", 10, Token);
        Assert.Equal(10, Assert.Single(evidence.Batches).Weights.EffectiveSampleSize);
        Assert.True(evidence.Passed);
    }

    [Fact]
    public void ComparisonsCheckTheEntireHistoryAndConstantIncrementsHaveNoSamplingError()
    {
        var original = WithHistory(["a", "b"], 1);
        var last = original.Batches[^1];
        Assert.Equal(0, last.LogIncrementStandardError, Tolerance);
        Assert.Equal(-0.5 * Math.Log(2 * Math.PI), last.LogIncrement, Tolerance);
        Assert.Throws<ArgumentException>(() => original.ProbabilityAgainst(WithHistory(["b", "a"], 1), 0.5));
        Assert.Throws<ArgumentException>(() => original.ProbabilityAgainst(WithHistory(["a", "b"], 2), 0.5));

        static ModelEvidence WithHistory(string[] keys, int trials)
        {
            var model = new Model();
            var rate = model.Parameter("rate", new Beta(2, 3));
            model.Observe("previous", new Binomial(rate), Response.Binomial([1, 1], trials));
            model.IdentifyObservations(new("previous", keys, "success", "baseline"));
            model.Observe("next", new Normal(0, 1), [0.0]);
            model.IdentifyObservations(new("next", ["c"], "cm", "after previous"));
            return Estimate(model);
        }
    }

    [Fact]
    public void DisjointBernoulliBatchesReuseEveryPriorDrawAndItsWeight()
    {
        var together = Run(split: false);
        var split = Run(split: true);
        Assert.Equal(together.LogEvidence, split.LogEvidence, Tolerance);
        Assert.Equal(together.LogEvidenceStandardError, split.LogEvidenceStandardError, Tolerance);
        Assert.Equal(["start", "next"], split.Batches.Select(batch => batch.Name));
        Assert.Equal(split.LogEvidence, split.Batches.Sum(batch => batch.LogIncrement), Tolerance);
        Assert.Equal(0.2, Math.Exp(split.Batches[0].LogIncrement), 0.002);
        Assert.Equal(3.0 / 7, Math.Exp(split.Batches[1].LogIncrement), 0.008);
        Assert.Equal(3.0 / 35, Math.Exp(together.LogEvidence), 0.002);
        Assert.True(split.Batches[1].LogIncrementStandardError > 0);
        Assert.Throws<ArgumentException>(() => split.ProbabilityAgainst(together, 0.5));
        Assert.Throws<InvalidOperationException>(() => Run(split: true, last: "a"));

        static ModelEvidence Run(bool split, string last = "c")
        {
            var model = new Model();
            var rate = model.Parameter("rate", new Beta(2, 3));
            if (split)
            {
                model.Observe("start", new Binomial(rate), Response.Binomial([1, 0], 1));
                model.IdentifyObservations(new("start", ["a", "b"], "success", "baseline"));
                model.Observe("next", new Binomial(rate), Response.Binomial([1], 1));
                model.IdentifyObservations(new("next", [last], "success", "after start"));
            }
            else
            {
                model.Observe("all", new Binomial(rate), Response.Binomial([1, 0, 1], 1));
                model.IdentifyObservations(new("all", ["a", "b", last], "success", "baseline"));
            }

            return model.Compile().EstimateEvidence(32768, 82203, "identity", cancellationToken: Token);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CorrelatedBatchMatchesWhitenedConditionalsInOriginalUnits(bool reverse)
    {
        // Integrate out the shared intercept. Two loadings of sqrt(2) and unique variances 3 and 2
        // give the marginal covariance [[5, 2], [2, 4]] before permutation.
        var batch = new Model();
        batch.Parameter("ancillary", new Normal(0, 1));
        double[] values = reverse ? [-1, 3] : [3, -1];
        var mean = Expr.Constant(reverse ? [0.0, 2.0] : [2.0, 0.0]);
        var variances = Expr.Constant(reverse ? [2.0, 3.0] : [3.0, 2.0]);
        var joint = MultivariateNormal.FromFactors(mean, [[Math.Sqrt(2)], [Math.Sqrt(2)]], variances);
        batch.Observe("pair", joint, new ReadOnlyTensorSpan<double>(values, [1, 2]));
        batch.IdentifyObservations(new("pair", ["pair"], "cm", "baseline"));
        var logDensity = Estimate(batch).LogEvidence;
        Assert.Equal(CorrelatedDensity, logDensity, Tolerance);

        var first = Math.Sqrt(reverse ? 3 : 4);
        var second = Math.Sqrt(11) / first;
        double[] Whiten(double x, double y) => [x / first, (y - x / (first * first)) / second];
        var observations = Whiten(values[0], values[1]);
        var design = Whiten(1, 1);
        var offsets = reverse ? Whiten(-1, 1) : Whiten(1, -1);
        var sequential = new Model();
        sequential.Parameter("ancillary", new Normal(0, 1));
        var location = 1.0;
        var variance = 1.0;
        for (var i = 0; i < 2; i++)
        {
            var name = i == 0 ? "first" : "second";
            var prediction = design[i] * location + offsets[i];
            var innovation = 1 + variance * design[i] * design[i];
            sequential.Observe(name, new Normal(prediction, Math.Sqrt(innovation)), [observations[i]]);
            sequential.IdentifyObservations(new(name, [name], "standardized", "previous readings"));
            var gain = variance * design[i] / innovation;
            location += gain * (observations[i] - prediction);
            variance /= innovation;
        }

        var whitened = Estimate(sequential, "whitened").LogEvidence;
        Assert.Equal(15.0 / 16, location, Tolerance);
        Assert.Equal(11.0 / 16, variance, Tolerance);
        Assert.Equal(0.5 * Math.Log(11), whitened - logDensity, Tolerance);
        Assert.Equal(logDensity, whitened - Math.Log(first) - Math.Log(second), Tolerance);
    }

    [Fact]
    public void DataMeasureAndConditioningMustMatchEvenWhenTheWeightsPass()
    {
        var reference = Fit();
        Assert.Throws<ArgumentException>(() => reference.ProbabilityAgainst(Fit(key: "other"), 0.5));
        Assert.Throws<ArgumentException>(() => reference.ProbabilityAgainst(Fit(value: 0), 0.5));
        Assert.Throws<ArgumentException>(() => reference.ProbabilityAgainst(Fit(scale: "m"), 0.5));
        Assert.Throws<ArgumentException>(() => reference.ProbabilityAgainst(Fit(history: "after visit"), 0.5));
        Assert.Throws<ArgumentException>(() => reference.ProbabilityAgainst(Fit(transformation: "log"), 0.5));
        Assert.Throws<ArgumentException>(() => reference.ProbabilityAgainst(Fit(count: true), 0.5));

        static ModelEvidence Fit(string key = "a", double value = 1, string scale = "cm",
            string history = "baseline", string transformation = "identity", bool count = false)
        {
            var model = new Model();
            var rate = model.Parameter("rate", new Beta(2, 3));
            if (count)
            {
                model.Observe("y", new Binomial(rate), Response.Binomial([1], 1));
            }
            else
            {
                model.Observe("y", new Normal(rate, 1), [value]);
            }

            model.IdentifyObservations(new("y", [key], scale, history));
            return Estimate(model, transformation);
        }
    }

    [Fact]
    public void ImproperOrUnclassifiedFactorsCannotSupplyEvidence()
    {
        var flat = new Model();
        var free = flat.FreeParameter("x");
        flat.Observe("y", new Normal(free, 1), [0.0]);
        flat.IdentifyObservations(new("y", ["a"], "cm", "baseline"));
        Assert.Throws<InvalidOperationException>(() => Estimate(flat));

        var model = new Model();
        var mean = model.Parameter("x", new Normal(0, 1));
        Assert.Throws<InvalidOperationException>(() => Estimate(model));
        model.Observe("y", new Normal(mean, 1), [0.0]);
        Assert.Throws<InvalidOperationException>(() => Estimate(model));
        model.IdentifyObservations(new("y", ["a"], "cm", "baseline"));
        model.AddLogDensity(-mean * mean);
        Assert.Throws<InvalidOperationException>(() => Estimate(model));

        var custom = new Model();
        var x = custom.Parameter("x", new Normal(0, 1));
        custom.ObserveLogLikelihoods("y", -x * x, LikelihoodKind.Density, [0.0]);
        custom.IdentifyObservations(new("y", ["a"], "cm", "baseline"));
        Assert.Throws<InvalidOperationException>(() => Estimate(custom));
    }

    [Fact]
    public void EvidenceChecksCustomCountsOnlyForObservedOutcomes()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        var custom = new CustomCountDistribution("Poisson", [rate],
            (counts, inputs) => new Poisson(inputs[0]).LogProbabilities(counts), mean: rate);
        model.Outcome("next", custom, 1);
        model.Observe("first", new Poisson(rate), Response.Poisson([1]));
        model.IdentifyObservations(new("first", ["a"], "count", "baseline"));
        Assert.Single(Estimate(model).Batches);

        model.Outcome("later", new Normal(rate, 1), 1);
        model.Observe("second", custom, Response.Poisson([2]));
        model.IdentifyObservations(new("second", ["b"], "count", "baseline"));
        Assert.Throws<InvalidOperationException>(() => Estimate(model));
    }

    [Fact]
    public void ConcentrationWithholdsOddsAndDoesNotEraseTheDiagnostics()
    {
        var narrow = NormalModel(10, 4, 1e-8).EstimateEvidence(4096, 82204, "identity", cancellationToken: Token);
        var other = NormalModel(10, 4).EstimateEvidence(4096, 82205, "identity", cancellationToken: Token);
        var batch = Assert.Single(narrow.Batches);
        Assert.True(batch.Weights.MaximumWeight > 0.99);
        Assert.True(batch.Weights.EffectiveSampleSize < 2);
        Assert.False(narrow.Passed);
        Assert.True(double.IsFinite(narrow.LogEvidence));
        Assert.Null(narrow.ProbabilityAgainst(other, 0.5));
        Assert.Null(other.ProbabilityAgainst(narrow, 0.5));
    }

    [Fact]
    public void InvalidSettingsAreRefusedBeforeSimulation()
    {
        var model = NormalModel(8, 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => model.EstimateEvidence(1, 1, "identity", cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => model.EstimateEvidence(64, 1, " ", cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => model.EstimateEvidence(64, 1, "identity", double.NaN, Token));
        Assert.Throws<OperationCanceledException>(() => model.EstimateEvidence(64, 1, "identity",
            cancellationToken: new CancellationToken(true)));
        var result = model.EstimateEvidence(256, 1, "identity", cancellationToken: Token);
        Assert.Throws<ArgumentOutOfRangeException>(() => result.ProbabilityAgainst(result, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.ProbabilityAgainst(result, 1.1));
    }

    private static CompiledModel NormalModel(double mean, double deviation, double noise = 3)
    {
        var model = new Model();
        var theta = model.Parameter("theta", new Normal(mean, deviation));
        model.Observe("y", new Normal(theta, noise), [10.0]);
        model.IdentifyObservations(new("y", ["reading"], "cm", "baseline"));
        return model.Compile();
    }

    private static ModelEvidence Estimate(Model model, string transformation = "identity") =>
        model.Compile().EstimateEvidence(1024, 82206, transformation, cancellationToken: Token);
}
