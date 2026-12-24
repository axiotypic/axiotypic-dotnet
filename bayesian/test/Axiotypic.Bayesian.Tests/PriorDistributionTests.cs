// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Axiotypic.Bayesian;

/// <summary>Checks what every prior shares: its graph, its random values and the places that accept it.</summary>
public sealed class PriorDistributionTests
{
    private const int Site = 3;
    private static readonly Dimension s_site = new("site", Site);

    public static TheoryData<string> Priors =>
        ["Normal", "HalfNormal", "LogNormal", "Beta", "StudentT", "HalfStudentT", "HalfCauchy", "Gamma",
            "Exponential"];

    // The hand-built factors are the graphs that the priors have always produced. Any other order of the additions could
    // change the last bit of the density, and so every draw of a fit.
    [Theory]
    [InlineData("Normal")]
    [InlineData("HalfNormal")]
    [InlineData("LogNormal")]
    [InlineData("Beta")]
    public void APriorHasTheSameDensityAndDrawsAsItsFactorWrittenByHand(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var options = new NutsOptions(83) { Chains = 2, Warmup = 100, Draws = 50 };
        foreach (var dimension in new[] { null, s_site })
        {
            var model = new Model();
            model.Parameter("x", Create(name, model.Parameter("input", new LogNormal(0.2, 0.4))), dimension);
            var original = new Model();
            var log = original.Parameter("input");
            original.AddLogDensity(Functions.Sum(new Normal(0.2, 0.4).LogTerms(log)));
            original.AddLogDensity(Factor(name, Functions.Exp(log), original.Parameter("x", dimension)));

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
                "Beta" => PosteriorVariable.Logistic,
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
                var next = Next(name, 2.5, rng);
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
            using Axiotypic.Modeling;
            using Axiotypic.Numerics;
            using static Axiotypic.Modeling.Formulas.SeriesFormula;
            static class Consumer
            {
                public static Expr Declare({{type}} model, Expr x, CountDistribution any) => model.Parameter("x", {{prior}});
            }
            """, cancellationToken: token)).GetDiagnostics(token)
            .Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id)];

        foreach (var type in new[] { "Model", "ModelScope", "UpdateModel" })
        {
            // The same source compiles with a continuous distribution, so nothing else is wrong with it. No name clashes
            // with one that a program is likely to import as well.
            foreach (var prior in new[]
            {
                "new Normal(0, x)", "new HalfNormal(x)", "new LogNormal(0, x)", "new Beta(x, 2)", "new StudentT(x, 0, 1)",
                "new HalfStudentT(3, x)", "new HalfCauchy(x)", "new Gamma(x, 2)", "new Exponential(x)",
            })
            {
                Assert.Empty(Errors(type, prior));
            }

            foreach (var prior in new[] { "new BetaBinomial(x, 2)", "BinomialLikelihood.FromLogit(x)",
                "new NegativeBinomial(x, 1)", "any" })
            {
                Assert.Equal(["CS1503"], Errors(type, prior));
            }
        }
    }

    // Each expected number came from R 4.3, SciPy and PyMC with the calls that the README lists, which agree to 14 digits.
    [Fact]
    public void TheParametersMatchThoseOfOtherPrograms()
    {
        foreach (var (distribution, expected) in new (RealDistribution, double)[]
        {
            (new StudentT(3, 0.5, 2), -1.92069340079746), (new HalfStudentT(3, 2), -1.43245524343934),
            (new HalfCauchy(2), -1.68850660975508), (new Gamma(3, 2), -0.952449136755769),
            (new Exponential(2), -2.70685281944005),
        })
        {
            Check(expected, model => model.Observe("y", distribution, [1.7]));
        }

        Check(-2.26381879996829, model => model.Observe("y", new NegativeBinomial(4, 0.3), Response.Poisson([5])));

        static void Check(double expected, Action<Model> observe)
        {
            var model = new Model();
            model.Parameter("unused", new Normal(0, 1));
            var before = model.Compile().Evaluate([0], new double[1]);
            observe(model);
            Assert.Equal(expected, model.Compile().Evaluate([0], new double[1]) - before, 12);
        }
    }

    [Fact]
    public void AFixedInputOutOfRangeNamesTheArgument()
    {
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("sd", () => new Normal(0, bad));
            Assert.Throws<ArgumentOutOfRangeException>("scale", () => new HalfNormal(bad));
            Assert.Throws<ArgumentOutOfRangeException>("logSd", () => new LogNormal(0, bad));
            Assert.Throws<ArgumentOutOfRangeException>("alpha", () => new Beta(bad, 1));
            Assert.Throws<ArgumentOutOfRangeException>("beta", () => new Beta(1, bad));
            Assert.Throws<ArgumentOutOfRangeException>("degreesOfFreedom", () => new StudentT(bad, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>("scale", () => new StudentT(3, 0, bad));
            Assert.Throws<ArgumentOutOfRangeException>("degreesOfFreedom", () => new HalfStudentT(bad, 1));
            Assert.Throws<ArgumentOutOfRangeException>("scale", () => new HalfStudentT(3, bad));
            Assert.Throws<ArgumentOutOfRangeException>("scale", () => new HalfCauchy(bad));
            Assert.Throws<ArgumentOutOfRangeException>("shape", () => new Gamma(bad, 1));
            Assert.Throws<ArgumentOutOfRangeException>("rate", () => new Gamma(1, bad));
            Assert.Throws<ArgumentOutOfRangeException>("rate", () => new Exponential(bad));
        }

        Assert.Throws<ArgumentOutOfRangeException>("mean", () => new Normal(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>("logMean", () => new LogNormal(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>("location", () => new StudentT(3, double.NaN, 1));
        Assert.Throws<ArgumentNullException>("location", () => new StudentT(3, null!, 1));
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
            ("likelihood", () => model.Observe("x", foreign, [0.5])),
            ("distribution", () => model.Outcome("x", foreign, 1)),
            ("prior", () => model.Scope("part").Parameter("x", foreign)),
            ("prior", () => batch.Parameter("x", foreign)),
            ("likelihood", () => batch.Observe("x", foreign, [0.5])),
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
        Assert.Throws<ArgumentException>("likelihood", () => model.Observe("x", new HalfNormal(pair), [1d, 2, 3]));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("x", new HalfNormal(pair), 3));
        foreach (var bad in new[] { foreign, pair })
        {
            Assert.Throws<ArgumentException>("likelihood", () => model.Observe("x", new BetaBinomial(bad, 1), counts));
            Assert.Throws<ArgumentException>("likelihood", () => model.Observe("x", BinomialLikelihood.FromLogit(bad), counts));
            Assert.Throws<ArgumentException>("distribution", () => model.Outcome("x", new BetaBinomial(bad, 1), [5, 5, 5]));
            Assert.Throws<ArgumentException>("distribution",
                () => model.Outcome("x", BinomialLikelihood.FromLogit(bad), [5, 5, 5]));

            // A regression builds its own distribution, which the caller never sees.
            Assert.Throws<ArgumentException>("standardDeviation", () => model.Observe("x", spec, beta, standardDeviation: bad));
            Assert.Throws<ArgumentException>("standardDeviation", () => model.Observe("x", design, beta, [1, 2, 3], bad));
            Assert.Throws<ArgumentException>("standardDeviation",
                () => model.Outcome("x", spec, design, beta, standardDeviation: bad));
        }

        Assert.Throws<ArgumentException>("coefficients", () => model.Observe("x", spec, foreignBeta, standardDeviation: 1));
        Assert.Throws<ArgumentException>("coefficients", () => model.Observe("x", design, foreignBeta, [1, 2, 3], 1));
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviation",
            () => model.Outcome("x", spec, design, beta, standardDeviation: 0));
        model.Observe("x", spec, beta, standardDeviation: 1);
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
        "StudentT" => new StudentT(3, 0.3, input),
        "HalfStudentT" => new HalfStudentT(input, 0.6),
        "HalfCauchy" => new HalfCauchy(input),
        "Gamma" => new Gamma(input, 1.7),
        "Exponential" => new Exponential(input),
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
    private static double Next(string name, double input, IRandomSource rng)
    {
        if (name == "Beta")
        {
            var logit = PositiveAndUnitPriorTests.NextLogGamma(rng, input) - PositiveAndUnitPriorTests.NextLogGamma(rng, 1.7);
            return 1 / (1 + Math.Exp(-logit));
        }

        if (name == "Gamma")
        {
            return Math.Exp(PositiveAndUnitPriorTests.NextLogGamma(rng, input)) / 1.7;
        }

        if (name == "Exponential")
        {
            return -Math.Log(PositiveAndUnitPriorTests.NextOpen(rng)) / input;
        }

        var z = NormalDistribution.Standard.Sample(rng);
        return name switch
        {
            "StudentT" => 0.3 + (input * StudentTTests.Next(z, 3, rng)),
            "HalfStudentT" => 0.6 * Math.Abs(StudentTTests.Next(z, input, rng)),
            "HalfCauchy" => input * Math.Abs(StudentTTests.Next(z, 1, rng)),
            "Normal" => 0.3 + (input * z),
            "HalfNormal" => Math.Abs(input * z),
            _ => Math.Exp(0.3 + (input * z)),
        };
    }
}
