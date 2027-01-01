// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks the meaning of each input in the table of parameter names in <c>bayesian/Priors.md</c>.</summary>
public sealed class ParameterConventionTests
{
    // The textbook densities, by hand. The last gamma law passes a scale of 1/4 where the constructor takes a rate.
    public static TheoryData<string, double, double> Densities => new()
    {
        { "normal", 3, -0.5 - Math.Log(2 * Math.Sqrt(2 * Math.PI)) },
        { "beta", 0.25, Math.Log(42 * 0.25 * Math.Pow(0.75, 5)) },
        { "gamma rate", 0.5, Math.Log(16 * 0.5) - 2 },
        { "gamma scale", 0.5, Math.Log(16 * 0.5) - 2 },
        { "gamma scale as rate", 0.5, Math.Log(0.5 / 16) - 0.125 },
    };

    // The mean, variance and fourth central moment.
    public static TheoryData<string, double, double, double> Moments => new()
    {
        { "normal", 1, 4, 3 * 16 },
        // For shapes 2 and 6, the excess kurtosis is 6 ((2 - 6)² 9 - 2 × 6 × 10) / (2 × 6 × 10 × 11) = 6/55.
        { "beta", 0.25, 1.0 / 48, (3 + (6.0 / 55)) / (48 * 48) },
        // For shape a and scale s, the fourth central moment is 3 a (a + 2) s⁴.
        { "gamma rate", 0.5, 0.125, 24.0 / 256 },
        { "gamma scale", 0.5, 0.125, 24.0 / 256 },
        { "gamma scale as rate", 8, 32, 24 * 256 },
    };

    private static RealDistribution Law(string name) => name switch
    {
        "normal" => new Normal(mean: 1, standardDeviation: 2),
        "beta" => new Beta(alpha: 2, beta: 6),
        "gamma rate" => new Gamma(shape: 2, rate: 4),
        "gamma scale" => Gamma.FromShapeAndScale(shape: 2, scale: 0.25),
        "gamma scale as rate" => new Gamma(shape: 2, rate: 0.25),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    // A model needs a parameter that its density uses. At zero this one adds nothing.
    private static double LogDensity(Action<Model> observe)
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(-x * x);
        observe(model);
        return model.Compile().Evaluate([0], new double[1]);
    }

    [Theory]
    [MemberData(nameof(Densities))]
    public void ALogDensityMatchesTheTextbookFormula(string name, double x, double expected)
    {
        Assert.Equal(expected, LogDensity(model => model.Observe("y", Law(name), [x])), 1e-13);
    }

