// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Compares a caller's copy of each built-in distribution with the original, wherever a model accepts one.</summary>
public sealed class CustomDistributionTests
{
    private static readonly double[] s_observed = [0.35, 0.8, 0.12, 0.61];
    private static readonly double[] s_factors = [0.5, 1, 2, 3];
    private static readonly Dimension s_site = new("site", 3);

    public static TheoryData<string> Names => ["Normal", "HalfNormal", "LogNormal", "Beta"];

    // How much a copy can differ, as a part of the size of the result. Only a copy of the normal distribution has the same
    // operations in the same order in every place, so only it has the same bits.
    private static double Rounding(string name) => name == "Normal" ? 0 : 1e-12;

    [Theory]
    [MemberData(nameof(Names))]
    public void ACopyHasTheSameDensityAndGradientAsAPrior(string name)
    {
        foreach (var dimension in new[] { null, s_site })
        {
            var pair = Pair(name, (model, create) =>
                model.Parameter("x", create(model.Parameter("input", new LogNormal(0.2, 0.4))), dimension));
            Assert.Equal(pair.Original.Parameters, pair.Copy.Parameters);
            CheckSameDensity(pair.Original, pair.Copy, Rounding(name));
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ACopyHasTheSameDensityAndGradientForData(string name)
    {
        // A copy of the half-normal distribution also has the same bits here. Its constant is added to each term, as in the
        // original, and data need no change of variables.
        var rounding = name == "HalfNormal" ? 0 : Rounding(name);
        var pair = Pair(name, (model, create) => model.Observe("y",
            create(model.Parameter("input", new LogNormal(0.2, 0.4)) * Expr.Constant(s_factors)), s_observed));
        CheckSameDensity(pair.Original, pair.Copy, rounding);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ACopyGivesTheSamePriorDrawsMeansAndOutcomes(string name)
    {
        var token = TestContext.Current.CancellationToken;
        // The copy returns the value. The model takes its logarithm or log odds, which the originals of these two draw.
        var rounding = name is "Normal" or "HalfNormal" ? 0 : 1e-12;
        var pair = Pair(name, (model, create) =>
        {
            var input = model.Parameter("input", new LogNormal(0.2, 0.4));
            model.Parameter("x", create(input), s_site);
            // Something after the copy shows that it used as many random numbers as the original.
            model.Parameter("after", new Normal(0, 1));
            model.Observe("y", create(input * Expr.Constant(s_factors)), s_observed);
            model.Outcome("next", create(input), 2);
        });
        var original = pair.Original.SamplePrior(500, 17, token);
        var copy = pair.Copy.SamplePrior(500, 17, token);
        CheckSameDraws(original, copy, ["input", "after"], 0);
        CheckSameDraws(original, copy, ["x"], rounding);
        CheckSameDraws(pair.Original.Simulate(original, 5, token), pair.Copy.Simulate(copy, 5, token), ["y", "next"], rounding);
        CheckSameDraws(pair.Original.Predict(original, token), pair.Copy.Predict(copy, token), ["y", "next"], 1e-15);
    }

    [Fact]
    public void ACopyOfTheNormalDistributionGivesTheSameFitAndScoreBitForBit()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new NutsOptions(41) { Chains = 3, Warmup = 200, Draws = 200 };
        var pair = Pair("Normal", (model, create) =>
        {
            var spread = model.Parameter("spread", new LogNormal(0, 0.4));
            var sites = model.Parameter("sites", create(spread), s_site);
            model.Observe("y", create(spread * Expr.Constant(s_factors)), s_observed);
            model.Observe("z", new Normal(Functions.Gather(sites, [0, 1, 2, 0]), 1), s_observed);
        });
        var original = pair.Original.Sample(options, cancellationToken: token);
        var copy = pair.Copy.Sample(options, cancellationToken: token);
        CheckSameDraws(original, copy, ["spread", "sites"], 0);

        // The same seed gives the same draws with one worker and with several.
        var alone = pair.Copy.Sample(options with { MaxDegreeOfParallelism = 1 }, cancellationToken: token);
        CheckSameDraws(alone, copy, ["spread", "sites"], 0);

        var first = pair.Original.LogLikelihood(original, "y", token);
        var second = pair.Copy.LogLikelihood(copy, "y", token);
        Assert.Equal(first.Distribution, second.Distribution);
        Assert.Equal(first.Kind, second.Kind);
        Assert.Equal(first.Values, second.Values);
        Assert.Equal(first.Loo(token).Pointwise, second.Loo(token).Pointwise);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ACopyGivesTheSameLogLikelihoodsAndLeaveOneOutScore(string name)
    {
        var token = TestContext.Current.CancellationToken;
        // One model holds both, so that both scores use the same draws.
        var model = new Model();
        var input = model.Parameter("input", new LogNormal(0, 0.5)) * Expr.Constant(s_factors);
        model.Observe("original", Original(name, input), s_observed);
        model.Observe("copy", Copy(name, input), s_observed);
        var fit = model.Sample(new NutsOptions(9) { Chains = 2, Warmup = 200, Draws = 300 }, cancellationToken: token);
        var original = model.LogLikelihood(fit, "original", token);
        var copy = model.LogLikelihood(fit, "copy", token);
        Assert.Equal(name, copy.Distribution);
        var rounding = name is "Normal" or "HalfNormal" ? 0 : 1e-12;
        CheckClose(original.Values, copy.Values, rounding);
        CheckClose([.. original.Loo(token).Pointwise.Select(unit => unit.Elpd)],
            [.. copy.Loo(token).Pointwise.Select(unit => unit.Elpd)], 10 * rounding);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void AScopeAndAnUpdateAcceptACopy(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var pair = Pair(name, (model, create) =>
        {
            var scope = model.Scope("study");
            var input = scope.Parameter("input", new LogNormal(0, 0.3));
            scope.Parameter("x", create(input), s_site);
            scope.Observe("y", create(input), s_observed);
        });
        CheckSameDensity(pair.Original, pair.Copy, Rounding(name));

        UpdatedPosterior Update(Func<Expr, RealDistribution> create)
        {
            var source = new Model();
            source.Parameter("input", new LogNormal(0, 0.3));
            var batch = source.SamplePrior(200, 3, token).BeginUpdate();
            var input = batch.Retain("input");
            var x = batch.Parameter("x", create(input), s_site);
            batch.Observe("y", create(input), s_observed);
            batch.Observe("z", new Normal(x, 1), [0.2, 0.4, 0.6]);
            return batch.ResampleAndMove(batch.Update(drawsEach: 2, smooth: false, cancellationToken: token), 2, 0.2,
                cancellationToken: token) is { } moved && moved["x"].Draws().All(double.IsFinite)
                ? batch.Update(drawsEach: 2, smooth: false, cancellationToken: token)
                : throw new InvalidOperationException();
        }

        var original = Update(input => Original(name, input));
        var copy = Update(input => Copy(name, input));
        CheckSameDraws(original, copy, ["input", "x"], 1e-12);
        CheckClose(original.Weights(), copy.Weights(), 1e-9);
    }

    [Theory]
    [InlineData("HalfNormal")]
    [InlineData("LogNormal")]
    [InlineData("Beta")]
    public void AGroupSpreadAcceptsACopy(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var groups = GroupIndex.Create(Series.Create(["a", "b", "a", "b"], name: "school"), ["a", "b"]);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1, 2]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([1, 2, 3, 4], 5), Link.Logit)
            .WithVarying(groups, design, Covariance.Unstructured);
        var pair = Pair(name, (model, create) =>
        {
            var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
            var prior = GaussianGroupPrior.Correlated([create(0.7), create(1.2)], CorrelationPrior.Lkj(2));
            model.Observe("y", spec, beta, [model.GroupEffects("s", spec.Varying[0], prior)]);
        });
        CheckSameDensity(pair.Original, pair.Copy, Rounding(name));
        CheckSameDraws(pair.Original.SamplePrior(50, 4, token), pair.Copy.SamplePrior(50, 4, token),
            ["s.slope.scale", "s.slope.effect"], 1e-12);
        Assert.Throws<ArgumentException>("scales", () => GaussianGroupPrior.Diagonal(Copy("Normal", 1)));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void ASavedFileWorksWithACopyThatIsDeclaredAgain(string name)
    {
        var token = TestContext.Current.CancellationToken;
        Model Declare()
        {
            var model = new Model();
            var input = model.Parameter("input", new LogNormal(0, 0.3));
            model.Parameter("x", Copy(name, input), s_site);
            model.Observe("y", Copy(name, input), s_observed);
            return model;
        }

        var model = Declare();
        var fit = model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 100, Draws = 50 }, cancellationToken: token);
        using var file = new MemoryStream();
        fit.WithLogLikelihoods(model.LogLikelihood(fit, "y", token)).Save(file);
        file.Position = 0;
        var loaded = ParameterDraws.Load<Posterior>(file);
        Assert.Equal(name, loaded.LogLikelihood("y").Distribution);
        CheckSameDraws(fit, loaded, ["input", "x"], 0);
        CheckSameDraws(model.Simulate(fit, 6, token), Declare().Simulate(loaded, 6, token), ["y"], 0);

        // The file keeps the coordinate but not the distribution, so another support is an error.
        var other = new Model();
        other.Parameter("input", new LogNormal(0, 0.3));
        other.Parameter("x", name == "Normal" ? new HalfNormal(1) : new Normal(0, 1), s_site);
        other.Observe("y", new Normal(0, 1), s_observed);
        Assert.Throws<ArgumentException>(() => other.Simulate(loaded, 6, token));
    }

    // The hand-written prior of the Eight Schools model leaves out ln(2 / (5 π)).
    [Fact]
    public void AHalfCauchyPriorMatchesOneWrittenByHandUpToItsConstant()
    {
        var token = TestContext.Current.CancellationToken;
        var written = new Model();
        var logTau = written.Parameter("log_tau");
        var ratio = Functions.Exp(logTau) / 5;
        written.AddLogDensity(logTau - Functions.Log(1 + (ratio * ratio)));
        var model = new Model();
        model.Parameter("tau", HalfCauchy(5));
        var (first, second) = (written.Compile(), model.Compile());
        double[] expected = [0], actual = [0];
        for (var u = -30.0; u <= 30; u += 0.37)
        {
            var difference = second.Evaluate([u], actual) - first.Evaluate([u], expected);
            Assert.Equal(Math.Log(2 / (5 * Math.PI)), difference, 1e-12);
            Assert.Equal(expected[0], actual[0], 1e-12);
        }

        // The quartiles of a half-Cauchy distribution are its scale times the tangents of π / 8, π / 4 and 3π / 8. With
        // 40,000 draws, a share differs from its expected value by more than 0.0145 less than once in 10⁷ seeds.
        var draws = model.SamplePrior(40_000, 12, token)["tau"].Draws();
        foreach (var share in new[] { 0.25, 0.5, 0.75 })
        {
            var quantile = 5 * Math.Tan(Math.PI / 2 * share);
            Assert.Equal(share, draws.Count(tau => tau <= quantile) / 40_000.0, 0.0145);
        }
    }

    // The README has the same model and values.
    [Fact]
    public void TheReadmeExampleFitsASkewedDistribution()
    {
        static CustomDistribution Gumbel(Expr location, Expr scale) => new("Gumbel", Support.Real, inputs: [location, scale],
            logDensity: x =>
            {
                var z = (x - location) / scale;
                return -z - Functions.Exp(-z) - Functions.Log(scale);
            },
            draw: (inputs, rng) => inputs[0] - (inputs[1] * Math.Log(-Math.Log(rng.NextDouble()))),
            mean: location + (0.5772156649 * scale));

        var token = TestContext.Current.CancellationToken;
        Gumbel(3, 0.5).CheckDensity();
        Gumbel(3, 0.5).CheckDraws(seed: 1);
        double[] levels = [3.1, 2.8, 3.9, 3.3, 2.9, 4.6, 3.2, 3.0, 3.6, 2.7];
        var river = new Model();
        var typical = river.Parameter("typical", new Normal(3, 2));
        var spread = river.Parameter("spread", new HalfNormal(1));
        river.Observe("level", Gumbel(typical, spread), levels);
        river.Outcome("next", Gumbel(typical, spread), count: 1);
        var width = river.Parameter("width", new CustomDistribution("HalfCauchy", Support.NonNegative, inputs: [],
            logDensity: x => Math.Log(2 / Math.PI) - Functions.Log(1 + (x * x)),
            draw: (inputs, rng) => Math.Tan(Math.PI / 2 * rng.NextDouble())));
        Assert.Equal(1, width.Length);

        Assert.Equal(1000, river.SamplePrior(draws: 1000, seed: 1, token).Draws);
        var fit = river.Sample(new NutsOptions(2) { Chains = 2, Draws = 500 }, cancellationToken: token);
        var next = river.Simulate(fit, seed: 3, token)["next"].Draws();
        // The mean of the distribution at the mean of the data is 3.3.
        Assert.InRange(next.Average(), 3.0, 3.7);
        Assert.Equal(levels.Length, river.LogLikelihood(fit, "level", token).Loo(token).Pointwise.Count);
    }

    [Fact]
    public void AMixtureHasALogLikelihoodForEachObservation()
    {
        var token = TestContext.Current.CancellationToken;
        double[] readings = [1.2, 1.9, 2.3, 4.6, 5.2, 3.5];
        var model = new Model();
        var share = model.Parameter("share", new Beta(2, 2));
        var low = model.Parameter("low", new Normal(3, 3));
        var gap = model.Parameter("gap", new HalfNormal(3));
        model.Observe("y", TwoNormals(share, low, low + gap, 0.6), readings);
        model.Parameter("next", TwoNormals(share, low, low + gap, 0.6));
        var target = model.Compile();
        GraphTests.CheckGradient(target, [0.3, 1.8, 1.1, 2.2]);
        var fit = model.Sample(new NutsOptions(5) { Chains = 2, Warmup = 200, Draws = 200 }, cancellationToken: token);
        var log = model.LogLikelihood(fit, "y", token);
        static double Gaussian(double x, double mean) =>
            Math.Exp(-0.5 * Math.Pow((x - mean) / 0.6, 2)) / (0.6 * Math.Sqrt(2 * Math.PI));
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            var (p, m, g) = (Value("share"), Value("low"), Value("gap"));
            for (var row = 0; row < readings.Length; row++)
            {
                var expected = Math.Log((p * Gaussian(readings[row], m)) + ((1 - p) * Gaussian(readings[row], m + g)));
                Assert.Equal(expected, log.AsTensorSpan()[1, draw, row], 1e-10 * Math.Max(1, Math.Abs(expected)));
            }

            double Value(string name) => fit[name].ChainValues(1)[draw, 0];
        }

        Assert.All(log.Loo(token).Pointwise, unit => Assert.True(double.IsFinite(unit.Elpd)));
        Assert.Equal(200, model.Simulate(fit, 3, token)["y"].DrawsPerChain);
        TwoNormals(0.3, -1, 2, 0.5).CheckDraws(8);

        // The half-normal part has no value below 0, so the total loses the mass that the other part has there.
        var partial = new CustomDistribution("Partial", Support.Real, [], x => Functions.LogAddExp(
            Math.Log(0.5) + new Normal(0, 1).LogDensity(x), Math.Log(0.5) + new HalfNormal(1).LogDensity(x)));
        Assert.Contains("adds up to 0.75", Assert.Throws<InvalidOperationException>(partial.CheckDensity).Message,
            StringComparison.Ordinal);
    }

