// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class DistributionIntegrationTests
{
    [Theory]
    [InlineData(false, 0.187857539342035)]
    [InlineData(true, 0.21097228606710017)]
    public void QuickStartPriorPredictsAllOrNoSuccessesInANewGroup(bool exponential, double expected)
    {
        // Given spread s, the log odds are normal with variance 1.5² + s². The references integrate
        // p^10 + (1-p)^10 over these log odds and then over s. See ReferenceValues/README.md.
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 1.5));
        var spread = model.Parameter("spread", exponential ? new Exponential(1) : new HalfNormal(1));
        var deviation = model.Parameter("newGroup", new Normal(0, 1));
        model.Outcome("successes", new Binomial(Functions.Logistic(average + (spread * deviation))), [10]);
        var counts = model.Simulate(model.SamplePrior(50_000, 31, token), 32, token)["successes"].Draws();
        var extreme = counts.Count(k => k is 0 or 10);
        Assert.InRange(Math.Abs(extreme - (expected * counts.Length)), 0,
            5 * Math.Sqrt(counts.Length * expected * (1 - expected)));
    }

    [Fact]
    public void LogPriorUsesTheDeclaredScaleForGammaAndStudentPriors()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var rate = model.Parameter("rate", new Exponential(2));
        model.Parameter("time", new Gamma(2, rate));
        model.Parameter("location", new StudentT(1, 0, 1));
        model.Parameter("scale", new HalfStudentT(1, 1));
        var fit = model.Sample(new NutsOptions(37) { Chains = 1, Warmup = 100, Draws = 50 }, cancellationToken: token);
        var prior = model.LogPrior(fit, token);
        for (var i = 0; i < fit.Draws; i++)
        {
            var draw = fit.GetDraw(0, i);
            var r = draw["rate"];
            var x = draw["time"];
            var m = draw["location"];
            var s = draw["scale"];
            Assert.Equal(Math.Log(2) - 2 * r, prior["rate"][0, i], 1e-11);
            Assert.Equal(2 * Math.Log(r) + Math.Log(x) - r * x, prior["time"][0, i], 1e-11);
            // One degree of freedom gives the Cauchy and half-Cauchy densities.
            Assert.Equal(-Math.Log(Math.PI * (1 + m * m)), prior["location"][0, i], 1e-11);
            Assert.Equal(Math.Log(2 / (Math.PI * (1 + s * s))), prior["scale"][0, i], 1e-11);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePriorAndLikelihoodPairVectorInputsByRow(bool inverse)
    {
        var model = new Model();
        var rows = new Dimension("site", 3);
        var a = model.FreeParameter("a", rows);
        var b = model.FreeParameter("b");
        var time = model.Parameter("time", inverse ? new InverseGamma(a, b) : new Gamma(a, b), rows);
        var size = model.Parameter("size", new HalfStudentT(b, a), rows);
        var y = model.Parameter("y", new StudentT(a, time, size), rows);
        model.Observe("data", new StudentT(b, y, size), [0, -1, 2]);
        model.Observe("delays", new InverseGamma(b, time), [0.4, 1.3, 7]);
        model.Observe("counts", new NegativeBinomial(time, a), Response.Poisson([1, 0, 4]));
        GraphTests.CheckGradient(model.Compile(), [2, 3, 4, 1.6, -0.4, 0.1, 0.3, 0.2, -0.3, 0.4, 1, -2, 0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATinyMixtureWeightKeepsTheGradientFinite(bool cauchy)
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        RealDistribution law = cauchy ? new StudentT(1, 0, x) : new Gamma(1, x);
        // At 1, mix a unit density equally with f(x) = x / (π (1 + x²)) or x exp(−x).
        // The derivative of log(1 + f(x)) tends to 1/π or 1, even where 1/x overflows.
        model.AddLogDensity(Functions.LogAddExp(0, law.LogDensities([1])) - Math.Log(2));
        var gradient = new double[1];
        Assert.Equal(-Math.Log(2), model.Compile().Evaluate([1e-310], gradient), 12);
        Assert.Equal(cauchy ? 1 / Math.PI : 1, gradient[0], 2e-12);
    }

    [Fact]
    public void AWeightedSlopeCanFitWhenNeitherIntermediateFits()
    {
        // 2^(-1030 - 48 + 1074) = 1/16. The product rounds to zero and the unweighted ratio overflows.
        var weight = Math.ScaleB(1, -1030);
        var numerator = Math.ScaleB(1, -48);
        Assert.Equal(0.0625, VectorKernels.WeightedRatio(weight, numerator, double.Epsilon));
    }

    [Fact]
    public void NegativeBinomialAcceptsExactCountsAndIntervalsTogether()
    {
        var model = new Model();
        var law = new NegativeBinomial(model.FreeParameter("mean"), 1);
        model.Observe("events", law, [new CountRange(0), new CountRange(1, 2)]);
        // With mean and precision both one, the masses at zero, one and two are 1/2, 1/4 and 1/8.
        Assert.Equal(Math.Log(0.5 * (0.25 + 0.125)), model.Compile().Evaluate([1], new double[1]), 12);
    }

    [Fact]
    public void NegativeBinomialPredictionsKeepTheSameSmallMeanAsTheLikelihood()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Normal(40, 1));
        var mean = 1 - Functions.Logistic(x);
        model.Observe("events", new NegativeBinomial(mean, 1), Response.Poisson([1]));
        model.Outcome("product", new NegativeBinomial(mean * 1, 1), 1);

        // At precision one, P(1) = μ / (1 + μ)². At x = 40, log μ rounds to −40 and its slope to −1.
        var gradient = new double[1];
        Assert.Equal(-40 - (0.5 * Math.Log(2 * Math.PI)), model.Compile().Evaluate([40], gradient), 12);
        Assert.Equal(-1, gradient[0], 12);

        var draws = model.SamplePrior(10, 41, token);
        var predictions = model.PredictExpectedResponse(draws, token);
        var direct = predictions["events"].Draws();
        var product = predictions["product"].Draws();
        foreach (var (i, logit) in draws["x"].Draws().Index())
        {
            var expected = 1 / (1 + Math.Exp(logit));
            Assert.Equal(expected, direct[i], 1e-14 * expected);
            // An intervening multiplication uses the rounded probability.
            Assert.Equal(1 - (1 / (1 + Math.Exp(-logit))), product[i]);
        }
    }

    [Fact]
    public void NegativeBinomialPredictionsSkipUnusedExponentialRows()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var log = model.Parameter("log", new Normal(Expr.Constant([0, 800]), 1e-3), new Dimension("site", 2));
        var mean = Functions.Exp(log)[0];
        model.Outcome("next", new NegativeBinomial(mean, 2), 1);
        var draws = model.SamplePrior(10, 5, token);
        Assert.Equal(draws["log"].Draws(0).Select(Math.Exp), model.PredictExpectedResponse(draws, token)["next"].Draws());
        Assert.All(model.Simulate(draws, 6, token)["next"].Draws(), value => Assert.True(value >= 0));
    }

    [Fact]
    public void AZeroMeanGivesOnlyZeroCounts()
    {
        var model = new Model();
        var mean = model.FreeParameter("mean");
        var law = new NegativeBinomial(mean, 2);
        model.Observe("zeros", law, Response.Poisson([0]));
        var gradient = new double[1];
        Assert.Equal(0, model.Compile().Evaluate([0], gradient));
        Assert.Equal(-1, gradient[0]);
        model.Observe("one", law, Response.Poisson([1]));
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([0], gradient));
    }

    [Fact]
    public void APositionWithAnInvalidDistributionInputIsRejected()
    {
        foreach (var distribution in new Func<Expr, RealDistribution>[]
            { x => new Gamma(x, 1), x => new InverseGamma(x, 1), x => new InverseGamma(1, x), x => new Exponential(x),
                x => new StudentT(x, 0, 1), x => new HalfStudentT(4, x) })
        {
            var model = new Model();
            model.Observe("data", distribution(model.FreeParameter("x")), [1]);
            Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([0], new double[1]));
        }

        var counts = new Model();
        counts.Observe("events", new NegativeBinomial(counts.FreeParameter("mean"), counts.FreeParameter("precision")),
            Response.Poisson([0]));
        var target = counts.Compile();
        Assert.Equal(double.NegativeInfinity, target.Evaluate([-1, 1], new double[2]));
        Assert.Equal(double.NegativeInfinity, target.Evaluate([1, 0], new double[2]));
    }

    [Fact]
    public void AHighPrecisionCountApproachesPoisson()
    {
        var model = new Model();
        model.Observe("events", new NegativeBinomial(model.FreeParameter("mean"), 1e100), Response.Poisson([0, 3]));
        var gradient = new double[1];
        // At mean 2 the Poisson probabilities are exp(-2) and exp(-2) 2³ / 3!.
        Assert.Equal(-4 + Math.Log(8.0 / 6), model.Compile().Evaluate([2], gradient), 12);
        Assert.Equal(-0.5, gradient[0], 12);
    }

    [Fact]
    public void InvalidConstantsAndObservationsNameTheArgument()
    {
        var x = Expr.Constant(2);
        Assert.Throws<ArgumentOutOfRangeException>("shape", () => new Gamma(0, x));
        Assert.Throws<ArgumentOutOfRangeException>("rate", () => new Gamma(x, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("shape", () => new InverseGamma(0, x));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => new InverseGamma(x, -1));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => new InverseGamma(x, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>("rate", () => new Exponential(-1));
        Assert.Throws<ArgumentOutOfRangeException>("location", () => new StudentT(x, double.NaN, x));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => new StudentT(x, x, 0));
        Assert.Throws<ArgumentOutOfRangeException>("degreesOfFreedom", () => new HalfStudentT(0, x));
        Assert.Throws<ArgumentOutOfRangeException>("mean", () => new NegativeBinomial(-1, x));
        Assert.Throws<ArgumentOutOfRangeException>("precision", () => new NegativeBinomial(x, 0));
        Assert.Throws<ArgumentNullException>("rate", () => new Exponential(default));
        Assert.Throws<ArgumentNullException>("scale", () => new InverseGamma(1, default));
        Assert.Throws<ArgumentNullException>("degreesOfFreedom", () => new StudentT(default, 1, 1));
        var model = new Model();
        Assert.Throws<ArgumentException>("observed", () => model.Observe("x", new Gamma(2, 3), [0]));
        Assert.Throws<ArgumentException>("observed", () => model.Observe("x", new InverseGamma(2, 3), [0]));
        Assert.Throws<ArgumentException>("observed", () => model.Observe("x", new Exponential(3), [-1]));
        Assert.Throws<ArgumentException>("observed", () => model.Observe("x", new HalfStudentT(1, 3), [-1]));
    }

    [Theory]
    [InlineData(-1000)]
    [InlineData(-0.4)]
    [InlineData(1.7)]
    public void ExponentialUsesRateAndAddsTheJacobianOnlyForPriors(double u)
    {
        var model = new Model();
        model.Parameter("x", new Exponential(rate: 2));
        var gradient = new double[1];
        Assert.Equal(Math.Log(2) - (2 * Math.Exp(u)) + u, model.Compile().Evaluate([u], gradient), 12);
        Assert.Equal(1 - (2 * Math.Exp(u)), gradient[0], 12);

        var data = new Model();
        data.Observe("y", new Exponential(data.FreeParameter("rate")), [Math.Exp(u)]);
        Assert.Equal(Math.Log(2) - (2 * Math.Exp(u)), data.Compile().Evaluate([2], gradient), 12);
        Assert.Equal(0.5 - Math.Exp(u), gradient[0], 12);
    }

    [Fact]
    public void ExponentialIsGammaWithShapeOne()
    {
        static double[] Draw(RealDistribution law)
        {
            var model = new Model();
            model.Parameter("x", law);
            return model.SamplePrior(50_000, 6021, TestContext.Current.CancellationToken)["x"].Draws();
        }

        var draws = Draw(new Exponential(2));
        Assert.Equal(Draw(new Gamma(1, 2)), draws);
        PositiveAndUnitPriorTests.CheckMoments(draws, 0.5, 0.25, 9.0 / 16);
        CheckFraction(draws, 1, 1 - Math.Exp(-2));
        PositiveAndUnitPriorTests.CheckMoments(Draw(new Gamma(0.5, 2)), 0.25, 0.125, 15.0 / 64);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void StudentDrawsHaveTheExpectedQuantilesAndFiniteMoments(double degrees)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new StudentT(degrees, -3, 2));
        model.Parameter("size", new HalfStudentT(degrees, 2));
        var prior = model.SamplePrior(50_000, 1907, token);
        var x = prior["x"].Draws();
        var size = prior["size"].Draws();
        var standard = new StudentTDistribution(degrees);
        foreach (var p in new[] { 0.05, 0.25, 0.5, 0.75, 0.95 })
        {
            CheckFraction(x, -3 + (2 * standard.Quantile(p)), p);
            CheckFraction(size, 2 * standard.Quantile((1 + p) / 2), p);
        }

        if (degrees == 8)
        {
            // Integrate powers against 2 f(t) for t > 0. The raw moments of order n and n-2 have
            // ratio (n-1) ν / (ν-n), before scaling. Γ(9/2) = 105 √π / 16.
            var mean = 2 * (16.0 / 7) * 105 / (16 * 6 * Math.Sqrt(8));
            const double Second = 4.0 * 8 / 6;
            var third = 4.0 * 16 / 5 * mean;
            const double Fourth = 4.0 * 3 * 8 / 4 * Second;
            PositiveAndUnitPriorTests.CheckMoments(x, -3, Second, Fourth);
            PositiveAndUnitPriorTests.CheckMoments(size, mean, Second - (mean * mean),
                Fourth - (4 * third * mean) + (6 * Second * mean * mean) - (3 * Math.Pow(mean, 4)));
        }
    }

    // At a population quantile the number below it is binomial. Allow five standard errors.
    private static void CheckFraction(double[] draws, double quantile, double p)
    {
        var error = Math.Abs(draws.Count(x => x <= quantile) - (p * draws.Length));
        Assert.InRange(error, 0, 5 * Math.Sqrt(draws.Length * p * (1 - p)));
    }

    [Fact]
    public void NegativeBinomialDrawsIncludeTheExtraVariance()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Outcome("events", new NegativeBinomial(Expr.Constant([0, 3]), 2), 2);
        var source = model.SamplePrior(50_000, 31, token);
        var counts = model.Simulate(source, 29, token)["events"];
        Assert.All(counts.Draws(0), x => Assert.Equal(0, x));
        var values = counts.Draws(1);
        Assert.All(values, y => Assert.True(y >= 0 && y == Math.Floor(y)));
        // The fourth cumulant is V (1 + 6 V / r), with V = μ + μ² / r.
        const double V = 7.5;
        PositiveAndUnitPriorTests.CheckMoments(values, 3, V, (3 * V * V) + (V * (1 + (3 * V))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADistributionWithoutAMeanCanStillSimulate(bool half)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        RealDistribution law = half ? new HalfStudentT(1, 5) : new StudentT(1, 3, 5);
        model.Outcome("y", law, 1);
        var source = model.SamplePrior(50, 234, token);
        Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(source, token));
        Assert.All(model.Simulate(source, 12, token)["y"].Draws(), y => Assert.True(double.IsFinite(y)));
    }

    [Fact]
    public void LeaveOneOutComparesTheSameCountsWithPoisson()
    {
        var token = TestContext.Current.CancellationToken;
        var events = Response.Poisson([3, 0, 10, 0, 5, 1, 2, 6]);
        var options = new NutsOptions(11) { Chains = 2, Warmup = 150, Draws = 100 };
        var model = new Model();
        var mean = model.Parameter("mean", new Gamma(2, 1));
        var precision = model.Parameter("precision", new Exponential(0.5));
        model.Observe("events", new NegativeBinomial(mean, precision), events);
        var fit = model.Sample(options, cancellationToken: token);
        var log = model.LogLikelihood(fit, "events", token);
        Assert.Equal("NegativeBinomial", log.Distribution);
        Assert.Equal(LikelihoodKind.Probability, log.Kind);
        var other = new Model();
        other.Observe("events", new Poisson(other.Parameter("mean", new Gamma(2, 1))), events);
        var poisson = other.LogLikelihood(other.Sample(options, cancellationToken: token), "events", token);
        var comparison = ModelComparison.Compare(poisson.Loo(token), log.Loo(token));
        Assert.Equal(events.Count, comparison.PointwiseDifferences.Count);
        Assert.True(double.IsFinite(comparison.ElpdDifference));

        var batch = fit.BeginUpdate();
        var law = new NegativeBinomial(batch.Retain("mean"), batch.Retain("precision"));
        batch.Observe("later", law, Response.Poisson([1, 4]));
        var updated = batch.Update(cancellationToken: token);
        Assert.Equal(updated["mean"].Draws(), batch.PredictExpectedResponse(updated, token)["later"].Draws(0));
    }

    [Theory]
    [InlineData("Gamma")]
    [InlineData("InverseGamma")]
    [InlineData("Exponential")]
    [InlineData("StudentT")]
    [InlineData("HalfStudentT")]
    public void ARealDistributionWorksForDataPredictionsAndUpdates(string name)
    {
        var token = TestContext.Current.CancellationToken;
        RealDistribution Law(Expr x) => name switch
        {
            "Gamma" => new Gamma(3, x),
            "InverseGamma" => new InverseGamma(3, x),
            "Exponential" => new Exponential(x),
            "StudentT" => new StudentT(3, x, 2),
            _ => new HalfStudentT(3, x),
        };

        var model = new Model();
        var input = model.Parameter("x", new LogNormal(0, 0.2));
        model.Observe("y", Law(input), [0.3, 1.1, 0.6]);
        var fit = model.Sample(new NutsOptions(42) { Chains = 2, Warmup = 100, Draws = 100 }, cancellationToken: token);
        var log = model.LogLikelihood(fit, "y", token);
        Assert.Equal(name, log.Distribution);
        Assert.True(double.IsFinite(log.Loo(token).Elpd));

        var batch = fit.BeginUpdate();
        batch.Observe("later", Law(batch.Retain("x")), [0.7, 0.4]);
        var updated = batch.Update(cancellationToken: token);
        var x = updated["x"].Draws();
        var means = batch.PredictExpectedResponse(updated, token)["later"].Draws(0);
        for (var i = 0; i < x.Length; i++)
        {
            var expected = name switch
            {
                "Gamma" => 3 / x[i],
                "InverseGamma" => x[i] / 2,
                "Exponential" => 1 / x[i],
                "StudentT" => x[i],
                _ => 2 * Math.Sqrt(3) / Math.PI * x[i],
            };
            Assert.Equal(expected, means[i], 12);
        }
    }
}
