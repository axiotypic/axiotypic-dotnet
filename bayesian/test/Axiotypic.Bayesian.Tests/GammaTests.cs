// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Checks the gamma and exponential distributions beyond what every distribution shares.</summary>
public sealed class GammaTests
{
    [Theory]
    [InlineData(0.05)]
    [InlineData(0.5)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(100)]
    [InlineData(1e10)]
    public void DrawsHaveTheExpectedQuantiles(double shape)
    {
        const int Count = 40_000;
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Gamma(shape, 2.5));
        model.Parameter("wait", new Exponential(0.4));
        var draws = model.SamplePrior(Count, 14, token);
        // A chi-squared value is a gamma value with half the degrees of freedom as its shape and a rate of 1/2.
        var expected = new ChiSquaredDistribution(2 * shape);
        foreach (var p in new[] { 0.01, 0.05, 0.25, 0.5, 0.75, 0.95, 0.99 })
        {
            CheckFraction(draws["x"].Draws(), expected.Quantile(p) / 5, p);
            CheckFraction(draws["wait"].Draws(), -Math.Log(1 - p) / 0.4, p);
        }
    }

    [Fact]
    public void ATinyShapeKeepsTheLogarithmOfAValueThatRoundsToZero()
    {
        var distribution = new Gamma(1e-6, 3);
        var rng = new Philox(6, 0);
        var draws = new double[40_000];
        for (var i = 0; i < draws.Length; i++)
        {
            draws[i] = distribution.Draw([1e-6, 3], rng);
        }

        Assert.All(draws, x => Assert.True(double.IsFinite(x)));
        Assert.True(draws.Count(x => Math.Exp(x) == 0) > 39_000);
        // For a shape a near zero, the chance that x is less than t is close to t to the power a.
        foreach (var p in new[] { 0.05, 0.5, 0.95 })
        {
            CheckFraction(draws, Math.Log(p) / 1e-6, p);
        }
    }

    [Fact]
    public void ASimulatedValueThatRoundsToZeroBecomesTheSmallestPositiveOne()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("unused", new Normal(0, 1));
        model.Outcome("y", new Gamma(0.001, 1), 1);
        var prior = model.SamplePrior(20_000, 3, token);
        var values = model.Simulate(prior, 4, token)["y"].Draws();
        Assert.DoesNotContain(0, values);
        // Half of the smallest double and less rounds to zero. The chance of less than t is close to t to the power 0.001.
        CheckFraction(values, double.Epsilon, Math.Exp(0.001 * (Math.Log(double.Epsilon) + Math.Log(1.5))));
        Assert.Equal(0.001, model.Predict(prior, token)["y"].Draws()[0], 15);
        // A model accepts the values as data.
        var again = new Model();
        again.Observe("y", new Gamma(again.Parameter("shape", new Exponential(1)), 1), values);
        Assert.True(double.IsFinite(again.Compile().Evaluate([-7], new double[1])));

        // The prior of a parameter still refuses such a value, as every positive prior does.
        var parameter = new Model();
        parameter.Parameter("x", new Gamma(0.001, 1));
        Assert.Throws<ArithmeticException>(() => parameter.SamplePrior(200, 3, token));

        // The distributions that were here first round to zero without an error, as their documentation says.
        var other = new Model();
        other.Parameter("unused", new Normal(0, 1));
        other.Outcome("y", new LogNormal(-800, 1), 1);
        Assert.All(other.Simulate(other.SamplePrior(5, 3, token), 4, token)["y"].Draws(), x => Assert.Equal(0, x));
    }

    [Fact]
    public void AnExtremeInputNeverGivesADensityThatIsNotANumber()
    {
        foreach (var rate in new[] { 1e-300, 1e-5, 1, 1e300 })
        {
            // The logarithms of the smallest and largest doubles, and some between them.
            foreach (var log in new[] { -744, -300, -1, 0, 1, 300, 709.5 })
            {
                // Beyond this, the density itself is less than the exponential of minus the largest double.
                var isFinite = log + Math.Log(rate) < 709.7;
                foreach (var shape in new[] { 1e-300, 1e-10, 0.5, 1, 30, 1e6, 1e15, 1e300 })
                {
                    Check(new Gamma(shape, rate));
                }

                Check(new Exponential(rate));

                void Check(RealDistribution distribution)
                {
                    var prior = new Model();
                    prior.Parameter("x", distribution);
                    var data = new Model();
                    data.Parameter("unused", new Normal(0, 1));
                    data.Observe("y", distribution, [Math.Exp(log)]);
                    foreach (var density in new[]
                        { prior.Compile().Evaluate([log], new double[1]), data.Compile().Evaluate([0], new double[1]) })
                    {
                        Assert.True(isFinite ? double.IsFinite(density) : density == double.NegativeInfinity,
                            $"{distribution.Name} at {rate:R}, {log:R} gives {density:R}.");
                    }
                }
            }
        }
    }

    [Fact]
    public void AnExponentialIsAGammaWithAShapeOfOne()
    {
        double[] point = [0.4, -0.7, 1.9];
        var gradient = new double[3];
        var expected = new double[3];
        Assert.Equal(Density(rate => new Gamma(1, rate), expected), Density(rate => new Exponential(rate), gradient), 13);
        Assert.All(gradient.Zip(expected), pair => Assert.Equal(pair.Second, pair.First, 13));

        double Density(Func<Expr, RealDistribution> create, double[] gradient)
        {
            var model = new Model();
            var distribution = create(model.Parameter("rate", new LogNormal(0, 1)));
            model.Parameter("x", distribution, new Dimension("item", 2));
            model.Observe("y", distribution, [0.3, 2.2, 0.01]);
            return model.Compile().Evaluate(point, gradient);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFitAndLeaveOneOutAgreeWithTheKnownPosterior()
    {
        // A gamma prior on the rate of exponential waiting times gives a gamma posterior. The shape gains the number of
        // values, and the rate gains their sum.
        double[] waits = [0.8, 2.1, 0.05, 1.4, 0.6, 3.2, 0.9];
        var (shape, rate) = (2.0 + waits.Length, 1.5 + waits.Sum());
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var events = model.Parameter("rate", new Gamma(2, 1.5));
        model.Observe("wait", new Exponential(events), waits);
        var fit = model.Sample(new NutsOptions(71) { Chains = 4, Warmup = 500, Draws = 4000 }, cancellationToken: token);
        var summary = fit["rate"].Summary();
        var sd = Math.Sqrt(shape) / rate;
        Assert.InRange(Math.Abs(summary.Mean - (shape / rate)), 0, 5 * sd / Math.Sqrt(summary.EffectiveSampleSize));
        Assert.InRange(Math.Abs(summary.StandardDeviation - sd), 0, 0.05 * sd);

        var loo = model.LogLikelihood(fit, "wait", token).Loo(token);
        for (var i = 0; i < waits.Length; i++)
        {
            // The chance of one value given the others, with the rate integrated out.
            var (a, b) = (shape - 1, rate - waits[i]);
            var expected = Math.Log(a) + (a * Math.Log(b)) - ((a + 1) * Math.Log(b + waits[i]));
            Assert.InRange(Math.Abs(loo.Pointwise[i].Elpd - expected), 0, 0.03);
        }
    }

    [Fact]
    public void AFitGivesTheSameDrawsForAnyNumberOfWorkers()
    {
        var random = new Philox(9, 0);
        var model = new Model();
        var mean = model.Parameter("mean", new Exponential(1));
        var shape = model.Parameter("shape", new Gamma(2, 1));
        double[] data = [.. Enumerable.Range(0, 5000).Select(_ => Math.Exp(PositiveAndUnitPriorTests.NextLogGamma(random, 3)))];
        model.Observe("y", new Gamma(shape, shape / mean), data);
        StudentTTests.AssertSameDraws(model, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGroupSpreadCanBeGammaOrExponential(bool exponential) =>
        StudentTTests.CheckGroupSpread(exponential ? new Exponential(2) : new Gamma(2, 4), TestContext.Current.CancellationToken);

    [Fact]
    public void TermsKeepTheGroupsAndTheOrderOfAnInput()
    {
        StudentTTests.CheckInputNames(x => new Gamma(Functions.Exp(x), 1));
        StudentTTests.CheckInputNames(x => new Gamma(2, Functions.Exp(x)));
    }

    private static void CheckFraction(double[] draws, double quantile, double probability)
    {
        var limit = 5 * Math.Sqrt(probability * (1 - probability) / draws.Length);
        Assert.InRange((draws.Count(x => x <= quantile) / (double)draws.Length) - probability, -limit, limit);
    }
}