    // A component sees the values as an expression. For a parameter it reaches the coordinate behind them.
    [Theory]
    [MemberData(nameof(Names))]
    public void TheDensityOfAnExpressionMatchesThatOfFixedValues(string name)
    {
        foreach (var distribution in new[] { Original(name, 1.3), Copy(name, 1.3) })
        {
            var wrapped = new CustomDistribution("Wrapped", distribution.Support, [], distribution.LogDensity);
            var direct = new Model();
            direct.Parameter("x", distribution, s_site);
            var indirect = new Model();
            indirect.Parameter("x", wrapped, s_site);
            CheckSameDensity(direct.Compile(), indirect.Compile(), 1e-12);

            // Any other expression, here a scaled one whose value no operation reveals.
            var model = new Model();
            var position = model.Parameter("position");
            model.AddLogDensity(distribution.LogDensity(0.4 * position));
            var target = model.Compile();
            var expected = Functions.Sum(distribution.LogDensity([0.4 * 0.9]));
            Assert.Equal(CompiledModel.Evaluator(expected)(0), target.Evaluate([0.9], new double[1]), 1e-13);
            GraphTests.CheckGradient(target, [0.9]);
            var outside = target.Evaluate([-0.9], new double[1]);
            Assert.Equal(name == "Normal", double.IsFinite(outside));
            if (name != "Normal")
            {
                Assert.Throws<ArgumentException>("values", () => distribution.LogDensity(Expr.Constant(-1)));
            }

            // One value can meet an input with many values.
            var several = name == "Normal" ? new Normal(0.3, Expr.Constant([1, 2, 3])) : Original(name, Expr.Constant([1, 2, 3]));
            Assert.Equal(3, several.LogDensity(position).Length);
        }
    }

