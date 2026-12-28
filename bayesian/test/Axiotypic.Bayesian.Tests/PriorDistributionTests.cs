// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.RandomNumbers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Bayesian;

/// <summary>Checks what every prior shares: its graph, its random values and the places that accept it.</summary>
public sealed class PriorDistributionTests
{
    private const int Site = 3;
    private static readonly Dimension s_site = new("site", Site);

    public static TheoryData<string> Priors => ["Normal", "HalfNormal", "LogNormal", "Beta"];

    // The hand-built factors are the graphs that the priors have always produced. Any other order of the additions could
    // change the last bit of the density, and so every draw of a fit.
    [Theory]
    [MemberData(nameof(Priors))]
    public void APriorHasTheSameDensityAndDrawsAsItsFactorWrittenByHand(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var options = new NutsOptions(83) { Chains = 2, Warmup = 100, Draws = 50 };
        foreach (var dimension in new[] { null, s_site })
        {
            var model = new Model();
            model.Parameter("x", Create(name, model.Parameter("input", new LogNormal(0.2, 0.4))), dimension);
            var original = new Model();
            var log = original.FreeParameter("input");
            original.AddLogDensity(Functions.Sum(new Normal(0.2, 0.4).LogTerms(log)));
            original.AddLogDensity(Factor(name, Functions.Exp(log), original.FreeParameter("x", dimension)));

            var actual = model.Compile();
            var expected = original.Compile();
            var random = new Philox(5, 0);
            var gradient = new double[actual.CoordinateCount];
            var expectedGradient = new double[actual.CoordinateCount];
            for (var i = 0; i < 200; i++)
            {
                double[] point = [.. gradient.Select(_ => (i < 100 ? 3 : 60) * ((2 * random.NextDouble()) - 1))];
                Assert.Equal(expected.Evaluate(point, expectedGradient), actual.Evaluate(point, gradient));
                Assert.Equal(expectedGradient, gradient);
            }

            var fit = model.Sample(options, cancellationToken: token);
            var coordinates = original.Sample(options, cancellationToken: token);
            Func<double, double> value = name switch
            {
                "Normal" => u => u,
                "Beta" => VariableDraws.Logistic,
                _ => Math.Exp,
            };
            for (var j = 0; j < (dimension?.Length ?? 1); j++)
            {
                Assert.Equal(coordinates["x"].Draws(j).Select(value), fit["x"].Draws(j));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Priors))]
    public void EveryKindOfModelAcceptsThePrior(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", Create(name, 2.5), s_site);
        var scoped = new Model();
        scoped.Scope("study").Parameter("x", Create(name, 2.5), s_site);
        double[] point = [0.3, -0.4, 1.2];
        Assert.Equal(model.Compile().Evaluate(point, new double[Site]), scoped.Compile().Evaluate(point, new double[Site]));
        var expected = model.SamplePrior(20, 7, token)["x"];
        var actual = scoped.SamplePrior(20, 7, token)["study.x"];
        Assert.Same(s_site, actual.Dimension);

        var batch = model.SamplePrior(20, 7, token).BeginUpdate();
        batch.Parameter("next", Create(name, 2.5), s_site);
        var updated = batch.Update(seed: 11, cancellationToken: token)["next"];
        Assert.Same(s_site, updated.Dimension);
        var rng = InferenceStreams.Create(11, InferenceOperation.Update, 1, 0);
        for (var draw = 0; draw < 20; draw++)
        {
            for (var j = 0; j < Site; j++)
            {
                Assert.Equal(expected.ChainValues(0)[draw, j], actual.ChainValues(0)[draw, j]);
                var next = Next(name, 2.5, 1.7, rng);
                Assert.Equal(next, updated.ChainValues(0)[draw, j], 1e-13 * Math.Max(1, Math.Abs(next)));
            }
        }
    }

