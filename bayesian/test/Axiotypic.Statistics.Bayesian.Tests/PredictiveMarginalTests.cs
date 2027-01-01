// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class PredictiveMarginalTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void NormalPriorPredictionsMatchTheExactTailsAndCentralInterval()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 3));
        model.Observe("y", new Normal(mean, 4), [-5d, 0, 5]);
        var prior = model.SamplePrior(40000, 81, Token);
        var check = model.CheckPredictions(prior, "y", 82, cancellationToken: Token);
        var first = check.Statistic(x => x[0], Token);
        var pit = check.Pit(83, Token);
        var intervals = check.Intervals(cancellationToken: Token);

        // Independent normals add to N(0, 25). From the standard normal table, Phi(-1) = 0.15865525
        // and z(.95) = 1.64485363. At 40,000 draws the worst share SE is .0025 and the endpoint
        // SE is 5 * sqrt(.05 * .95 / 40000) / phi(z) = .053. Allow just over five SE for each.
        Assert.Equal(0.15865525, first.AtMostObserved, 0.013);
        Assert.Equal(0.84134475, first.AboveObserved, 0.013);
        Assert.Equal(first.AtMostObserved, pit[0]);
        Assert.Equal(0.5, pit[1], 0.013);
        Assert.Equal(0.84134475, pit[2], 0.013);
        Assert.Equal(pit, check.Pit(84, Token));
        Assert.Equal(3, intervals.Count);
        Assert.All(intervals, interval =>
        {
            Assert.Equal(-8.22426815, interval.Lower, 0.28);
            Assert.Equal(8.22426815, interval.Upper, 0.28);
            Assert.Equal(0.9, interval.CoveredMass, 12);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RandomizedPitSpreadsSimulatedBinaryAndPoissonObservationsEvenly(bool binary)
    {
        const int Rows = 2048;
        var observations = new int[Rows];
        var rng = new Philox(105);
        var law = new PoissonDistribution(2);
        for (var i = 0; i < Rows; i++)
        {
            observations[i] = binary ? (rng.NextDouble() < 0.3 ? 1 : 0) : law.Sample(rng);
        }

        // Fixed rates make the rows independent. The nuisance parameter supplies the joint draw indices.
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        if (binary)
        {
            model.Observe("y", new Binomial(0.3), Response.Binomial(observations, 1));
        }
        else
        {
            model.Observe("y", new Poisson(2), Response.Poisson(observations));
        }

        var prior = model.SamplePrior(192, 106, Token);
        var check = model.CheckPredictions(prior, "y", 107, cancellationToken: Token);
        var pit = check.Pit(108, Token);
        Assert.Equal(Rows, pit.Count);
        Assert.Equal(pit, check.Pit(108, Token));
        Assert.NotEqual(pit, check.Pit(109, Token));
        Assert.All(pit, value => Assert.InRange(value, 0, 1));
        // At each decile the standard error is at most 0.5 / sqrt(2048). Allow five times that
        // plus one step of the finite simulated CDF.
        for (var k = 1; k < 10; k++)
        {
            var p = k / 10.0;
            Assert.Equal(p, (double)pit.Count(x => x <= p) / Rows, 0.061);
        }
    }

    [Fact]
    public void WeightedCountsMatchIntegerReplicationIncludingTiedAndExcludedDraws()
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(2, 2));
        model.Observe("y", new Binomial(p), Response.Binomial([1, 2, 0], [2, 7, 0]));
        var prior = model.SamplePrior(10, 21, Token);
        var weighted = prior.Reweight(d => d.Draw switch
        {
            0 => double.NegativeInfinity,
            1 => -2000,
            _ => Math.Log(d.Draw - 1),
        }, smooth: false, cancellationToken: Token);
        var check = model.Compile().CheckPredictions(weighted, "y", 22, cancellationToken: Token);
        var reference = model.Simulate(weighted, 22, Token);
        var intervals = check.Intervals(0.75, Token);
        var pit = check.Pit(23, Token);
        var uniforms = new Philox(23);
        for (var i = 0; i < check.Observed.Length; i++)
        {
            // Expanding frequencies 1 through 8 gives 36 values. The 1/8 and 7/8 quantiles are
            // the fifth and thirty-second order statistics, even when ties cross the cutoffs.
            var values = reference["y"].Draws(i);
            var expanded = Enumerable.Range(2, 8).SelectMany(d => Enumerable.Repeat(values[d], d - 1)).Order().ToArray();
            Assert.Equal(expanded[4], intervals[i].Lower);
            Assert.Equal(expanded[31], intervals[i].Upper);
            var inside = expanded.Count(x => x >= expanded[4] && x <= expanded[31]);
            Assert.Equal(inside / 36.0, intervals[i].CoveredMass, 14);
            var observed = check.Observed[i];
            var below = expanded.Count(x => x < observed);
            var ties = expanded.Count(x => x == observed);
            Assert.Equal((below + uniforms.NextDouble() * ties) / 36, pit[i], 14);
        }

        Assert.Equal(new CredibleInterval(0, 0, 1)
        {
            Level = 0.75,
            Kind = SummaryInterval.Central,
            QuantileMethod = QuantileMethod.InvertedCdf,
        }, intervals[2]);
        Assert.Equal(weighted.Weights(), check.Simulations.Weights());
        Assert.Equal(intervals, check.Intervals(0.75, Token));
    }

    [Fact]
    public void ChecksCoverEachSimulatedOutcomeInResponseOrder()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        RealDistribution[] continuous =
        [
            new Normal(mean, 1), new HalfNormal(1), new LogNormal(mean, 1), new Beta(1, 2), new Gamma(1, 2),
            new InverseGamma(1, 2), new Exponential(2), new StudentT(4, mean, 1), new HalfStudentT(4, 1), new Uniform(0, 1),
            new CustomDistribution("constant", DistributionSupport.Real, [], (x, _) => -x * x, (_, _) => 0.5),
        ];
        foreach (var law in continuous)
        {
            model.Observe(law.Name, law, [0.5]);
        }

        model.Observe("binary", new Binomial(0.4), Response.Binomial([1, 0], 1));
        model.Observe("successes", new BetaBinomial(1, 2), Response.Binomial([1, 3], 4));
        model.Observe("events", new Poisson(2), Response.Poisson([0, 3]));
        model.Observe("overdispersed", new NegativeBinomial(2, 1), Response.Poisson([1, 3]));
        model.Observe("categories", new DirichletMultinomial(1, 2), Response.Multinomial([[0, 0], [2, 1]]));
        model.ObserveGaussianProcess("curve", [1, 2], [0, 1], 1, 1, 0.1);
        var joint = MultivariateNormal.FromFactors(mean, [[1.0], [0.5]], Expr.Constant([1, 1]));
        model.Observe("joint", joint, new ReadOnlyTensorSpan<double>([-2, 0, 1, 2], [2, 2]));
        var compiled = model.Compile();
        var prior = compiled.SamplePrior(32, 204, Token);
        var simulations = compiled.Simulate(prior, 205, Token);
        foreach (var response in simulations.Variables)
        {
            var check = compiled.CheckPredictions(prior, response.Name, 205, cancellationToken: Token);
            var intervals = check.Intervals(0.5, Token);
            var pit = check.Pit(206, Token);
            var uniforms = new Philox(206);
            Assert.Equal(response.Length, check.Observed.Length);
            Assert.Equal(response.Length, intervals.Count);
            Assert.Equal(response.Length, pit.Count);
            var discrete = response.Name is "binary" or "successes" or "events" or "overdispersed" or "categories";
            for (var i = 0; i < response.Length; i++)
            {
                var observed = check.Observed[i];
                var sorted = response.Draws(i).Order().ToArray();
                var below = sorted.Count(x => x < observed);
                var ties = sorted.Count(x => x == observed);
                var fraction = discrete ? uniforms.NextDouble() : 1;
                Assert.Equal((below + fraction * ties) / 32, pit[i], 14);
                Assert.Equal(discrete ? sorted[7] : double.Lerp(sorted[7], sorted[8], 0.75), intervals[i].Lower, 12);
                Assert.Equal(discrete ? sorted[23] : double.Lerp(sorted[23], sorted[24], 0.25), intervals[i].Upper, 12);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingMeasurementsHavePredictiveIntervalsButNoPercentiles(bool calibrate)
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var joint = MultivariateNormal.FromFactors(mean, [[1], [2]], 1);
        model.Observe("y", joint, new ReadOnlyTensorSpan<double>([0, double.NaN], [1, 2]));
        var check = model.CheckPredictions(model.SamplePrior(32, 81, Token), "y", 82, cancellationToken: Token);
        Assert.Equal(2, check.Intervals(cancellationToken: Token).Count);
        if (calibrate)
        {
            Assert.Throws<InvalidOperationException>(() => check.CheckCalibration(83, cancellationToken: Token));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => check.Pit(83, Token));
        }
    }

    [Fact]
    public void LeaveOneOutPercentilesRequireMeasuredValuesEvenForASingleColumn()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var joint = MultivariateNormal.FromFactors(mean, [[1]], 1);
        model.Observe("y", joint, new ReadOnlyTensorSpan<double>([0, double.NaN], [2, 1]));
        var fit = model.Sample(new NutsOptions(75) { Chains = 1, Warmup = 20, Draws = 20 }, cancellationToken: Token);
        var likelihood = model.LogLikelihood(fit, "y", Token);
        var predictions = new double[fit.Draws * 2];
        model.Simulate(fit, 76, Token)["y"].CopyDrawsTo(new TensorSpan<double>(predictions, [1, fit.Draws, 2]));
        Assert.Throws<InvalidOperationException>(() => likelihood.LooPit(
            new ReadOnlyTensorSpan<double>(predictions, [1, fit.Draws, 2]), cancellationToken: Token));
    }

    [Fact]
    public void ChecksRejectInvalidLevelsAndHonorCancellation()
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        model.Observe("y", new Normal(mean, 1), [0d]);
        var check = model.CheckPredictions(model.SamplePrior(1, 1, Token), "y", 2, cancellationToken: Token);
        var value = check.Simulations["y"].Draws()[0];
        Assert.Equal(new CredibleInterval(value, value, 1)
        {
            Level = 0.9,
            Kind = SummaryInterval.Central,
            QuantileMethod = QuantileMethod.Linear,
        }, Assert.Single(check.Intervals(cancellationToken: Token)));
        foreach (var level in new[] { 0, 1, double.NaN, double.PositiveInfinity, -0.1 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => check.Intervals(level, Token));
        }

        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => check.Intervals(cancellationToken: stop.Token));
        Assert.Throws<OperationCanceledException>(() => check.Pit(3, stop.Token));
    }
}