    // This density has no logarithm that would fail on its own for a value outside the support.
    [Fact]
    public void TheDensityOfAnExpressionOutsideTheSupportRejectsThePosition()
    {
        foreach (var (support, inside, outside) in new (Support, double[], double[])[]
        {
            (Support.Real, [-5, 0, 5], []),
            (Support.Positive, [0.1, 5], [0, -0.1]),
            (Support.NonNegative, [0.1, 5], [0, -0.1]),
            (Support.Unit, [0.1, 0.9], [0, -0.1, 1, 1.1]),
        })
        {
            var flat = new CustomDistribution("Flat", support, [], x => 0 * x);
            var model = new Model();
            model.AddLogDensity(flat.LogDensity(model.Parameter("x")));
            var target = model.Compile();
            Assert.All(inside, x => Assert.Equal(0, target.Evaluate([x], new double[1])));
            Assert.All(outside, x => Assert.Equal(double.NegativeInfinity, target.Evaluate([x], new double[1])));
        }
    }

    private static (CompiledModel Original, CompiledModel Copy) Pair(string name,
        Action<Model, Func<Expr, RealDistribution>> declare)
    {
        var (original, copy) = (new Model(), new Model());
        declare(original, input => Original(name, input));
        declare(copy, input => Copy(name, input));
        return (original.Compile(), copy.Compile());
    }