    [Theory]
    [MemberData(nameof(Moments))]
    public void TheMeanAndVarianceMatchTheTextbookFormulas(string name, double mean, double variance, double fourth)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", Law(name));
        model.Outcome("y", Law(name), 1);
        var prior = model.SamplePrior(50_000, 1932, token);
        Assert.All(model.PredictExpectedResponse(prior, token)["y"].Draws(), y => Assert.Equal(mean, y, 1e-14));
        PositiveAndUnitPriorTests.CheckMoments(prior["x"].Draws(), mean, variance, fourth);
        PositiveAndUnitPriorTests.CheckMoments(model.Simulate(prior, 1933, token)["y"].Draws(), mean, variance, fourth);
    }

    [Fact]
    public void NegativeBinomialPrecisionIsTheSizeOfTheMeanForm()
    {
        var token = TestContext.Current.CancellationToken;
        var law = new NegativeBinomial(mean: 3, precision: 2);
        // At size 2 the success probability is 2 / (2 + 3), and P(2) = 3 (2/5)² (3/5)².
        Assert.Equal(Math.Log(3 * 0.16 * 0.36),
            LogDensity(model => model.Observe("events", law, Response.Poisson([2]))), 1e-13);

        var simulated = new Model();
        simulated.Parameter("x", new Normal(0, 1));
        simulated.Outcome("events", law, 1);
        var prior = simulated.SamplePrior(50_000, 1934, token);
        // The fourth cumulant is V (1 + 6 V / r), with V = μ + μ² / r.
        const double V = 3 + (9.0 / 2);
        PositiveAndUnitPriorTests.CheckMoments(simulated.Simulate(prior, 1935, token)["events"].Draws(), 3, V,
            (3 * V * V) + (V * (1 + (3 * V))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AScaleExpressionGivesTheDensityAndGradientsOfAnExactReciprocalRate(bool commonShape)
    {
        var pair = new Dimension("row", 2);
        var actual = Build(true);
        var expected = Build(false);
        // The scales are powers of two, so their reciprocals are exact.
        double[] point = commonShape ? [2.5, 0.25, 4, -0.7, 0.4] : [0.5, 2.5, 4, -0.7, 0.4];
        var gradient = new double[point.Length];
        var reference = new double[point.Length];
        Assert.Equal(expected.Evaluate(point, reference), actual.Evaluate(point, gradient), 1e-12);
        Assert.All(reference.Zip(gradient), pair => Assert.Equal(pair.First, pair.Second, 1e-12));
        GraphTests.CheckGradient(actual, point);

        CompiledModel Build(bool useScale)
        {
            var model = new Model();
            var shape = model.FreeParameter("shape", commonShape ? null : pair);
            var scale = model.FreeParameter("scale", commonShape ? pair : null);
            var law = useScale ? Gamma.FromShapeAndScale(shape, scale) : new Gamma(shape, 1 / scale);
            model.Parameter("time", law, pair);
            model.Observe("wait", law, [0.2, 6]);
            return model.Compile();
        }
    }

    [Fact]
    public void ConstantScalesPairWithTheirRows()
    {
        var law = Gamma.FromShapeAndScale(2, Expr.Constant([0.25, 2]));
        // The density is x exp(-x / s) / s².
        var expected = Math.Log(0.5 * 16) - 2 + Math.Log(3.0 / 4) - 1.5;
        Assert.Equal(expected, LogDensity(model => model.Observe("wait", law, [0.5, 3])), 1e-13);
    }

    [Fact]
    public void AScaleWorksInAFitAPredictionAndAnUpdate()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var scale = model.Parameter("scale", new LogNormal(0, 0.5));
        model.Observe("wait", Gamma.FromShapeAndScale(3, scale), [0.3, 1.1, 0.6]);
        var fit = model.Sample(new NutsOptions(42) { Chains = 2, Warmup = 100, Draws = 100 }, cancellationToken: token);
        Assert.Equal("Gamma", model.LogLikelihood(fit, "wait", token).Distribution);

        var batch = fit.BeginUpdate();
        batch.Observe("later", Gamma.FromShapeAndScale(3, batch.Retain("scale")), [0.7]);
        var updated = batch.Update(cancellationToken: token);
        // The mean uses the scale itself, so it does not round twice.
        Assert.Equal(updated["scale"].Draws().Select(s => 3 * s),
            batch.PredictExpectedResponse(updated, token)["later"].Draws());
    }

    [Fact]
    public void InvalidConstantsNameTheArgumentOfTheFactory()
    {
        var x = new Model().FreeParameter("x");
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, -0.0, 0 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("shape", () => Gamma.FromShapeAndScale(bad, 1));
            Assert.Throws<ArgumentOutOfRangeException>("shape", () => Gamma.FromShapeAndScale(bad, x));
            Assert.Throws<ArgumentOutOfRangeException>("scale", () => Gamma.FromShapeAndScale(1, bad));
            Assert.Throws<ArgumentOutOfRangeException>("scale", () => Gamma.FromShapeAndScale(x, bad));
        }

        Assert.Throws<ArgumentOutOfRangeException>("scale", () => Gamma.FromShapeAndScale(1, Expr.Constant([1, 0])));
        Assert.Throws<ArgumentNullException>("shape", () => Gamma.FromShapeAndScale(default, 1));
        Assert.Throws<ArgumentNullException>("scale", () => Gamma.FromShapeAndScale(1, default));
        Assert.Throws<ArgumentNullException>("scale", () => Gamma.FromShapeAndScale(1, (Expr)null!));
    }

    [Fact]
    public void AnInputInAnotherOrderIsNamedAsTheCallerWroteIt()
    {
        var model = new Model();
        var shape = model.FreeParameter("shape", new Dimension("site", ["a", "b"]));
        var scale = model.FreeParameter("scale", new Dimension("site", ["b", "a"]));
        var error = Assert.Throws<ArgumentException>(() =>
            model.Observe("wait", Gamma.FromShapeAndScale(shape, scale), [1, 2]));
        Assert.Contains("'shape' and 'scale'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(1e-310)]
    [InlineData(3e-308)]
    [InlineData(double.MaxValue)]
    public void AScaleWorksWhereItsReciprocalDoesNotFit(double scale)
    {
        // At shape one the log density is -log(s) - x / s. For the logarithm of x, it is log(x / s) - x / s.
        var law = Gamma.FromShapeAndScale(1, scale);
        Assert.Equal(-Math.Log(scale) - 1, LogDensity(model => model.Observe("wait", law, [scale])), 1e-11);
        var prior = new Model();
        prior.Parameter("wait", law);
        Assert.Equal(-1, prior.Compile().Evaluate([Math.Log(scale)], new double[1]), 1e-11);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALargeShapeKeepsTheMeanThatTheScaleGives(bool expression)
    {
        // The standard deviation is the mean times 2⁻⁵⁸, far less than the rounding error of a rate. The mean is exactly 3.
        var shape = Math.ScaleB(1, 116);
        var scale = 3 / shape;
        // By Stirling's formula the log density at the mean is log(a / 2π) / 2 - log(3). The next term is 1 / (12 a).
        var expected = (58 * Math.Log(2)) - (0.5 * Math.Log(2 * Math.PI)) - Math.Log(3);
        var model = new Model();
        var x = model.FreeParameter("x");
        model.AddLogDensity(-x * x);
        model.Observe("wait", Gamma.FromShapeAndScale(shape, expression ? scale * (1 + x) : scale), [3]);
        Assert.Equal(expected, model.Compile().Evaluate([0], new double[1]), 1e-12);
        // Dividing the values by 3 gives mean one, where the rate is exact.
        var unit = LogDensity(other => other.Observe("wait", new Gamma(shape, rate: shape), [1]));
        Assert.Equal(unit - Math.Log(3), expected, 1e-12);
    }

    [Fact]
    public void ASharedScaleHasTheGradientOfARepeatedOne()
    {
        // Each row adds 0.75 u to the slope for a rate. Three of these overflow.
        var u = Math.ScaleB(1, 1023);
        var x = u / 4;
        foreach (var unit in new[] { Expr.Constant(u), Expr.Constant([u, u, u]) })
        {
            var model = new Model();
            var t = model.FreeParameter("t");
            model.Observe("wait", Gamma.FromShapeAndScale(1, t * unit), [x, x, x]);
            var gradient = new double[1];
            // Each row has log density -log(t u) - 1 / (4 t), with slope -1 / t + 1 / (4 t²).
            Assert.Equal(-3 * ((1023 * Math.Log(2)) + 0.25), model.Compile().Evaluate([1], gradient), 1e-10);
            Assert.Equal(-2.25, gradient[0], 1e-13);
        }
    }

    [Fact]
    public void DrawsUseTheScaleItself()
    {
        static double[] Draw(Gamma law)
        {
            var model = new Model();
            model.Parameter("x", law);
            return model.SamplePrior(50, 11, TestContext.Current.CancellationToken)["x"].Draws();
        }

        var unit = Draw(new Gamma(2.5, rate: 1));
        foreach (var scale in new[] { 0.3, 7, 1e-300, 1e300 })
        {
            var draws = Draw(Gamma.FromShapeAndScale(2.5, scale));
            Assert.All(unit.Zip(draws), pair => Assert.Equal(1, pair.Second / scale / pair.First, 1e-12));
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void AFitRejectsAScaleExpressionThatIsNotPositive(double scale)
    {
        foreach (var observed in new[] { false, true })
        {
            var model = new Model();
            var law = Gamma.FromShapeAndScale(2, model.FreeParameter("scale"));
            if (observed)
            {
                model.Observe("wait", law, [1]);
                Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([scale], new double[1]));
            }
            else
            {
                model.Parameter("wait", law);
                Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([scale, 0], new double[2]));
            }
        }
    }

    [Theory]
    [InlineData(1e-300, true)]
    [InlineData(1e-310, false)]
    public void AFitRejectsAScaleExpressionWhoseSlopeDoesNotFit(double unit, bool fits)
    {
        // At shape 2 and x = s, the log density is -log(s) - 1 and its slope for s is -1 / s. For t, the slope is -1.
        var model = new Model();
        model.Observe("wait", Gamma.FromShapeAndScale(2, model.FreeParameter("t") * unit), [unit]);
        var gradient = new double[1];
        var actual = model.Compile().Evaluate([1], gradient);
        if (fits)
        {
            Assert.Equal(-Math.Log(unit) - 1, actual, 1e-11);
            Assert.Equal(-1, gradient[0], 1e-13);
        }
        else
        {
            Assert.Equal(double.NegativeInfinity, actual);
        }

        // A constant scale needs no slope, so both work.
        var law = Gamma.FromShapeAndScale(2, unit);
        Assert.Equal(-Math.Log(unit) - 1, LogDensity(other => other.Observe("wait", law, [unit])), 1e-11);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void ADrawNeedsAPositiveScale(double factor)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var x = model.Parameter("x", new Uniform(0.5, 1));
        model.Outcome("wait", Gamma.FromShapeAndScale(2, x * factor), 1);
        var draws = model.SamplePrior(5, 7, token);
        var error = Assert.Throws<ArithmeticException>(() => model.Simulate(draws, 8, token));
        Assert.Contains("Invalid shape or scale for 'wait'", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(draws, token));

        var prior = new Model();
        prior.Parameter("wait", Gamma.FromShapeAndScale(2, prior.Parameter("x", new Uniform(0.5, 1)) * factor));
        Assert.Throws<ArithmeticException>(() => prior.SamplePrior(5, 7, token));

        var batch = draws.BeginUpdate();
        batch.Observe("later", Gamma.FromShapeAndScale(2, batch.Retain("x") * factor), [1]);
        Assert.Throws<ArithmeticException>(() => batch.Update(cancellationToken: token));
    }
}
