// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class UniformTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void PriorAndSimulatedValuesHaveTheUniformMoments()
    {
        var model = new Model();
        var interval = new Uniform(10, 50);
        var x = model.Parameter("x", interval);
        model.Deterministic("copy", x);
        model.Outcome("future", interval, 2);
        var prior = model.SamplePrior(50_000, 6023, Token);
        var draws = prior["x"].Draws();
        Assert.Equal(draws, prior["copy"].Draws());
        Assert.All(model.PredictExpectedResponse(prior, Token)["future"].Draws(1), value => Assert.Equal(30, value));

        // Integrating powers of the distance from 30 gives 20²/3 and 20⁴/5. Allow five standard errors.
        var simulated = model.Simulate(prior, 6024, Token)["future"].Draws(1);
        foreach (var values in new[] { draws, simulated })
        {
            Assert.All(values, value => Assert.InRange(value, 10, 50));
            PositiveAndUnitPriorTests.CheckMoments(values, 30, 400.0 / 3, 32_000);
        }
    }

    [Fact]
    public void ThePriorCancelsOnlyTheWidthOfTheJacobian()
    {
        var model = new Model();
        model.Parameter("x", new Uniform(10, 50));
        var target = model.Compile();
        var block = Assert.Single(target.Parameters);
        Assert.Equal(ParameterTransform.ScaledLogit, block.Transform);
        Assert.Equal(10, block.LowerBound);
        Assert.Equal(50, block.UpperBound);
        var gradient = new double[1];
        Assert.Equal(-Math.Log(4), target.Evaluate([0], gradient), 14);
        Assert.Equal(0, gradient[0]);
        foreach (var z in new[] { -1000.0, -40, -2, 1, 40, 1000 })
        {
            var expected = -Math.Abs(z) - (2 * Math.Log(1 + Math.Exp(-Math.Abs(z))));
            Assert.Equal(expected, target.Evaluate([z], gradient), 12);
            Assert.Equal(-Math.Tanh(z / 2), gradient[0], 14);
        }
    }

    [Fact]
    public void EachObservationIncludingAnEndpointHasTheSameNormalizedDensity()
    {
        var model = new Model();
        model.Parameter("x", new Uniform(0, 1));
        model.Observe("y", new Uniform(10, 50), [10, 17, 50]);
        var target = model.Compile();
        Assert.Equal(-Math.Log(4) - (3 * Math.Log(40)), target.Evaluate([0], new double[1]), 13);
        var fit = model.Sample(new NutsOptions(15) { Chains = 1, Warmup = 40, Draws = 20 }, cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "y", Token);
        Assert.Equal("Uniform", terms.Distribution);
        Assert.Equal(LikelihoodKind.Density, terms.Kind);
        Assert.Equal(3, terms.Units.Count);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(-Math.Log(40), terms.AsTensorSpan()[0, 0, i], 14);
        }
    }

    [Fact]
    public void AVectorAcrossZeroMatchesTheScaledBetaConstruction()
    {
        var direct = new Model();
        var equivalent = new Model();
        var site = new Dimension("site", 3);
        var x = direct.Parameter("x", new Uniform(-10, 30), site);
        var u = equivalent.Parameter("u", new Beta(1, 1), site);
        direct.Observe("y", new Normal(x, 3), [-4, 5, 25]);
        equivalent.Observe("y", new Normal(-10 + (40 * u), 3), [-4, 5, 25]);
        var target = direct.Compile();
        var reference = equivalent.Compile();
        double[] point = [-2, 0, 1.25];
        GraphTests.CheckGradient(target, point);
        var actual = new double[3];
        var expected = new double[3];
        Assert.Equal(reference.Evaluate(point, expected), target.Evaluate(point, actual), 12);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(expected[i], actual[i], 12);
        }

        // Project the same positions to isolate rounding from Monte Carlo error.
        var sample = NutsSampler.Sample(target, new NutsOptions(46) { Chains = 2, Warmup = 150, Draws = 100 },
            cancellationToken: Token);
        var fit = sample.ToPosterior(Token);
        var other = Posterior.From(sample, reference, Token);
        var means = direct.PredictExpectedResponse(fit, Token);
        var comparison = equivalent.PredictExpectedResponse(other, Token);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(fit["x"].Draws(i), means["y"].Draws(i));
            foreach (var (a, b) in means["y"].Draws(i).Zip(comparison["y"].Draws(i)))
            {
                Assert.Equal(a, b, 1e-12);
            }
        }
    }

    [Fact]
    public void AScaleCanStartAtZeroButCannotExtendBelowIt()
    {
        var scale = new Uniform(0, 50);
        Assert.Same(scale, Assert.Single(GaussianGroupPrior.Diagonal(scale).Scales));
        Assert.Throws<ArgumentException>("scales", () => GaussianGroupPrior.Diagonal(new Uniform(-1, 50)));
        Assert.Throws<ArgumentException>("scales", () => GaussianGroupPrior.Diagonal(new Uniform(-3, -1)));
        var model = new Model();
        var sigma = model.Parameter("sigma", scale);
        model.Observe("height", new Normal(160, sigma), [151, 165]);
        GraphTests.CheckGradient(model.Compile(), [-0.6]);
    }

    [Fact]
    public void BoundsAndDataAreCheckedBeforeANameIsTaken()
    {
        Assert.Throws<ArgumentOutOfRangeException>("upper", () => new Uniform(4, 4));
        Assert.Throws<ArgumentOutOfRangeException>("upper", () => new Uniform(5, 4));
        Assert.Throws<ArgumentOutOfRangeException>("upper", () => new Uniform(-0.0, 0));
        var model = new Model();
        var interval = new Uniform(-1, 2);
        foreach (var value in new[] { double.NegativeInfinity, double.PositiveInfinity, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>("lower", () => new Uniform(value, 2));
            Assert.Throws<ArgumentOutOfRangeException>("upper", () => new Uniform(-1, value));
            Assert.Throws<ArgumentException>("observed", () => model.Observe("y", interval, [value]));
        }

        foreach (var value in new[] { Math.BitDecrement(-1), Math.BitIncrement(2) })
        {
            var error = Assert.Throws<ArgumentException>("observed", () => model.Observe("y", interval, [0, value]));
            Assert.Contains("index 1", error.Message, StringComparison.Ordinal);
        }

        model.Observe("y", interval, [-1, 2]);
    }

    [Fact]
    public void TheUnitIntervalKeepsTheLogOddsInBothTails()
    {
        var model = new Model();
        var p = model.Parameter("p", new Uniform(0, 1));
        model.AddLogDensity(Functions.Log(p) + Functions.Log(1 - p));
        var target = model.Compile();
        Assert.Equal(ParameterTransform.Logit, Assert.Single(target.Parameters).Transform);
        var gradient = new double[1];
        Assert.Equal(-2000, target.Evaluate([1000], gradient), 12);
        Assert.Equal(-2, gradient[0]);
        Assert.Equal(-2000, target.Evaluate([-1000], gradient), 12);
        Assert.Equal(2, gradient[0]);
    }

    [Fact]
    public void TheWidthMayOverflowOrBeAsSmallAsOneSubnormal()
    {
        var model = new Model();
        var wide = new Uniform(-double.MaxValue, double.MaxValue);
        var narrow = new Uniform(0, double.Epsilon);
        var x = model.Parameter("x", wide);
        model.Deterministic("copy", x);
        model.Observe("wide", wide, [0]);
        model.Observe("narrow", narrow, [0]);
        model.AddLogDensity(x / double.MaxValue);
        var gradient = new double[1];
        var value = model.Compile().Evaluate([0], gradient);
        var expected = -Math.Log(4) - Math.Log(2) - Math.Log(double.MaxValue) - Math.Log(double.Epsilon);
        Assert.Equal(expected, value, 1e-12);
        Assert.Equal(0.5, gradient[0], 1e-14);

        var extremes = new Model();
        extremes.Parameter("x", wide);
        extremes.Outcome("narrow", narrow, 1);
        extremes.Outcome("high", new Uniform(double.MaxValue / 2, double.MaxValue), 1);
        var prior = extremes.SamplePrior(100, 49, Token);
        var means = extremes.PredictExpectedResponse(prior, Token);
        Assert.Equal(0, means["narrow"].Draws()[0]);
        Assert.Equal(0.75 * double.MaxValue, means["high"].Draws()[0]);
        Assert.All(prior["x"].Draws(), v => Assert.True(double.IsFinite(v)));
        Assert.All(extremes.Simulate(prior, 50, Token)["narrow"].Draws(), v => Assert.InRange(v, 0, double.Epsilon));
    }

    [Fact]
    public void AScaleInTheFarTailCanBeRepresentableEvenWhenItsFractionUnderflows()
    {
        // For z = -800 the denominator 1 + exp(z) rounds to one. Scaling the exponential before
        // rounding gives a nonzero value. The logarithm and its slope would both fail at zero.
        var model = new Model();
        var x = model.Parameter("x", new Uniform(0, double.MaxValue));
        model.AddLogDensity(Functions.Log(x));
        var gradient = new double[1];
        var target = model.Compile();
        Assert.Equal(Math.Log(double.MaxValue) - 1600, target.Evaluate([-800], gradient), 1e-12);
        Assert.Equal(2, gradient[0], 1e-14);
    }

    [Fact]
    public void UpdatesReadTheOriginalScaleAndMoveNewBoundedParameters()
    {
        var model = new Model();
        model.Parameter("x", new Uniform(-3, 4));
        var prior = model.SamplePrior(100, 61, Token);
        var batch = prior.BeginUpdate();
        var x = batch.Retain("x");
        var y = batch.Parameter("y", new Uniform(10, 50));
        batch.Deterministic("sum", x + y);
        batch.Observe("data", new Uniform(10, 50), [30]);
        batch.Observe("total", new Normal(x + y, 10), [30]);
        var updated = batch.Update(2, 67, cancellationToken: Token);
        var moved = batch.ResampleAndMove(updated, 1, 0.2, maxDepth: 3, seed: 70, cancellationToken: Token);
        foreach (var draws in new ParameterDraws[] { updated, moved })
        {
            Assert.All(draws["y"].Draws(), v => Assert.InRange(v, 10, 50));
            var expected = draws["x"].Draws().Zip(draws["y"].Draws(), (a, b) => a + b).ToArray();
            Assert.Equal(expected, draws["sum"].Draws());
            Assert.Equal(expected, batch.PredictExpectedResponse(draws, Token)["total"].Draws());
        }
    }
}
