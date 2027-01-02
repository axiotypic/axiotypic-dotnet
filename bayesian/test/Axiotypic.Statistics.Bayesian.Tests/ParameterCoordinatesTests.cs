// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ParameterCoordinatesTests
{
    private static readonly string[] s_sites = ["north", "south", "east", "west"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // One value or four. Each input of the prior is one parameter for all of them or one for each.
    private static Model Declare(bool studentT, bool several, bool byElement, ParameterCoordinates? coordinates, bool observed = true)
    {
        var model = new Model();
        var sites = several ? new Dimension("site", s_sites) : null;
        var inputs = byElement ? sites : null;
        var mean = model.Parameter("mean", new Normal(0, 2), inputs);
        var spread = model.Parameter("spread", new HalfNormal(1), inputs);
        RealDistribution prior = studentT
            ? new StudentT(model.Parameter("freedom", new Gamma(6, 1), inputs), mean, spread) : new Normal(mean, spread);
        var level = coordinates is { } choice
            ? model.Parameter("level", prior, sites, choice) : model.Parameter("level", prior, sites);
        if (observed)
        {
            model.Observe("y", new Normal(level, 0.5), several ? [1.2, -0.3, 0.4, 2.5] : [1.2]);
        }

        return model;
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void BothFormsHaveTheSameDensityAfterTheChangeOfVariables(bool studentT, bool several, bool byElement)
    {
        var values = Declare(studentT, several, byElement, ParameterCoordinates.Values).Compile();
        var standardized = Declare(studentT, several, byElement, ParameterCoordinates.Standardized).Compile();
        var (length, inputs) = (several ? 4 : 1, byElement ? 4 : 1);
        double[] mean = [.. new[] { 0.4, -0.7, 1.1, 0.2 }.Take(inputs)];
        double[] spread = [.. new[] { 0.6, 1.3, 0.25, 2 }.Take(inputs)];
        double[] freedom = studentT ? [.. new[] { 3.5, 8, 2.2, 20 }.Take(inputs)] : [];
        double[] z = [.. new[] { 0.8, -1.4, 2.1, 0 }.Take(length)];
        double[] level = [.. z.Select((value, i) => mean[byElement ? i : 0] + (spread[byElement ? i : 0] * value))];

        // A positive parameter moves as its logarithm. That part is the same in both forms.
        double[] shared = [.. mean, .. spread.Select(value => Math.Log(value)), .. freedom.Select(value => Math.Log(value))];
        var logScale = Enumerable.Range(0, length).Sum(i => Math.Log(spread[byElement ? i : 0]));
        var gradient = new double[shared.Length + length];
        Assert.Equal(values.Evaluate([.. shared, .. level], gradient) + logScale,
            standardized.Evaluate([.. shared, .. z], gradient), 1e-10);
        GraphTests.CheckGradient(standardized, [.. shared, .. z]);
        Assert.All(LevelAt(standardized, [.. shared, .. z]), (value, i) => Assert.Equal(level[i], value, 1e-14));
    }

    private static double[] LevelAt(CompiledModel model, double[] position)
    {
        var variables = model.Outputs.Select(o =>
            new VariableDraws(1, 1, o.Name, o.Expression.Length, o.Dimension, null, true)).ToArray();
        model.EvaluateOutputs(position, new double[model.OutputWorkspaceLength], variables, 0, 0, 0);
        var level = variables.Single(v => v.Name == "level");
        return [.. Enumerable.Range(0, level.Length).Select(i => level.Draws(i)[0])];
    }

    // The probability below a draw, given the inputs of the same draw, is uniform on [0, 1].
    [Theory]
    [InlineData(false, ParameterCoordinates.Values)]
    [InlineData(false, ParameterCoordinates.Standardized)]
    [InlineData(true, ParameterCoordinates.Values)]
    [InlineData(true, ParameterCoordinates.Standardized)]
    public void PriorDrawsHaveTheStatedDistribution(bool studentT, ParameterCoordinates coordinates)
    {
        const int Draws = 20_000;
        var draws = Declare(studentT, several: true, byElement: true, coordinates).SamplePrior(Draws, 9, Token);
        var limit = 5 / Math.Sqrt(Draws);
        for (var site = 0; site < 4; site++)
        {
            var (first, second) = (0.0, 0.0);
            for (var i = 0; i < Draws; i++)
            {
                var draw = draws.GetDraw(0, i);
                var z = (draw["level", site] - draw["mean", site]) / draw["spread", site];
                var below = (studentT ? new StudentTDistribution(draw["freedom", site]).CumulativeProbability(z)
                    : NormalDistribution.Standard.CumulativeProbability(z)) - 0.5;
                first += below / Draws;
                second += below * below / Draws;
            }

            // A uniform value has variance 1/12, and its squared distance from 1/2 has variance 1/180.
            Assert.InRange(first, -limit / Math.Sqrt(12), limit / Math.Sqrt(12));
            Assert.InRange(second - (1.0 / 12), -limit / Math.Sqrt(180), limit / Math.Sqrt(180));
        }
    }

    [Fact]
    public void ValuesIsTheFormOfTheOtherMethods()
    {
        AssertSameDraws(Declare(true, true, false, null), Declare(true, true, false, ParameterCoordinates.Values));
        var groups = GroupIndex.Create(Series.Create(["b", "a", "b"], name: "group"), ["a", "b"]);
        AssertSameDraws(DeclareBy(null), DeclareBy(ParameterCoordinates.Values));

        // A prior without a standardized form works here.
        var model = new Model();
        model.Parameter("rate", new Gamma(2, 1), null, ParameterCoordinates.Values);
        Assert.Equal(["rate"], model.Compile().Parameters.Select(p => p.Name));

        Model DeclareBy(ParameterCoordinates? coordinates)
        {
            var created = new Model();
            var effect = coordinates is { } choice ? created.ParameterBy("effect", new Normal(1, 2), groups, choice)
                : created.ParameterBy("effect", new Normal(1, 2), groups);
            created.Observe("y", new Normal(effect[groups], 1), [1, 2, 3]);
            return created;
        }

        static void AssertSameDraws(Model expected, Model actual)
        {
            var (left, right) = (Fit(expected), Fit(actual));
            Assert.Equal(left.Variables.Select(v => v.Name), right.Variables.Select(v => v.Name));
            Assert.All(left.Variables, variable => Assert.All(Enumerable.Range(0, variable.Length),
                i => Assert.Equal(variable.Draws(i), right[variable.Name].Draws(i))));
        }
    }

    [Fact]
    public void StandardizedValuesKeepTheNameTheElementsAndTheGrouping()
    {
        var groups = GroupIndex.Create(Series.Create(["b", "a", "b"], name: "group"), ["a", "b", "c"]);
        var model = new Model();
        var scope = model.Scope("study");
        var spread = scope.Parameter("spread", new HalfNormal(1));
        var effect = scope.ParameterBy("effect", new Normal(3, spread), groups, ParameterCoordinates.Standardized);
        var single = scope.Parameter("single", new StudentT(4, 0, 2), null, ParameterCoordinates.Standardized);
        model.Observe("y", new Normal(effect[groups] + single, 1), [1, 2, 3]);
        model.Outcome("next", new Normal(effect[groups.Map(["c", "a"])], 1), 2);
        Assert.Equal(["study.spread", "study.effect.z", "study.single.z"], model.Compile().Parameters.Select(p => p.Name));
        var fit = Fit(model);
        Assert.Equal("study.effect[b]", fit["study.effect"].Summary(1, 0.95, Token).Name);
        Assert.Equal("study.effect.z[b]", fit["study.effect.z"].Summary(1, 0.95, Token).Name);
        var predicted = model.PredictExpectedResponse(fit, Token);
        for (var i = 0; i < fit.Draws; i++)
        {
            var draw = fit.GetDraw(0, i);
            Assert.Equal(3 + (draw["study.spread"] * draw["study.effect.z", 2]), draw["study.effect", 2], 12);
            Assert.Equal(2 * draw["study.single.z"], draw["study.single"], 12);
            Assert.Equal(draw["study.effect", 2], predicted.GetDraw(0, i)["next", 0], 12);
            Assert.Equal(draw["study.effect", 0], predicted.GetDraw(0, i)["next", 1], 12);
        }
    }

    // The scale is x + 1, or x + 1 for one element only. A negative scale would only change the sign of a standardized value.
    [Theory]
    [InlineData(false, false, ParameterCoordinates.Values)]
    [InlineData(false, false, ParameterCoordinates.Standardized)]
    [InlineData(false, true, ParameterCoordinates.Standardized)]
    [InlineData(true, false, ParameterCoordinates.Values)]
    [InlineData(true, false, ParameterCoordinates.Standardized)]
    [InlineData(true, true, ParameterCoordinates.Standardized)]
    public void ACalculatedScaleMustBePositive(bool studentT, bool oneElement, ParameterCoordinates coordinates)
    {
        var (model, _, level) = Create();
        CheckRejection(model.Compile());
        model.Outcome("next", new Normal(level, 1), 3);
        CheckRejection(model.Compile());
        model.Observe("y", new Normal(level, 1), [1, 2, 3]);
        CheckRejection(model.Compile());
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(200, 1, Token));

        // A best fit leaves the density of the priors out, and still keeps the scale valid. The data settle x here, and an
        // observation of -2 would put the scale at -1.
        Assert.Equal(1, Assert.IsType<BestFit>(FindBestFit(1).Value)["x"].Value, 1e-6);
        Assert.IsType<SearchStopped>(FindBestFit(-2).Value);

        BestFitResult FindBestFit(double observed)
        {
            var (fitted, x, values) = Create();
            fitted.Observe("measured", new Normal(x, 1), [observed]);
            fitted.Observe("y", new Normal(values, 1), [-1, 0, 1]);
            return fitted.FitMaximumLikelihood(new BestFitOptions(1) { Searches = 1 }, [[0, 0, 0, 0]], Token);
        }

        (Model Model, Expr X, Expr Level) Create()
        {
            var created = new Model();
            var x = created.Parameter("x", new Normal(0, 1));
            var scale = oneElement ? Functions.Concat(Expr.Constant([2, 3]), x + 1) : x + 1;
            RealDistribution prior = studentT ? new StudentT(5, 0.5, scale) : new Normal(0.5, scale);
            return (created, x, created.Parameter("level", prior, new Dimension("site", 3), coordinates));
        }

        static void CheckRejection(CompiledModel compiled)
        {
            GraphTests.CheckGradient(compiled, [0.25, 0.5, -1, 2]);
            var gradient = new double[4];
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1, 0.5, -1, 2], gradient));
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1.5, 0.5, -1, 2], gradient));
        }
    }

    public static MatrixTheoryData<bool, bool, ParameterCoordinates> Locations =>
        new([false, true], [false, true], Enum.GetValues<ParameterCoordinates>());

    // The location is the logarithm of x, so it has no value where x is negative.
    [Theory]
    [MemberData(nameof(Locations))]
    public void ACalculatedLocationMustBeDefined(bool studentT, bool oneElement, ParameterCoordinates coordinates)
    {
        // Nothing reads the level at first, and then only a prediction does.
        var (model, _, level) = Create();
        CheckRejection(model.Compile());
        model.Outcome("next", new Normal(level, 1), 3);
        CheckRejection(model.Compile());
        var fit = model.Sample(new NutsOptions(3) { Chains = 2, Warmup = 100, Draws = 50 }, cancellationToken: Token);
        Assert.All(fit["x"].Draws(), x => Assert.InRange(x, 0, double.MaxValue));
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(200, 1, Token));
        model.Observe("y", new Normal(level, 1), [1, 2, 3]);
        CheckRejection(model.Compile());

        Assert.Equal(1, Assert.IsType<BestFit>(FindBestFit(1).Value)["x"].Value, 1e-6);
        Assert.IsType<SearchStopped>(FindBestFit(-2).Value);

        BestFitResult FindBestFit(double observed)
        {
            var (fitted, x, values) = Create();
            fitted.Observe("measured", new Normal(x, 1), [observed]);
            fitted.Observe("y", new Normal(values, 1), [-1, 0, 1]);
            return fitted.FitMaximumLikelihood(new BestFitOptions(1) { Searches = 1 }, [[0.5, 0, 0, 0]], Token);
        }

        (Model Model, Expr X, Expr Level) Create()
        {
            var created = new Model();
            var x = created.Parameter("x", new Normal(0, 1));
            var location = oneElement ? Functions.Concat(Expr.Constant([2, 3]), Functions.Log(x)) : Functions.Log(x);
            RealDistribution prior = studentT ? new StudentT(5, location, 1) : new Normal(location, 1);
            return (created, x, created.Parameter("level", prior, new Dimension("site", 3), coordinates));
        }

        static void CheckRejection(CompiledModel compiled)
        {
            GraphTests.CheckGradient(compiled, [0.25, 0.5, -1, 2]);
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1, 0.5, -1, 2], new double[4]));
        }
    }

    // A parameter has the groups and names of its own declaration, and not those of the mean or the scale.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void BothFormsPassOnTheSameGroupsAndNames(bool inMean, bool inScale)
    {
        string[] keys = ["a", "b"];
        var first = GroupIndex.Create(Series.Create(["a", "b", "b"], name: "first"), keys);
        var second = GroupIndex.Create(Series.Create(["b", "a", "b"], name: "second"), keys);
        var ordered = new Dimension("site", ["Leeds", "York"]);
        var reversed = new Dimension("site", ["York", "Leeds"]);
        Dimension?[] dimensions = [null, new("site", 2), ordered, reversed, new("city", ["Bath", "Hull"]),
            new("city", ["Hull", "Bath"]), Dimension.ForGroups(first), Dimension.ForGroups(second)];
        var accepted = 0;
        foreach (var input in dimensions)
        {
            foreach (var own in dimensions[1..])
            {
                foreach (var next in dimensions[1..])
                {
                    var outcomes = Enum.GetValues<ParameterCoordinates>().Select(form => Use(input, own!, next!, form)).ToArray();
                    Assert.Equal(outcomes[0], outcomes[1]);
                    accepted += outcomes[0].Count(c => c == '1');
                }
            }
        }

        Assert.InRange(accepted, 1, int.MaxValue);

        // Says which of several uses the model accepts: the declaration, two lookups, arithmetic and another prior.
        string Use(Dimension? input, Dimension own, Dimension next, ParameterCoordinates form)
        {
            var model = new Model();
            var given = model.Parameter("given", new HalfNormal(1), input);
            Expr? level = null;
            return string.Concat(new Action[]
            {
                () => level = model.Parameter("level", new Normal(inMean ? given : 0, inScale ? given : 1), own, form),
                () => _ = level![first],
                () => _ = level![second],
                () => _ = level! + model.Parameter("other", new Normal(0, 1), next),
                () => model.Parameter("next", new Normal(level!, 1), next),
                () => model.Deterministic("copy", level!, next),
            }.Select(action => Accepts(action) ? '1' : '0'));

            bool Accepts(Action action)
            {
                try
                {
                    action();
                    return true;
                }
                catch (Exception e) when (e is ArgumentException or NullReferenceException)
                {
                    return false;
                }
            }
        }
    }

    // One value has no groups of its own, even if its mean and scale belong to the only group of a grouping.
    [Theory]
    [InlineData(ParameterCoordinates.Values)]
    [InlineData(ParameterCoordinates.Standardized)]
    public void OneValueDoesNotJoinTheGroupOfItsInputs(ParameterCoordinates coordinates)
    {
        var groups = GroupIndex.Create(Series.Create(["a", "a"], name: "group"), ["a"]);
        var model = new Model();
        var given = model.ParameterBy("given", new HalfNormal(1), groups);
        var level = model.Parameter("level", new Normal(given, given), null, coordinates);
        Assert.Throws<ArgumentException>("groups", () => level[groups]);
        var draws = model.SamplePrior(1, 1, Token);
        Assert.NotNull(draws["given"].Dimension);
        Assert.Null(draws["level"].Dimension);
    }

    // The checks read a parameter but add nothing to the density, which would be flat without a prior.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AParameterWithoutAPriorThatOnlySetsAnInputIsRefused(bool inScale)
    {
        var model = new Model();
        var input = Functions.Exp(model.FreeParameter("input"));
        var prior = inScale ? new Normal(0, input) : new Normal(input, 1);
        var level = model.Parameter("level", prior, new Dimension("site", 3), ParameterCoordinates.Standardized);
        model.Outcome("next", new Normal(level, 1), 3);
        Assert.Throws<InvalidOperationException>(model.Compile);
        Assert.Throws<InvalidOperationException>(model.CopyForRefit().Compile);
        model.Observe("y", new Normal(level, 1), [1, 2, 3]);
        GraphTests.CheckGradient(model.Compile(), [0.3, 0.5, -1, 2]);
    }

    [Fact]
    public void StartingValuesNameTheSampledValues()
    {
        var model = Declare(false, true, false, ParameterCoordinates.Standardized);
        var options = new NutsOptions(3) { Chains = 1, Warmup = 20, Draws = 10 };
        var error = Assert.Throws<ArgumentException>(() => model.Sample(options,
            [new Dictionary<string, double[]> { ["level"] = [1, 2, 3, 4] }], cancellationToken: Token));
        Assert.Contains("'level' is a calculation", error.Message, StringComparison.Ordinal);
        _ = model.Sample(options, [new Dictionary<string, double[]> { ["level.z"] = [1, 2, 3, 4] }], cancellationToken: Token);
    }

    [Theory]
    [InlineData(ParameterCoordinates.Values, ParameterCoordinates.Standardized)]
    [InlineData(ParameterCoordinates.Standardized, ParameterCoordinates.Values)]
    public void ASavedPosteriorNeedsTheFormOfItsFit(ParameterCoordinates saved, ParameterCoordinates declared)
    {
        var model = Create(saved);
        var fit = Fit(model);
        var loaded = Reload(fit);
        Assert.Throws<ArgumentException>(() => Create(declared).PredictExpectedResponse(loaded, Token));
        Assert.Equal(model.PredictExpectedResponse(fit, Token)["next"].Draws(1),
            Create(saved).PredictExpectedResponse(loaded, Token)["next"].Draws(1));

        static Model Create(ParameterCoordinates coordinates)
        {
            var created = new Model();
            var spread = created.Parameter("spread", new HalfNormal(1));
            var level = created.Parameter("level", new Normal(0, spread), new Dimension("site", 2), coordinates);
            created.Observe("y", new Normal(level, 1), [1, 2]);
            created.Outcome("next", new Normal(level, 1), 2);
            return created;
        }
    }

    // A score for a new group draws the value of that group again, so it can name the values or what the sampler moved.
    [Fact]
    public void AScoreForANewGroupCanNameEitherValues()
    {
        var groups = GroupIndex.Create(Series.Create(["b", "a", "b"], name: "group"), ["a", "b"]);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(1, model.Parameter("spread", new HalfNormal(1))), groups,
            ParameterCoordinates.Standardized);
        model.Observe("y", new Normal(level[groups], 1), [1, 2, 3]);
        var fit = Fit(model);
        var scores = model.LogLikelihood(fit, "y", "level", Token);
        var values = Flat(scores.AsTensorSpan());
        Assert.Equal(values, Flat(model.LogLikelihood(fit, "y", "level.z", Token).AsTensorSpan()));

        // Group a has one reading, 2. Its variance is that of the levels plus that of a reading.
        Assert.Equal([1, 0], scores.Units);
        Assert.All(fit["spread"].Draws().ToArray(), (spread, draw) =>
            Assert.Equal(new NormalDistribution(1, Math.Sqrt(1 + (spread * spread))).LogDensity(2), values[(2 * draw) + 1], 1e-9));
    }

    [Fact]
    public void AnInvalidCallLeavesTheModelUnchanged()
    {
        const ParameterCoordinates Form = ParameterCoordinates.Standardized;
        var model = new Model();
        var sites = new Dimension("site", 3);
        var pair = model.Parameter("pair", new HalfNormal(1), new Dimension("pair", 2));
        model.Parameter("used", new Normal(0, 1));
        model.Parameter("taken.z", new Normal(0, 1));
        var foreign = new Model().Parameter("scale", new HalfNormal(1));
        var normal = new Normal(0, 1);
        var count = model.Compile().Parameters.Count;
        Assert.Throws<ArgumentNullException>("name", () => model.Parameter(null!, normal, sites, Form));
        Assert.Throws<ArgumentException>("name", () => model.Parameter(" ", normal, sites, Form));
        Assert.Throws<ArgumentException>("name", () => model.Parameter("used", normal, sites, Form));
        Assert.Throws<ArgumentException>("name", () => model.Parameter("taken", normal, sites, Form));
        Assert.Throws<ArgumentException>("name", () => model.Root.Parameter("a.b", normal, sites, Form));
        Assert.Throws<ArgumentNullException>("prior", () => model.Parameter("new", null!, sites, Form));
        Assert.Throws<ArgumentException>("prior", () => model.Parameter("new", new Normal(0, pair), sites, Form));
        Assert.Throws<ArgumentException>("prior", () => model.Parameter("new", new Normal(0, pair), null, Form));
        Assert.Throws<ArgumentException>("prior", () => model.Parameter("new", new Normal(0, foreign), sites, Form));
        Assert.Throws<ArgumentException>("prior", () => model.Parameter("new", new StudentT(foreign, 0, 1), sites, Form));
        Assert.Throws<ArgumentOutOfRangeException>("coordinates",
            () => model.Parameter("new", normal, sites, (ParameterCoordinates)2));
        Assert.Throws<ArgumentNullException>("groups", () => model.ParameterBy("new", normal, null!, Form));
        foreach (var prior in new RealDistribution[] { new Gamma(2, 1), new HalfNormal(1), new Truncated(normal, -1, 1) })
        {
            var error = Assert.Throws<ArgumentException>("prior", () => model.Parameter("new", prior, sites, Form));
            Assert.Contains("Use Normal or StudentT", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(count, model.Compile().Parameters.Count);
        model.Parameter("new", normal, sites, Form);
        Assert.Equal(count + 1, model.Compile().Parameters.Count);
    }

    // Both forms have the same posterior, so the difference between two means is only Monte Carlo error.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(false)]
    [InlineData(true)]
    public void BothFormsGiveTheSamePosterior(bool studentT)
    {
        var means = Simulate(30, studentT, rows: 16, seed: 2351);
        var fits = new[] { ParameterCoordinates.Values, ParameterCoordinates.Standardized }.Select((coordinates, i) =>
        {
            var fit = Groups(means, studentT, rows: 16, coordinates).Sample(
                new NutsOptions((ulong)(35 + i)) { Warmup = 1000, Draws = 4000, TargetAcceptance = 0.95 }, cancellationToken: Token);
            var check = fit.CheckSampling();
            Assert.True(check.Passed, $"{coordinates}. {check}");
            return fit;
        }).ToArray();
        foreach (var name in new[] { "mean", "spread", "level" })
        {
            for (var i = 0; i < fits[0][name].Length; i++)
            {
                var left = fits[0][name].Summary(i, 0.95, Token);
                var right = fits[1][name].Summary(i, 0.95, Token);
                var error = Math.Sqrt(Math.Pow(left.MonteCarloStandardError, 2) + Math.Pow(right.MonteCarloStandardError, 2));
                Assert.True(Math.Abs(left.Mean - right.Mean) <= 5 * error, $"{left} {right}");
            }
        }
    }

    // One dataset can pass on one platform and fail on another, so the limits are for the totals.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1, ParameterCoordinates.Standardized)]
    [InlineData(256, ParameterCoordinates.Values)]
    public void TheBetterFormDependsOnTheRowsPerGroup(int rows, ParameterCoordinates better)
    {
        var passed = new bool[20];
        Parallel.For(0, passed.Length, new ParallelOptions { CancellationToken = Token }, i =>
        {
            var coordinates = i % 2 == 0 ? better : 1 - better;
            passed[i] = Groups(Simulate(30, false, rows, (ulong)(i / 2)), false, rows, coordinates)
                .Sample(new NutsOptions((ulong)i) { MaxDegreeOfParallelism = 1 }, cancellationToken: Token).CheckSampling().Passed;
        });
        Assert.InRange(passed.Where((_, i) => i % 2 == 0).Count(p => p), 9, 10);
        Assert.InRange(passed.Where((_, i) => i % 2 == 1).Count(p => p), 0, 4);
    }

    // The average of the rows of each group. Group means have standard deviation 1, and single readings have 2.
    private static double[] Simulate(int groups, bool studentT, int rows, ulong seed)
    {
        var rng = new Philox((2_351UL << 32) | seed);
        var effects = new StudentTDistribution(4);
        return [.. Enumerable.Range(0, groups).Select(_ => 0.5 + (studentT ? effects.Sample(rng) : NormalDistribution.Standard.Sample(rng))
            + (2 / Math.Sqrt(rows) * NormalDistribution.Standard.Sample(rng)))];
    }

    private static Model Groups(double[] means, bool studentT, int rows, ParameterCoordinates coordinates)
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 5));
        var spread = model.Parameter("spread", new HalfNormal(2));
        RealDistribution prior = studentT ? new StudentT(4, mean, spread) : new Normal(mean, spread);
        var level = model.Parameter("level", prior, new Dimension("group", means.Length), coordinates);
        model.Observe("y", new Normal(level, 2 / Math.Sqrt(rows)), means);
        return model;
    }
}
