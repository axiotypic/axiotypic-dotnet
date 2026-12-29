// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

public sealed class LooPitTests
{
    [Fact]
    public void AllCountsInTheReportedRangeShareOneProbabilityStep()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Observe("y", new Poisson(2), [new CountRange(1, 3)]);
        var fit = model.Sample(new NutsOptions(37) { Chains = 1, Warmup = 10, Draws = 5 }, cancellationToken: token);
        var likelihood = model.LogLikelihood(fit, "y", token);
        var predictions = new ReadOnlyTensorSpan<double>([0, 1, 2, 3, 4], [1, 5, 1]);
        // Equal weights, one draw below the range and three inside it, including both endpoints.
        var pit = Assert.Single(likelihood.LooPit(predictions, [0.25], token));
        Assert.Equal((1 + 0.25 * 3) / 5, pit.Value);
    }

    [Fact]
    public void TheContinuousPercentileIncludesAllTheWeightAtTheObservation()
    {
        var token = TestContext.Current.CancellationToken;
        // The reference sums the ArviZ Stats weights for predictions 0, 1 and 2.
        // Reverse both arrays so that sorting the likelihoods alone would break the pairing.
        var reference = ParetoSmoothingReference.Find(125, 0.82, 1);
        var terms = reference.Numbers("logLikelihood");
        Array.Reverse(terms);
        var predictions = Enumerable.Range(0, terms.Length).Select(i => (double)((124 - i) % 7)).ToArray();
        var likelihood = PointwiseLogLikelihood.FromValues(Fit(125), "y", LikelihoodKind.Density,
            new ReadOnlyTensorSpan<double>(terms, [1, 125, 1]), [2]);
        var values = likelihood.LooPit(new ReadOnlyTensorSpan<double>(predictions, [1, 125, 1]), cancellationToken: token);
        var pit = Assert.Single(values);
        Assert.Equal(0, pit.Unit);
        Assert.Equal(reference.Number("looPit"), pit.Value, 5e-11);
        Assert.Equal(reference.Number("paretoK"), pit.ParetoK, 5e-11);
        Assert.Equal(likelihood.Loo(token).Pointwise[0].ParetoK, pit.ParetoK);
        Assert.True(pit.HasWarning);
        Assert.Equal(pit, Assert.Single(values.CheckCalibration(125, 685UL).ParetoWarnings));
    }

    [Fact]
    public void EqualLikelihoodsKeepEqualWeightAfterSmoothing()
    {
        const int draws = 100;
        // Each likelihood occurs twice, once on each side of the observation.
        var terms = Enumerable.Range(0, draws).Select(i => -Math.Log(1 + i / 2)).ToArray();
        var predictions = Enumerable.Range(0, draws).Select(i => i % 2 == 0 ? -1d : 1d).ToArray();
        var likelihood = PointwiseLogLikelihood.FromValues(Fit(draws), "y", LikelihoodKind.Density,
            new ReadOnlyTensorSpan<double>(terms, [1, draws, 1]), [0]);
        var pit = Assert.Single(likelihood.LooPit(new ReadOnlyTensorSpan<double>(predictions, [1, draws, 1]),
            cancellationToken: TestContext.Current.CancellationToken));

        Assert.True(double.IsFinite(pit.ParetoK));
        Assert.Equal(0.5, pit.Value, 1e-14);
    }

    [Fact]
    public void CountsRandomizeOnlyTheMassAtTheObservationAcrossAllChains()
    {
        var token = TestContext.Current.CancellationToken;
        // Unsmoothed ratios 1, 2, 4, 8 and 1, 1, 1, 1. The shared shift would underflow the likelihoods.
        var terms = new double[] { -1000, 0, -1000 - Math.Log(2), 0, -1000 - Math.Log(4), 0, -1000 - Math.Log(8), 0 };
        var likelihood = PointwiseLogLikelihood.FromValues(Fit(2, 2), "y", LikelihoodKind.Probability,
            new ReadOnlyTensorSpan<double>(terms, [2, 2, 2]), [1, 0]);
        var simulated = new ReadOnlyTensorSpan<double>(new double[] { 0, 1, 2, 1, 0, 0, 0, 0 }, [2, 2, 2], [2, 1, 4]);
        var pit = likelihood.LooPit(simulated, [0.25, 0.8], token);
        Assert.Equal((1 + 0.25 * (2 + 8)) / 15, pit[0].Value, 1e-13);
        Assert.Equal(double.PositiveInfinity, pit[0].ParetoK);
        Assert.True(pit[0].HasWarning);
        Assert.Equal(1, pit[1].Unit);
        Assert.Equal(0.8, pit[1].Value);
        Assert.Equal(double.NegativeInfinity, pit[1].ParetoK);
        Assert.False(pit[1].HasWarning);
    }

    [Theory]
    [InlineData(LikelihoodKind.Density)]
    [InlineData(LikelihoodKind.Probability)]
    public void SimulatedObservationsFollowTheUniformDistribution(LikelihoodKind kind)
    {
        const int rows = 1024;
        const int draws = 256;
        const int seed = 43017;
        var rng = new Philox(seed);
        var counts = kind == LikelihoodKind.Probability;
        // Known Uniform(0,1) and Bernoulli(0.3) models. Leaving a row out does not change either distribution.
        double Simulate() => counts ? (rng.NextDouble() < 0.3 ? 1 : 0) : rng.NextDouble();
        var y = Enumerable.Range(0, rows).Select(_ => Simulate()).ToArray();
        var uniforms = counts ? Enumerable.Range(0, rows).Select(_ => rng.NextDouble()).ToArray() : Array.Empty<double>();
        var simulated = new double[rows * draws];
        var terms = new double[simulated.Length];
        for (var i = 0; i < simulated.Length; i++)
        {
            simulated[i] = Simulate();
            terms[i] = counts ? Math.Log(y[i % rows] == 1 ? 0.3 : 0.7) : 0;
        }

        var likelihood = PointwiseLogLikelihood.FromValues(Fit(draws), "y", kind,
            new ReadOnlyTensorSpan<double>(terms, [1, draws, rows]), y);
        var pit = likelihood.LooPit(new ReadOnlyTensorSpan<double>(simulated, [1, draws, rows]), uniforms,
            TestContext.Current.CancellationToken);
        // Two-sided Kolmogorov-Smirnov distance. For 1,024 uniforms the DKW bound at 0.066 is below 0.0003.
        // Allow another 1/257 for discrete ranks from 256 simulations in the continuous case.
        var ordered = pit.Select(p => p.Value).Order().ToArray();
        var distance = 0.0;
        for (var i = 0; i < rows; i++)
        {
            distance = Math.Max(distance, Math.Max((i + 1.0) / rows - ordered[i], ordered[i] - (double)i / rows));
        }

        Assert.True(distance < 0.07, $"Seed {seed}, {kind}, distance {distance}");
    }

    [Fact]
    public void CalibrationRequiresMatchedScalarPredictionsAndAppropriateUniforms()
    {
        var token = TestContext.Current.CancellationToken;
        var fit = Fit(2);
        double[] data = [0, 0];
        ReadOnlyTensorSpan<double> Values() => new(data, [1, 2, 1]);
        var density = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Density, Values(), [0]);
        var counts = PointwiseLogLikelihood.FromValues(fit, "y", LikelihoodKind.Probability, Values(), [0]);
        Assert.Throws<ArgumentException>("uniforms", () => counts.LooPit(Values(), cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>("uniforms", () => counts.LooPit(Values(), [double.NaN], token));
        Assert.Throws<ArgumentException>("uniforms", () => density.LooPit(Values(), [0.5], token));
        Assert.Throws<ArgumentException>("predictions", () => density.LooPit(default, cancellationToken: token));
        Assert.Throws<OperationCanceledException>(() => density.LooPit(Values(), cancellationToken: new CancellationToken(true)));
        Assert.Throws<InvalidOperationException>(() => density.ByGroup([1]).LooPit(Values(), cancellationToken: token));
        data[1] = double.PositiveInfinity;
        Assert.Throws<ArgumentException>("predictions", () => density.LooPit(Values(), cancellationToken: token));
    }

    private static Posterior Fit(int draws, int chains = 1)
    {
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        return model.Sample(new NutsOptions(922) { Chains = chains, Warmup = 50, Draws = draws },
            cancellationToken: TestContext.Current.CancellationToken);
    }
}
