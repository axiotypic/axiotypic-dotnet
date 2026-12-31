// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ZeroSumEffectsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Counts with one row for the first group, two for the second, three for the third, one for the fourth and so on.
    private static (GroupIndex<string> Groups, PoissonResponse Counts) Data(int groups)
    {
        string[] names = [.. Enumerable.Range(0, groups).Select(i => FormattableString.Invariant($"g{i:D2}"))];
        string[] rows = [.. names.SelectMany((name, i) => Enumerable.Repeat(name, 1 + (i % 3)))];
        int[] counts = [.. rows.Select((_, i) => (7 * i) % 11)];
        return (GroupIndex.Create(Series.Create(rows, name: "group"), names), Response.Poisson(counts));
    }

    // The effects of a matrix with K rows and K - 1 orthonormal columns that each add up to zero. Column j compares group
    // j + 1 with the average of the groups before it. The library uses another matrix.
    internal static Tensor<double> Helmert(int groups)
    {
        var matrix = Tensor.CreateFromShape<double>([groups, groups - 1]);
        for (var j = 0; j < groups - 1; j++)
        {
            var length = Math.Sqrt((j + 1.0) * (j + 2));
            for (var i = 0; i <= j; i++)
            {
                matrix[i, j] = 1 / length;
            }

            matrix[j + 1, j] = -(j + 1) / length;
        }

        return matrix;
    }

    private static Model Declare(int groups, Func<Model, Expr, Dimension, Expr> effects)
    {
        var (index, counts) = Data(groups);
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 2));
        var scale = model.Parameter("scale", new HalfNormal(1));
        var effect = effects(model, scale, Dimension.ForGroups(index));
        model.Observe("y", new Poisson(Functions.Exp(average + Functions.Gather(effect, index.Codes))), counts);
        return model;
    }

    internal static double[] EffectsAt(CompiledModel model, double[] position)
    {
        var output = Assert.Single(model.Outputs);
        var variable = new VariableDraws(1, 1, output.Name, output.Expression.Length, output.Dimension, null, true);
        model.EvaluateOutputs(position, new double[model.OutputWorkspaceLength], [variable], 0, 0, 0);
        return [.. Enumerable.Range(0, variable.Length).Select(i => variable.Draws(i)[0])];
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(30)]
    public void EveryDrawAddsUpToZero(int groups)
    {
        var model = Declare(groups, (m, scale, dimension) => m.ZeroSumEffects("group", scale, dimension));
        ParameterDraws[] sources =
        [
            model.SamplePrior(1000, 3, Token),
            model.Sample(new NutsOptions(4) { Chains = 2, Warmup = 200, Draws = 250 }, cancellationToken: Token),
        ];
        foreach (var source in sources)
        {
            Assert.Equal(groups, source["group"].Length);
            Assert.Equal(groups - 1, source["group.z"].Length);
            for (var chain = 0; chain < source.Chains; chain++)
            {
                for (var draw = 0; draw < source.Draws; draw++)
                {
                    var values = source.GetDraw(chain, draw);
                    double[] effects = [.. Enumerable.Range(0, groups).Select(i => values["group", i])];
                    var largest = effects.Max(Math.Abs);
                    Assert.True(largest > 0);
                    Assert.InRange(effects.Sum(), -1e-12 * largest, 1e-12 * largest);
                }
            }
        }
    }

    // Two matrices with orthonormal columns that each add up to zero differ by a rotation, which leaves the density of
    // independent standard normal values alone. So the densities agree where the effects do.
    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(30)]
    public void TheDensityEqualsThatOfAnotherMatrix(int groups)
    {
        var matrix = Helmert(groups);
        var actual = Declare(groups, (m, scale, dimension) => m.ZeroSumEffects("group", scale, dimension)).Compile();
        var expected = Declare(groups, (m, scale, _) =>
        {
            var z = m.Parameter("z", new Normal(0, 1), new Dimension("column", groups - 1));
            return m.Deterministic("group", scale * Functions.Dot(matrix.AsReadOnlyTensorSpan(), z));
        }).Compile();
        foreach (var scale in new[] { 0.05, 0.7, 3 })
        {
            double[] position = [0.4, Math.Log(scale), .. Enumerable.Range(0, groups - 1).Select(j => Math.Sin(1 + (2.0 * j)))];
            var effects = EffectsAt(actual, position);

            // Each column has length one, so its product with the effects gives back the value that it multiplies.
            double[] other = [0.4, Math.Log(scale), .. Enumerable.Range(0, groups - 1)
                .Select(j => Enumerable.Range(0, groups).Sum(i => matrix[i, j] * effects[i]) / scale)];
            Assert.All(EffectsAt(expected, other), (effect, i) => Assert.Equal(effect, effects[i], 1e-12));
            var gradient = new double[position.Length];
            Assert.Equal(expected.Evaluate(other, gradient), actual.Evaluate(position, gradient), 1e-10);
            GraphTests.CheckGradient(actual, position, 1e-6);
        }
    }

    // The mean of each effect is zero, so the average product of two effects estimates their covariance. For normal values
    // with covariance C, one product has variance C[i, i] C[j, j] + C[i, j]².
    [Theory]
    [InlineData(2, 0.5, false)]
    [InlineData(5, 2, false)]
    [InlineData(5, 2, true)]
    public void PriorDrawsHaveTheDocumentedCovariance(int groups, double standardDeviation, bool perEffect)
    {
        const int Draws = 40_000;

        // This factor gives each effect the standard deviation.
        var scale = perEffect ? standardDeviation * Math.Sqrt(groups / (groups - 1.0)) : standardDeviation;
        var model = new Model();
        model.ZeroSumEffects("group", scale, new Dimension("group", groups));
        var values = model.SamplePrior(Draws, 1596, Token)["group"];
        var variance = standardDeviation * standardDeviation * (perEffect ? 1 : 1 - (1.0 / groups));
        var covariance = -variance / (groups - 1);
        for (var i = 0; i < groups; i++)
        {
            var left = values.Draws(i);
            var limit = 5 * Math.Sqrt(variance / Draws);
            Assert.InRange(left.Average(), -limit, limit);
            for (var j = 0; j <= i; j++)
            {
                var right = values.Draws(j);
                var expected = i == j ? variance : covariance;
                var error = Math.Sqrt(((variance * variance) + (expected * expected)) / Draws);
                Assert.InRange(left.Zip(right, (x, y) => x * y).Average(), expected - (5 * error), expected + (5 * error));
            }
        }
    }

    // With the same number of rows in every group, the data on the average and on the effects separate. Both then have a
    // normal posterior that a hand calculation gives.
    [Fact]
    public void TheInterceptIsTheAverageOverTheGroups()
    {
        string[] site = ["A", "B", "C", "D", "A", "B", "C", "D", "A", "B", "C", "D"];
        double[] y = [3, 5, 4, 9, 2, 6, 5, 8, 4, 7, 3, 10];
        double[] siteMeans = [3, 6, 4, 9];
        const double GrandMean = 5.5;
        var sites = GroupIndex.Create(Series.Create(site, name: "site"), ["A", "B", "C", "D"]);
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 10));
        var effect = model.ZeroSumEffects("site", 2, Dimension.ForGroups(sites));
        model.Observe("y", new Normal(average + effect[sites], 1.5), y);
        var fit = model.Sample(new NutsOptions(17), cancellationToken: Token);
        var check = fit.CheckSampling();
        Assert.True(check.Passed, check.ToString());

        // Twelve readings with variance 2.25 and a prior with variance 100. The scale of the effects has no part in it.
        var precision = (12 / 2.25) + 0.01;
        AssertNear(fit["average"].Summary(0, 0.95, Token), 12 / 2.25 * GrandMean / precision, Math.Sqrt(1 / precision));

        // Three readings per site give its mean the variance 0.75, against 4 for the scale.
        var weight = 4 / 4.75;
        for (var i = 0; i < 4; i++)
        {
            AssertNear(fit["site"].Summary(i, 0.95, Token), weight * (siteMeans[i] - GrandMean),
                Math.Sqrt(weight * 0.75 * 0.75));
        }

        static void AssertNear(ElementSummary actual, double mean, double standardDeviation)
        {
            Assert.InRange(actual.Mean - mean, -5 * actual.MonteCarloStandardError, 5 * actual.MonteCarloStandardError);
            Assert.InRange(actual.StandardDeviation / standardDeviation, 0.9, 1.1);
        }
    }

    [Fact]
    public void TheEffectsKeepTheirNameAndTheOrderOfTheDimension()
    {
        var sites = GroupIndex.Create(Series.Create(["West", "East", "West"], name: "site"), ["West", "North", "East"]);
        var wave = new Dimension("wave", ["second", "first"]);
        var model = new Model();
        var site = model.ZeroSumEffects("site", 1, Dimension.ForGroups(sites));
        model.Scope("survey").ZeroSumEffects("wave", 1, wave);
        model.ZeroSumEffects("item", 1, new Dimension("item", 2));
        model.Deterministic("rows", site[sites]);
        Assert.Equal(["site.z", "survey.wave.z", "item.z"], model.Compile().Parameters.Select(p => p.Name));
        var draws = model.SamplePrior(20, 5, Token);
        Assert.Equal(["site[West]", "site[North]", "site[East]", "survey.wave[second]", "survey.wave[first]", "item[0]", "item[1]"],
            draws.Summary(cancellationToken: Token).Select(row => row.Name)
                .Where(name => !name.Contains(".z", StringComparison.Ordinal) && !name.StartsWith("rows", StringComparison.Ordinal)));
        Assert.Equal(draws["site"].Draws(0), draws["rows"].Draws(0));
        Assert.Equal(draws["site"].Draws(2), draws["rows"].Draws(1));
        Assert.Equal(draws["site"].Draws(0), draws["rows"].Draws(2));
        Assert.Same(wave, draws["survey.wave"].Dimension);

        // The names travel with the effects, so a prior notices when it would pair them with other groups.
        var other = new Model();
        var effect = other.ZeroSumEffects("wave", 1, wave);
        Assert.Throws<ArgumentException>("prior",
            () => other.Parameter("next", new Normal(effect, 1), new Dimension("wave", ["first", "second"])));
    }

    [Fact]
    public void AReloadedPosteriorPredictsAtTheFittedGroups()
    {
        var fit = Fit(Declare());
        var loaded = Reload(fit);
        Assert.Equal(["average", "scale", "region.z", "region"], loaded.Variables.Select(v => v.Name));
        Assert.Equal("region[South]", loaded["region"].Summary(1, 0.95, Token).Name);
        Assert.Equal(fit["region"].Draws(), loaded["region"].Draws());
        var means = Declare().PredictExpectedResponse(loaded, Token)["next"];
        for (var chain = 0; chain < loaded.Chains; chain++)
        {
            for (var draw = 0; draw < loaded.Draws; draw++)
            {
                var values = loaded.GetDraw(chain, draw);
                var index = (chain * loaded.Draws) + draw;
                Assert.Equal(values["average"] + values["region", 2], means.Draws(0)[index], 12);
                Assert.Equal(values["average"] + values["region", 0], means.Draws(1)[index], 12);
            }
        }

        // The example in the guide.
        static Model Declare()
        {
            string[] region = ["North", "South", "East", "North", "South", "East"];
            var regions = GroupIndex.Create(Series.Create(region, name: "region"), levels: ["North", "South", "East"]);

            var model = new Model();
            var average = model.Parameter("average", new Normal(0, 5));
            var scale = model.Parameter("scale", new HalfNormal(1));
            var effect = model.ZeroSumEffects("region", scale, Dimension.ForGroups(regions));
            model.Observe("y", new Normal(average + effect[regions], 0.5), [2.1, 3.4, 2.9, 1.8, 3.9, 3.2]);
            model.Outcome("next", new Normal(average + effect[regions.Map(["East", "North"])], 0.5), 2);
            return model;
        }
    }

    // The sampled values have no group, so only the effects show which groups the draws in a file belong to.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReloadedPosteriorNeedsTheSameGroupsInTheSameOrder(bool grouped)
    {
        var loaded = Reload(Fit(Declare("A", "B", "C")));
        var means = Declare("A", "B", "C").PredictExpectedResponse(loaded, Token)["next"];
        for (var draw = 0; draw < loaded.Draws; draw++)
        {
            var values = loaded.GetDraw(0, draw);
            Assert.Equal(values["average"] + values["group", 2], means.Draws(0)[draw], 12);
            Assert.Equal(values["average"] + values["group", 0], means.Draws(1)[draw], 12);
        }

        foreach (var levels in new string[][] { ["B", "A", "C"], ["A", "B", "D"] })
        {
            var error = Assert.Throws<ArgumentException>(() => Declare(levels).PredictExpectedResponse(loaded, Token));
            Assert.Contains("'group' have other", error.Message, StringComparison.Ordinal);
        }

        // Predicts for the third level and then the first.
        Model Declare(params string[] levels)
        {
            string[] rows = [.. levels, .. levels];
            var groups = GroupIndex.Create(Series.Create(rows, name: "group"), levels);
            var dimension = grouped ? Dimension.ForGroups(groups) : new Dimension("group", levels);
            var model = new Model();
            var average = model.Parameter("average", new Normal(0, 5));
            var effect = model.ZeroSumEffects("group", 2, dimension);
            model.Observe("y", new Normal(average + Functions.Gather(effect, groups.Codes), 1), [-3, 0, 3, -2, 1, 4]);
            model.Outcome("next", new Normal(average + Functions.Gather(effect, [2, 0]), 1), 2);
            return model;
        }
    }

    [Fact]
    public void ACalculatedScaleIsUsedAsItIsAndMustBePositive()
    {
        var dimension = new Dimension("group", 4);
        var calculated = new Model();
        var x = calculated.Parameter("x", new Normal(0, 1));
        var effects = calculated.ZeroSumEffects("group", x + 1, dimension);
        var target = calculated.Compile();
        var number = new Model();
        number.Parameter("x", new Normal(0, 1));
        number.ZeroSumEffects("group", 1.25, dimension);
        double[] position = [0.25, 0.5, -1, 2];
        Assert.Equal(EffectsAt(number.Compile(), position), EffectsAt(target, position));

        // The guide shows this factor for a standard deviation of each effect.
        var perEffect = new Model();
        var scale = perEffect.Parameter("scale", new HalfNormal(1));
        perEffect.ZeroSumEffects("group", scale * Math.Sqrt(4d / 3), dimension);
        double[] expected = [.. EffectsAt(target, position).Select(effect => effect * Math.Sqrt(4d / 3))];
        Assert.All(EffectsAt(perEffect.Compile(), [Math.Log(1.25), .. position[1..]]),
            (effect, i) => Assert.Equal(expected[i], effect, 1e-12));

        // The density checks the scale even if only predictions use the effects, or nothing does.
        CheckRejection(target);
        calculated.Outcome("next", new Normal(effects, 1), 4);
        target = calculated.Compile();
        CheckRejection(target);
        var fit = calculated.Sample(new NutsOptions(8) { Chains = 2, Warmup = 200, Draws = 200 }, cancellationToken: Token);
        Assert.All(fit["x"].Draws().ToArray(), value => Assert.True(value > -1));
        calculated.Observe("y", new Normal(effects, 1), [1, 2, 3, 4]);
        CheckRejection(calculated.Compile());
        Assert.Throws<ArithmeticException>(() => calculated.SamplePrior(200, 1, Token));

        void CheckRejection(CompiledModel compiled)
        {
            GraphTests.CheckGradient(compiled, position);
            var gradient = new double[4];
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1, 0.5, -1, 2], gradient));
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1.5, 0.5, -1, 2], gradient));
        }
    }

    // Functions.Log finds the logarithm of each of these scales from x, even where the scale itself rounds to zero.
    [Theory]
    [InlineData("exponential", -800)]
    [InlineData("complement", 10)]
    public void AScaleThatRoundsToZeroIsNotPositive(string kind, double zero)
    {
        var dimension = new Dimension("group", 3);
        foreach (var observed in new[] { false, true })
        {
            var model = Declare(0, observed);
            var target = model.Compile();
            var gradient = new double[3];
            Assert.True(double.IsFinite(target.Evaluate([1, 0.5, -1], gradient)));
            Assert.Equal(double.NegativeInfinity, target.Evaluate([zero, 0.5, -1], gradient));
            Assert.Throws<ArithmeticException>(() => Declare(zero, observed).SamplePrior(5, 1, Token));
        }

        Model Declare(double mean, bool observed)
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(mean, 0.01));
            var effects = model.ZeroSumEffects("group", kind == "exponential" ? Functions.Exp(x) : 1 - Functions.Phi(x), dimension);
            if (observed)
            {
                model.Observe("y", new Normal(effects, 1), [1, 2, 3]);
            }

            return model;
        }
    }

    // The check of the scale reads the parameter but adds nothing to the density, which would be flat without a prior.
    [Fact]
    public void AParameterWithoutAPriorThatOnlySetsTheScaleIsRefused()
    {
        var model = new Model();
        var logScale = model.FreeParameter("logScale");
        var effects = model.ZeroSumEffects("group", Functions.Exp(logScale), new Dimension("group", 3));
        model.Outcome("next", new Normal(effects, 1), 3);
        Assert.Throws<InvalidOperationException>(model.Compile);
        Assert.Throws<InvalidOperationException>(model.CopyForRefit().Compile);
        model.Observe("y", new Normal(effects, 1), [1, 2, 3]);
        GraphTests.CheckGradient(model.Compile(), [0.3, 0.5, -1]);
    }

    // Every effect depends on all the sampled values, so no value can stand for a new group.
    [Theory]
    [InlineData(2, "group")]
    [InlineData(2, "group.z")]
    [InlineData(5, "group")]
    [InlineData(5, "group.z")]
    public void AnAverageOverANewGroupIsRefused(int groups, string name)
    {
        var model = Declare(groups, (m, scale, dimension) => m.ZeroSumEffects("group", scale, dimension));
        var fit = Fit(model);
        Assert.Throws<ArgumentException>("averageOver", () => model.LogLikelihood(fit, "y", name, Token));
    }

    [Fact]
    public void AnInvalidCallLeavesTheModelUnchanged()
    {
        var model = new Model();
        var dimension = new Dimension("group", 3);
        var vector = model.Parameter("vector", new HalfNormal(1), dimension);
        model.Parameter("used", new Normal(0, 1));
        model.Parameter("taken.z", new Normal(0, 1));
        var foreign = new Model().Parameter("scale", new HalfNormal(1));
        Assert.Throws<ArgumentNullException>("name", () => model.ZeroSumEffects(null!, 1, dimension));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumEffects(" ", 1, dimension));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumEffects("used", 1, dimension));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumEffects("taken", 1, dimension));
        Assert.Throws<ArgumentException>("name", () => model.Root.ZeroSumEffects("a.b", 1, dimension));
        Assert.Throws<ArgumentNullException>("scale", () => model.ZeroSumEffects("group", (Expr)null!, dimension));
        Assert.Throws<ArgumentException>("scale", () => model.ZeroSumEffects("group", vector, dimension));
        Assert.Throws<ArgumentException>("scale", () => model.ZeroSumEffects("group", foreign, dimension));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.ZeroSumEffects("group", 0, dimension));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.ZeroSumEffects("group", -1, dimension));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.ZeroSumEffects("group", double.NaN, dimension));
        Assert.Throws<ArgumentNullException>("dimension", () => model.ZeroSumEffects("group", 1, null!));
        Assert.Throws<ArgumentException>("dimension", () => model.ZeroSumEffects("group", 1, new Dimension("group", 1)));
        Assert.Equal(["vector", "used", "taken.z"], model.Compile().Parameters.Select(p => p.Name));

        // The failed calls leave the name free.
        model.ZeroSumEffects("group", 1, dimension);
    }
}