    private static void CheckSameDensity(CompiledModel original, CompiledModel copy, double rounding)
    {
        var random = new Philox(5, 0);
        var expected = new double[original.CoordinateCount];
        var actual = new double[original.CoordinateCount];
        for (var i = 0; i < 300; i++)
        {
            double[] point = [.. expected.Select(_ => 6 * random.NextDouble() - 3)];
            var density = original.Evaluate(point, expected);
            Assert.True(double.IsFinite(density));
            // Terms that cancel can be as large as the largest derivative.
            var scale = Math.Max(1, expected.Max(Math.Abs));
            Assert.Equal(density, copy.Evaluate(point, actual), rounding * Math.Max(scale, Math.Abs(density)));
            for (var j = 0; j < actual.Length; j++)
            {
                Assert.Equal(expected[j], actual[j], rounding * scale);
            }
        }
    }

    private static void CheckSameDraws(DrawSet original, DrawSet copy, string[] names, double rounding)
    {
        foreach (var name in names)
        {
            for (var element = 0; element < original[name].Length; element++)
            {
                CheckClose(original[name].Draws(element), copy[name].Draws(element), rounding);
            }
        }
    }

    private static void CheckClose(double[] expected, double[] actual, double rounding)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], rounding * Math.Max(1, Math.Abs(expected[i])));
        }
    }

    private static RealDistribution Original(string name, Expr input) => name switch
    {
        "Normal" => new Normal(0.3, input),
        "HalfNormal" => new HalfNormal(input),
        "LogNormal" => new LogNormal(0.3, input),
        _ => new Beta(input, 1.7),
    };

    /// <summary>Writes each distribution as a caller could, with the public members alone.</summary>
    internal static CustomDistribution Copy(string name, Expr input) => name switch
    {
        "Normal" => new(name, Support.Real, [0.3, input], x => Gaussian(x, 0.3, input),
            (inputs, rng) => Math.FusedMultiplyAdd(inputs[1], NormalDistribution.Standard.Sample(rng), inputs[0]), 0.3),
        "HalfNormal" => new(name, Support.NonNegative, [input], x => Gaussian(x, 0, input) + Math.Log(2),
            (inputs, rng) => inputs[0] * Math.Abs(NormalDistribution.Standard.Sample(rng)), Math.Sqrt(2 / Math.PI) * input),
        "LogNormal" => new(name, Support.Positive, [0.3, input],
            x => Gaussian(Functions.Log(x), 0.3, input) - Functions.Log(x),
            (inputs, rng) => Math.Exp(Math.FusedMultiplyAdd(inputs[1], NormalDistribution.Standard.Sample(rng), inputs[0])),
            Functions.Exp(0.3 + (0.5 * (input * input)))),
        _ => new(name, Support.Unit, [input, 1.7],
            x => Functions.LogGamma(input + 1.7) - Functions.LogGamma(input) - Functions.LogGamma(1.7)
                + ((input - 1) * Functions.Log(x)) + ((1.7 - 1) * Functions.Log(1 - x)),
            (inputs, rng) =>
            {
                var first = PositiveAndUnitPriorTests.NextLogGamma(rng, inputs[0]);
                return 1 / (1 + Math.Exp(PositiveAndUnitPriorTests.NextLogGamma(rng, inputs[1]) - first));
            },
            input / (input + 1.7)),
    };

    internal static CustomDistribution HalfCauchy(Expr scale) => new("HalfCauchy", Support.NonNegative, [scale],
        x => Math.Log(2 / Math.PI) - Functions.Log(scale) - Functions.Log(1 + (x / scale * (x / scale))),
        (inputs, rng) => inputs[0] * Math.Tan(Math.PI / 2 * rng.NextDouble()));

    internal static CustomDistribution TwoNormals(Expr share, Expr first, Expr second, Expr sd) =>
        new("TwoNormals", Support.Real, [share, first, second, sd],
            x => Functions.LogAddExp(Functions.Log(share) + new Normal(first, sd).LogDensity(x),
                Functions.Log(1 - share) + new Normal(second, sd).LogDensity(x)),
            (inputs, rng) => new NormalDistribution(rng.NextDouble() < inputs[0] ? inputs[1] : inputs[2], inputs[3]).Sample(rng));

    private static Expr Gaussian(Expr x, Expr mean, Expr sd)
    {
        var z = (x - mean) / sd;
        return (-0.5 * (z * z)) - Functions.Log(sd) - (0.5 * Math.Log(2 * Math.PI));
    }
}
