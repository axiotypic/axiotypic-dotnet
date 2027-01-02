// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;

namespace Axiotypic.Statistics.Bayesian;

public sealed class GroupedProportionsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EachGroupHasItsOwnProportionsAndRepeatedRowsUseTheSameOnes()
    {
        var model = new Model();
        var groups = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "child"), ["A", "B", "C"]);
        var mode = new Dimension("mode", ["sign", "speech", "both"]);
        var p = model.ProportionsBy("p", new Dirichlet(2, 3, 4), groups, mode);
        var counts = Response.Multinomial([[1, 0, 2], [2, 2, 1], [3, 1, 0]]);
        model.Observe("words", new Multinomial(p, groups), counts);
        model.Outcome("next", new Multinomial(p, groups.Map(["C", "B"])), [0, 5]);
        model.Deterministic("sign", p[0][groups]);
        Assert.Equal(6, model.Compile().CoordinateCount);
        GraphTests.CheckGradient(model.Compile(), [0.2, 0.9, -1, 1.5, -0.5, 2.0]);
        var fit = model.Sample(new NutsOptions(1690) { Chains = 2, Warmup = 150, Draws = 500 }, cancellationToken: Token);
        var scores = model.LogLikelihood(fit, "words", Token).AsTensorSpan();
        var predicted = model.PredictExpectedResponse(fit, Token);
        var simulated = model.Simulate(fit, 31, Token);
        Assert.Equal("p[A, sign]", fit["p"].Summary(0, 0.9, Token).Name);
        // The third child has no observed rows. Its posterior is its prior.
        double[] means = [4.0 / 14, 5.0 / 14, 5.0 / 14, 6.0 / 16, 4.0 / 16, 6.0 / 16, 2.0 / 9, 3.0 / 9, 4.0 / 9];
        for (var j = 0; j < means.Length; j++)
        {
            var summary = fit["p"].Summary(j, 0.9, Token);
            Assert.Equal(means[j], summary.Mean, 5 * summary.MonteCarloStandardError);
        }

        for (var c = 0; c < fit.Chains; c++)
        {
            for (var d = 0; d < fit.Draws; d++)
            {
                var row = fit["p"].Row(c, d);
                for (var j = 0; j < row.Length; j += 3)
                {
                    Assert.Equal(1, row[j] + row[j + 1] + row[j + 2], 1e-12);
                }

                Assert.Equal(row[3], fit["sign"].Row(c, d)[0]);
                Assert.Equal(row[0], fit["sign"].Row(c, d)[1]);
                Assert.Equal(row[3], fit["sign"].Row(c, d)[2]);
                Assert.Equal(Math.Log(3 * row[3] * row[5] * row[5]), scores[c, d, 0], 1e-12);
                Assert.Equal(3 * row[5], predicted["words"].Row(c, d)[2]);
                Assert.Equal(5 * row[3], predicted["next"].Row(c, d)[3]);
                var next = simulated["next"].Row(c, d);
                Assert.Equal(0, next[0] + next[1] + next[2]);
                Assert.Equal(5, next[3] + next[4] + next[5]);
            }
        }

        var loaded = Load<Posterior>(Save(fit));
        var again = new Model();
        var other = GroupIndex.Create(Series.Create(["B"], name: "child"), ["A", "B", "C"]);
        var q = again.ProportionsBy("p", new Dirichlet(2, 3, 4), other, mode);
        again.Outcome("next", new Multinomial(q, other), [5]);
        Assert.Equal(predicted["next"].Draws(3), again.PredictExpectedResponse(loaded, Token)["next"].Draws(0));

        var reordered = new Model();
        var wrong = GroupIndex.Create(Series.Create(["B"], name: "child"), ["B", "A", "C"]);
        var r = reordered.ProportionsBy("p", new Dirichlet(2, 3, 4), wrong, mode);
        reordered.Outcome("next", new Multinomial(r, wrong), [5]);
        Assert.Throws<ArgumentException>(() => reordered.PredictExpectedResponse(loaded, Token));
    }

    [Fact]
    public void LogProbabilitiesUseTheRightGroupWhenProportionsRoundToZero()
    {
        var model = new Model();
        var groups = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "child"), ["A", "B"]);
        var p = model.ProportionsBy("p", new Dirichlet(1, 1), groups);
        double[] point = [800, -1000];
        var gradient = new double[2];
        var prior = model.Compile().Evaluate(point, gradient);
        model.Observe("words", new Multinomial(p, groups), Response.Multinomial([[1, 0], [0, 1], [1, 0]]));
        // B contributes twice the log of its first share and A contributes the log of its second share.
        Assert.Equal(prior - 2800, model.Compile().Evaluate(point, gradient), 1e-12);
        Assert.Equal([-2.0, 3.0], gradient);
    }

    [Fact]
    public void ALogShareKeepsTheGroupingBeforeAndAfterLookingUpRows()
    {
        var groups = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "child"), ["A", "B"]);
        var reversed = GroupIndex.Create(Series.Create(["B", "A", "B"], name: "child"), ["B", "A"]);
        var model = new Model();
        var p = model.ProportionsBy("p", new Dirichlet(1, 1), groups);
        var log = Functions.Log(p[0]);
        var prior = new Dirichlet(1 - log, 2);
        Assert.Throws<ArgumentException>("prior", () => model.ProportionsBy("q", prior, reversed));
        model.ProportionsBy("q", prior, groups);
        model.Deterministic("before", log[groups]);
        model.Deterministic("after", Functions.Log(p[0][groups]));
        var draws = model.SamplePrior(20, 13, Token);
        for (var i = 0; i < groups.RowCount; i++)
        {
            Assert.Equal(draws["before"].Draws(i), draws["after"].Draws(i));
        }
    }

    // The categories have the same text in each model, so only the type and the order of their keys can tell them apart.
    [Fact]
    public void SavedDrawsKeepTheKeysOfTheCategories()
    {
        var numbers = GroupIndex.Create(Series.Create([1, 2], name: "mode"), [1, 2]);
        var model = Counts(Dimension.ForGroups(numbers));
        var fit = Fit(model);
        var loaded = Reload(fit);
        var same = Counts(Dimension.ForGroups(GroupIndex.Create(Series.Create([2], name: "mode"), [1, 2])));
        Assert.Equal(model.PredictExpectedResponse(fit, Token)["counts"].Draws(1), same.PredictExpectedResponse(loaded, Token)["counts"].Draws(1));

        Refuses(GroupIndex.Create(Series.Create(["1", "2"], name: "mode"), ["1", "2"]));
        Refuses(GroupIndex.Create(Series.Create([1L, 2], name: "mode"), [1L, 2]));
        Refuses(GroupIndex.Create(Series.Create([1, 2], name: "mode"), [2, 1]));

        // Names alone do not show which keys they stand for.
        var named = Counts(new Dimension("mode", ["1", "2"]));
        AssertDiffers(named, loaded);
        AssertDiffers(model, Reload(Fit(named)));

        void Refuses(GroupIndex categories) => AssertDiffers(Counts(Dimension.ForGroups(categories)), loaded);

        static void AssertDiffers(Model model, ParameterDraws draws)
        {
            var errors = new[]
            {
                Assert.Throws<ArgumentException>(() => model.Simulate(draws, 1, Token)),
                Assert.Throws<ArgumentException>(() => model.PredictExpectedResponse(draws, Token)),
            };
            Assert.All(errors, error => Assert.Contains("'p'", error.Message, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void CategoriesThatAreTrueOrFalseDifferFromText()
    {
        var flags = GroupIndex.Create(Series.Create([true, false], name: "mode"), [true, false]);
        var words = GroupIndex.Create(Series.Create(["True", "False"], name: "mode"), ["True", "False"]);
        var loaded = Reload(Fit(Counts(Dimension.ForGroups(flags))));
        Counts(Dimension.ForGroups(flags)).Simulate(loaded, 1, Token);
        Assert.Throws<ArgumentException>(() => Counts(Dimension.ForGroups(words)).Simulate(loaded, 1, Token));
    }

    // Builds of main wrote versions 4 and 5 without the keys of the categories.
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void AFileWithoutTheKeysOfTheCategoriesLoadsButOnlyMatchesNames(int version)
    {
        var keys = Dimension.ForGroups(GroupIndex.Create(Series.Create(["x", "y"], name: "mode"), ["x", "y"]));
        var fit = Fit(Counts(keys));
        var loaded = Change(Save(fit), (manifest, arrays) =>
        {
            var content = manifest["content"]!;
            content["version"] = version;
            if (version < 5)
            {
                RemoveTuning(content.AsObject(), arrays);
            }

            Assert.True(content["dimensions"]![0]!.AsObject().Remove("columnSchema", out var position));
            content["schemas"]!.AsArray().RemoveAt((int)position!);
            content["parameters"]![0]!["proportionGroups"] = 0;
        })();
        Assert.Equal(fit["p"].Draws(3), loaded["p"].Draws(3));
        Counts(new Dimension("mode", ["x", "y"])).Simulate(loaded, 1, Token);
        Assert.Throws<ArgumentException>(() => Counts(keys).Simulate(loaded, 1, Token));
    }

    [Fact]
    public void ASaveNeedsCategoryKeysThatAFileCanHold()
    {
        var categories = GroupIndex.Create(Series.Create([0.5, 1.5], name: "dose"), [0.5, 1.5]);
        var draws = Counts(Dimension.ForGroups(categories)).SamplePrior(5, 1, Token);
        var error = Assert.Throws<NotSupportedException>(() => Save(draws));
        Assert.StartsWith("UnknownType. ", error.Message, StringComparison.Ordinal);
    }

    // Each method can take the dimension of the cells for values of another kind. The names then say all there is to know, so
    // a model with only those names can read the file.
    [Theory]
    [InlineData("Proportions", false)]
    [InlineData("Parameter", false)]
    [InlineData("FreeParameter", false)]
    [InlineData("ZeroSumEffects", false)]
    [InlineData("Deterministic", false)]
    [InlineData("Proportions", true)]
    [InlineData("Parameter", true)]
    [InlineData("FreeParameter", true)]
    [InlineData("ZeroSumEffects", true)]
    [InlineData("Deterministic", true)]
    public void AReusedDimensionKeepsOnlyItsNames(string method, bool fromTable)
    {
        var modes = GroupIndex.Create(Series.Create([1, 2, 3], name: "mode"), [1, 2, 3]);
        var cells = Source(modes)["p"].Dimension!;
        Assert.Equal(6, cells.Length);
        var fit = Fit(Reuse(cells));
        var bytes = Save(fit);
        var loaded = Load<Posterior>(bytes);
        Assert.Equal(cells.ElementNames, loaded["q"].Dimension!.ElementNames);

        var named = Reuse(new Dimension(cells.Name, cells.ElementNames!));
        Assert.Equal(fit["q"].Draws(4), named.PredictExpectedResponse(loaded, Token)["next"].Draws(4));
        Assert.Null(Parts(bytes).Manifest["content"]!["schemas"]);

        Model Reuse(Dimension dimension)
        {
            var model = new Model();
            var values = method switch
            {
                "Proportions" => model.Proportions("q", new Dirichlet(1, 1, 1, 1, 1, 1), dimension),
                "Parameter" => model.Parameter("q", new Normal(0, 1), dimension),
                "FreeParameter" => model.FreeParameter("q", dimension),
                "ZeroSumEffects" => model.ZeroSumEffects("q", 1, dimension),
                _ => model.Deterministic("q", 2 * model.Parameter("x", new Normal(0, 1), new Dimension("cell", 6)), dimension),
            };
            model.Observe("y", new Normal(values, 1), [0.1, 0.2, 0.3, -0.1, -0.2, -0.3]);
            model.Outcome("next", new Normal(values, 1), 6);
            return model;
        }

        PriorDraws Source(GroupIndex categories)
        {
            var children = GroupIndex.Create(Series.Create(["A", "B"], name: "child"), ["A", "B"]);
            var model = new Model();
            if (fromTable)
            {
                model.ZeroSumTable("p", 1, Dimension.ForGroups(children), Dimension.ForGroups(categories));
            }
            else
            {
                model.ProportionsBy("p", new Dirichlet(2, 3, 4), children, Dimension.ForGroups(categories));
            }

            return model.SamplePrior(5, 1, Token);
        }
    }

    // An update takes the draws of p and adds a parameter with the same cells.
    [Fact]
    public void AnUpdateCanReuseTheDimensionOfTheSharesItRead()
    {
        var fit = Fit(Categories());
        var cells = fit["p"].Dimension!;
        var batch = fit.BeginUpdate();
        batch.Proportions("q", new Dirichlet(1, 1, 1, 1, 1, 1), cells);
        batch.Deterministic("double", 2 * batch.Fitted("p"), cells);
        var updated = batch.Update(cancellationToken: Token);
        var loaded = Reload(updated);
        Assert.Equal(cells.ElementNames, loaded["q"].Dimension!.ElementNames);
        Assert.Equal(cells.ElementNames, loaded["double"].Dimension!.ElementNames);
        Assert.Equal(updated["q"].Draws(5), loaded["q"].Draws(5));

        // The shares keep the keys of their own categories.
        Assert.Single(Parts(Save(loaded)).Manifest["content"]!["dimensions"]!.AsArray(), item => item!["columnSchema"] is not null);
    }

    private static Model Counts(Dimension categories)
    {
        var children = GroupIndex.Create(Series.Create(["A", "B"], name: "child"), ["A", "B"]);
        var model = new Model();
        var shares = model.ProportionsBy("p", new Dirichlet(2, 3), children, categories);
        model.Observe("counts", new Multinomial(shares, children), Response.Multinomial([[1, 2], [3, 1]]));
        return model;
    }

    [Fact]
    public void PairsWithCommasKeepDistinctNamesAfterReloading()
    {
        var groups = GroupIndex.Create(Series.Create(["A", "A, B"], name: "child"), ["A", "A, B"]);
        var model = new Model();
        var mode = new Dimension("mode", ["B, C", "C"]);
        model.ProportionsBy("p", new Dirichlet(1, 1), groups, mode);
        var draws = model.SamplePrior(20, 13, Token);
        var loaded = Load<PriorDraws>(Save(draws));
        string[] names = ["A, \"B, C\"", "A, C", "\"A, B\", \"B, C\"", "\"A, B\", C"];
        Assert.Equal(names, draws["p"].Dimension!.ElementNames);
        Assert.Equal(names, loaded["p"].Dimension!.ElementNames);
    }

    [Fact]
    public void EachGroupHasItsOwnFreeCountAndUniformDensity()
    {
        var groups = GroupIndex.Create(Series.Create(["A", "B"], name: "child"), ["A", "B"]);
        var model = new Model();
        var p = model.ProportionsBy("p", new Dirichlet(1, 1, 1), groups);
        model.Observe("y", new Multinomial(p, groups), Response.Multinomial([[10, 0, 0], [2, 3, 5]]));
        var best = model.FitMaximumLikelihood(new BestFitOptions(1690), cancellationToken: Token).GetFitOrThrow();
        Assert.Equal(4, best.ParameterCount);
        Assert.Equal(6, best.Estimates.Count);
        double[] expected = [1, 0, 0, 0.2, 0.3, 0.5];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], best.Estimates[i].Value, 1e-6);
        }

        var fit = model.Sample(new NutsOptions(1690) { Chains = 1, Warmup = 50, Draws = 20 }, cancellationToken: Token);
        var prior = model.LogPrior(fit, Token)["p"];
        Assert.Equal(2 * Math.Log(2), prior[0, 0], 1e-13);
        for (var i = 1; i < fit.Draws; i++)
        {
            Assert.Equal(prior[0, 0], prior[0, i]);
        }
    }

    [Fact]
    public void GroupShapesCanShareAnEarlierParameter()
    {
        var model = new Model();
        var scope = model.Scope("clinic");
        var groups = GroupIndex.Create(Series.Create(["A", "B"], name: "child"), ["A", "B"]);
        var size = scope.ParameterBy("size", new LogNormal(0, 1), groups);
        var p = scope.ProportionsBy("p", new Dirichlet(size, 1, 2 * size), groups);
        scope.Observe("words", new Multinomial(p, groups), Response.Multinomial([[0, 0, 1], [0, 1, 1]]));
        GraphTests.CheckGradient(model.Compile(), [0.5, 1, 1, 0.5, 0.2, 0.3]);
        var draws = model.SamplePrior(1000, 42, Token);
        Assert.Equal(6, draws["clinic.p"].Length);
        Assert.Equal(3, p.Categories.Length);
        Assert.Same(groups, p.Groups);
        Assert.Equal(6, p.Values.Length);
    }

    [Fact]
    public void TheGroupingAndTheNumberOfRowsMustMatch()
    {
        var groups = GroupIndex.Create(Series.Create(["A", "B"], name: "child"), ["A", "B"]);
        var unrelated = GroupIndex.Create(Series.Create(["A", "B"], name: "child"), ["A", "B"]);
        var model = new Model();
        var size = model.ParameterBy("size", new LogNormal(0, 1), unrelated);
        Assert.Throws<ArgumentException>("prior", () => model.ProportionsBy("p", new Dirichlet(size, 1), groups));
        var p = model.ProportionsBy("p", new Dirichlet(1, 1), groups);
        Assert.Throws<ArgumentException>("groups", () => new Multinomial(p, unrelated));
        var law = new Multinomial(p, groups);
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y", law, Response.Multinomial([[1, 2]])));
        Assert.Throws<ArgumentException>("distribution", () => model.Outcome("y", law, [5]));
        model.Outcome("y", law, [0, 5]);
        Assert.Equal(4, model.Compile().CoordinateCount);
    }
}