    [Fact]
    public void ACountDistributionAsAPriorDoesNotCompile()
    {
        var token = TestContext.Current.CancellationToken;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Consumer", references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        string[] Errors(string type, string prior) => [.. compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText($$"""
            using Axiotypic.Bayesian;
            static class Consumer
            {
                public static Expr Declare({{type}} model, Expr x, SuccessDistribution successes,
                    CountDistribution counts) => model.Parameter("x", {{prior}});
            }
            """, cancellationToken: token)).GetDiagnostics(token)
            .Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id)];

        foreach (var type in new[] { "Model", "ModelScope", "UpdateModel" })
        {
            // The same source compiles with a continuous distribution, so nothing else is wrong with it.
            foreach (var prior in new[] { "new Normal(0, x)", "new HalfNormal(x)", "new LogNormal(0, x)", "new Beta(x, 2)" })
            {
                Assert.Empty(Errors(type, prior));
            }

            foreach (var prior in new[] { "new BetaBinomial(x, 2)", "new Binomial(Functions.Logistic(x))", "successes",
                "new Poisson(x)", "counts" })
            {
                Assert.Equal(["CS1503"], Errors(type, prior));
            }
        }
    }

    [Fact]
    public void AFixedInputOutOfRangeNamesTheArgument()
    {
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => new Normal(0, bad));
            Assert.Throws<ArgumentOutOfRangeException>("scale", () => new HalfNormal(bad));
            Assert.Throws<ArgumentOutOfRangeException>("logStandardDeviation", () => new LogNormal(0, bad));
            Assert.Throws<ArgumentOutOfRangeException>("alpha", () => new Beta(bad, 1));
            Assert.Throws<ArgumentOutOfRangeException>("beta", () => new Beta(1, bad));
        }

        Assert.Throws<ArgumentOutOfRangeException>("mean", () => new Normal(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>("logMean", () => new LogNormal(double.NaN, 1));
        Assert.Throws<ArgumentNullException>("prior", () => new Model().Parameter("x", (RealDistribution)null!));
    }

    [Fact]
    public void BetaShapesWhoseSumOverflowsAreRejected()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("x", new Beta(1e308, 1e308));
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([0], new double[1]));
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(1, 3, token));
    }

    [Theory]
    [MemberData(nameof(Priors))]
    public void AnInputFromAnotherModelIsRefusedEverywhere(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("input", new HalfNormal(1));
        var batch = model.SamplePrior(4, 1, token).BeginUpdate();
        var foreign = Create(name, new Model().Parameter("input", new HalfNormal(1)));
        foreach (var (parameter, declare) in new (string, Action)[]
        {
            ("prior", () => model.Parameter("x", foreign)),
            ("distribution", () => model.Observe("x", foreign, [0.5])),
            ("distribution", () => model.Outcome("x", foreign, 1)),
            ("prior", () => model.Scope("part").Parameter("x", foreign)),
            ("prior", () => batch.Parameter("x", foreign)),
            ("distribution", () => batch.Observe("x", foreign, [0.5])),
        })
        {
            var error = Assert.Throws<ArgumentException>(parameter, declare);
            Assert.StartsWith("The distribution refers to another model.", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(["input"], model.Compile().Parameters.Select(p => p.Name));
    }

    [Fact]
    public void AWrongInputNamesTheArgumentOfTheCaller()
    {
        var first = GroupIndex.Create(Series.Create(["a", "b", "a"], name: "school"), ["a", "b"]);
        var second = GroupIndex.Create(Series.Create(["c", "d", "d"], name: "class"), ["c", "d"]);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 3]), Link.Identity);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var bySchool = model.Parameter("bySchool", new HalfNormal(1), Dimension.ForGroups(first));
        var other = new Model();
        var foreign = other.Parameter("sd", new HalfNormal(1));
        var foreignBeta = other.Coefficients("beta", design.Schema, new Normal(0, 1));
        var pair = Expr.Constant([1, 2]);
        var counts = Response.Binomial([1, 2, 3], 5);

        Assert.Throws<ArgumentException>("prior", () => model.Parameter("x", new HalfNormal(pair)));
        Assert.Throws<ArgumentException>("prior",
            () => model.Parameter("x", new HalfNormal(bySchool), Dimension.ForGroups(second)));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("x", new HalfNormal(pair), [1d, 2, 3]));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("x", new HalfNormal(pair), 3));
        foreach (var bad in new[] { foreign, pair })
        {
            Assert.Throws<ArgumentException>("distribution", () => model.Observe("x", new BetaBinomial(bad, 1), counts));
            Assert.Throws<ArgumentException>("distribution", () => model.Observe("x", new Binomial(Functions.Logistic(bad)), counts));
            Assert.Throws<ArgumentException>("distribution", () => model.Outcome("x", new BetaBinomial(bad, 1), [5, 5, 5]));
            Assert.Throws<ArgumentException>("distribution",
                () => model.Outcome("x", new Binomial(Functions.Logistic(bad)), [5, 5, 5]));

            // A regression builds its own distribution, which the caller never sees.
            Assert.Throws<ArgumentException>("standardDeviation", () => model.Observe("x", spec, beta, standardDeviation: bad));
            Assert.Throws<ArgumentException>("standardDeviation",
                () => model.Outcome("x", spec, design, beta, standardDeviation: bad));
        }

        Assert.Throws<ArgumentException>("coefficients", () => model.Observe("x", spec, foreignBeta, standardDeviation: 1));
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviation",
            () => model.Outcome("x", spec, design, beta, standardDeviation: 0));
        model.Observe("x", spec, beta, standardDeviation: 1);
    }

    [Fact]
    public void ANamedInputPairsWithTheColumnsByPosition()
    {
        var design = new DesignMatrixBuilder().Continuous<double>("age", [-1, 0, 1]).Continuous<double>("dose", [2, 1, 4]).Build();
        double[] point = [0.3, -0.7, 1.1, -0.4];

        // A column name is a display label, so names in another order do not throw.
        Assert.Equal(Density(scale => scale, false), Density(scale => scale, true), 12);
        Assert.Equal(Density(scale => Functions.Gather(scale, [1, 0]), false),
            Density(scale => Functions.Gather(scale, [1, 0]), true), 12);
        Assert.NotEqual(Density(scale => scale, true), Density(scale => Functions.Gather(scale, [1, 0]), true), 3);

        double Density(Func<Expr, Expr> order, bool coefficients)
        {
            var model = new Model();
            var scale = order(model.Parameter("scale", new HalfNormal(1), new Dimension("column", ["dose", "age"])));
            if (coefficients)
            {
                model.Coefficients("beta", design.Schema, new Normal(0, scale));
            }
            else
            {
                model.Parameter("beta", new Normal(0, scale), new Dimension("column", 2));
            }

            return model.Compile().Evaluate(point, new double[4]);
        }
    }

    [Theory]
    [MemberData(nameof(Priors))]
    public void CoefficientsTakeAnyContinuousPrior(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([0.4, 0.9, 1.7]), Link.Identity);
        var model = new Model();
        var beta = model.Root.Coefficients("beta", design.Schema, Create(name, model.Parameter("input", new LogNormal(0.2, 0.4))));
        model.Observe("y", spec, beta, 1);

        // The same model without the design schema.
        var original = new Model();
        var values = original.Parameter("beta", Create(name, original.Parameter("input", new LogNormal(0.2, 0.4))),
            new Dimension("coefficient", 2));
        original.Observe("y", new Normal(Functions.Dot(design.AsTensorSpan(), values), 1), [0.4, 0.9, 1.7]);

        var actual = model.Compile();
        var expected = original.Compile();
        double[] point = [0.3, -0.4, 1.2];
        var gradient = new double[3];
        var expectedGradient = new double[3];
        Assert.Equal(expected.Evaluate(point, expectedGradient), actual.Evaluate(point, gradient), 12);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(expectedGradient[i], gradient[i], 12);
        }

        GraphTests.CheckGradient(actual, point);
        Assert.Same(design.Schema, actual.Parameters[1].Schema);
        Assert.Equal(expected.Parameters[1].Transform, actual.Parameters[1].Transform);

        // The labels, the scale of the prior and the draws survive a file. New evidence and new coefficients work too.
        var fit = model.Sample(new NutsOptions(12) { Chains = 2, Warmup = 50, Draws = 20 }, cancellationToken: token);
        using var stream = new MemoryStream();
        fit.Save(stream);
        stream.Position = 0;
        var loaded = ParameterDraws.Load<Posterior>(stream);
        Assert.Equal(fit["beta"].Draws(1), loaded["beta"].Draws(1));
        var update = loaded.BeginUpdate();
        var fitted = update.FittedCoefficients("beta");
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([2d], name: "x")];
        var rows = new RegressionSpec(fitted.Schema.Transform(frame), Response.Gaussian([2.1]), Link.Identity);
        update.Observe("more", rows, fitted, 1);
        var added = update.Coefficients("added", fitted.Schema, Create(name, 1.5));
        Assert.Equal(2, added.Values.Length);
        var draws = update.Update(2, 9, cancellationToken: token)["added"];
        Assert.Same(fitted.Schema, draws.Schema);
        Assert.All(draws.Draws(1), value => Assert.True(name switch
        {
            "Normal" => double.IsFinite(value),
            "Beta" => value is >= 0 and <= 1,
            _ => value > 0,
        }));
    }

    [Theory]
    [MemberData(nameof(Priors))]
    public void OneObjectCanServeSeveralDeclarationsAndModels(string name)
    {
        var shared = Create(name, 2.5);
        double[] point = [0.3, -0.4, 1.2, 0.7];
        foreach (var dimension in new[] { s_site, new Dimension("other", Site) })
        {
            var actual = new Model();
            actual.Parameter("one", shared);
            actual.Parameter("several", shared, dimension);
            actual.Observe("y", shared, [0.2, 0.6]);
            var expected = new Model();
            expected.Parameter("one", Create(name, 2.5));
            expected.Parameter("several", Create(name, 2.5), dimension);
            expected.Observe("y", Create(name, 2.5), [0.2, 0.6]);
            var gradient = new double[4];
            var expectedGradient = new double[4];
            Assert.Equal(expected.Compile().Evaluate(point, expectedGradient), actual.Compile().Evaluate(point, gradient));
            Assert.Equal(expectedGradient, gradient);
        }
    }

    [Fact]
    public void AGroupSpreadFromAnotherModelLeavesTheModelUnchanged()
    {
        var groups = GroupIndex.Create(Series.Create(["a", "b", "a"], name: "school"), ["a", "b"]);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Binomial([1, 2, 3], 5), Link.Logit)
            .WithVarying(groups, design, Covariance.Diagonal);
        var model = new Model();
        var size = model.Parameter("size", new HalfNormal(1));
        var foreign = new Model().Parameter("size", new HalfNormal(1));
        foreach (var bad in new[] { foreign, Expr.Constant([1, 2]) })
        {
            var prior = GaussianGroupPrior.Diagonal(new HalfNormal(size), new HalfNormal(bad));
            Assert.Throws<ArgumentException>("prior", () => model.GroupEffects("s", spec.Varying[0], prior));
            Assert.Equal(["size"], model.Compile().Parameters.Select(p => p.Name));
        }

        model.GroupEffects("s", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(size), new HalfNormal(size)));
        Assert.Equal(["size", "s.intercept.scale", "s.intercept.z", "s.slope.scale", "s.slope.z"],
            model.Compile().Parameters.Select(p => p.Name));
    }

    private static RealDistribution Create(string name, Expr input) => name switch
    {
        "Normal" => new Normal(0.3, input),
        "HalfNormal" => new HalfNormal(input),
        "LogNormal" => new LogNormal(0.3, input),
        _ => new Beta(input, 1.7),
    };

    private static Expr Factor(string name, Expr input, Expr u)
    {
        switch (name)
        {
            case "Normal":
                return Functions.Sum(new Normal(0.3, input).LogTerms(u));
            case "HalfNormal":
                return Functions.Sum(new Normal(0, input).LogTerms(Functions.Exp(u))) + (u.Length * Math.Log(2))
                    + Functions.Sum(u);
            case "LogNormal":
                return Functions.Sum(new Normal(0.3, input).LogTerms(u));
            default:
                var shapes = new Expr(Operation.Concat, 2, input, 1.7);
                return Functions.Sum(new Expr(Operation.BetaLogit, u.Length, u, shapes));
        }
    }

    // One value from the published methods, without the code under test.
    internal static double Next(string name, double input, double secondShape, IRandomSource rng)
    {
        if (name == "Beta")
        {
            var logit = PositiveAndUnitPriorTests.NextLogGamma(rng, input)
                - PositiveAndUnitPriorTests.NextLogGamma(rng, secondShape);
            return 1 / (1 + Math.Exp(-logit));
        }

        var z = NormalDistribution.Standard.Sample(rng);
        return name switch
        {
            "Normal" => 0.3 + (input * z),
            "HalfNormal" => Math.Abs(input * z),
            _ => Math.Exp(0.3 + (input * z)),
        };
    }
}
