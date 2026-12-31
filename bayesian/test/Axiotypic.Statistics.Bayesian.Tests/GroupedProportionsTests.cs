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

    // The names of the shares are the same for each pair of sets, so only the keys themselves differ.
    [Fact]
    public void SavedSharesKeepTheIdentityOfTheirCategories()
    {
        var numbers = GroupIndex.Create(Series.Create([1, 2], name: "mode"), [1, 2]);
        var longs = GroupIndex.Create(Series.Create([1L, 2], name: "mode"), [1L, 2]);
        var texts = GroupIndex.Create(Series.Create(["1", "2"], name: "mode"), ["1", "2"]);
        var flags = GroupIndex.Create(Series.Create([true, false], name: "mode"), [true, false]);
        var words = GroupIndex.Create(Series.Create(["True", "False"], name: "mode"), ["True", "False"]);
        foreach (var (fitted, other) in new (GroupIndex, GroupIndex)[] { (numbers, texts), (texts, numbers), (numbers, longs), (flags, words) })
        {
            var loaded = Load<Posterior>(Save(Fit(Declare(Dimension.ForGroups(fitted)))));
            Declare(Dimension.ForGroups(fitted)).Simulate(loaded, 1, Token);
            var error = Assert.Throws<ArgumentException>(() => Declare(Dimension.ForGroups(other)).Simulate(loaded, 1, Token));
            Assert.Contains("groups of 'p' have other keys", error.Message, StringComparison.Ordinal);
        }

        SummaryNameTests.Room[] rooms = [new("A", 1), new("B", 1)];
        var fit = Fit(Declare(Dimension.ForGroups(GroupIndex.Create(new SummaryNameTests.Rooms(rooms), rooms))));
        Assert.Throws<NotSupportedException>(() => Save(fit));
    }

    // Builds from before the file held the keys of the categories could write version 4 or 5.
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void AFileWithoutTheKeysOfTheCategoriesLoadsButOnlyMatchesNames(int version)
    {
        var keys = Dimension.ForGroups(GroupIndex.Create(Series.Create(["x", "y"], name: "mode"), ["x", "y"]));
        var names = new Dimension("mode", ["x", "y"]);
        var fit = Fit(Declare(keys));
        var loaded = (Posterior)Change(Save(fit), (manifest, _) =>
        {
            var content = manifest["content"]!;
            content["version"] = version;
            Assert.True(content["dimensions"]![0]!.AsObject().Remove("columnSchema", out var position));
            content["schemas"]!.AsArray().RemoveAt((int)position!);
            content["parameters"]![0]!["proportionGroups"] = 0;
        })();
        Assert.Equal(fit["p"].Draws(3), loaded["p"].Draws(3));
        Assert.Equal(fit["p"].Dimension!.ElementNames, loaded["p"].Dimension!.ElementNames);
        Declare(names).Simulate(loaded, 1, Token);
        Assert.Throws<ArgumentException>(() => Declare(keys).Simulate(loaded, 1, Token));
    }

    [Fact]
    public void EachGroupHasItsOwnFreeCountAndUniformDensity()
    {
        var groups = GroupIndex.Create(Series.Create(["A", "B"], name: "child"), ["A", "B"]);
        var model = new Model();
        var p = model.ProportionsBy("p", new Dirichlet(1, 1, 1), groups);
        model.Observe("y", new Multinomial(p, groups), Response.Multinomial([[10, 0, 0], [2, 3, 5]]));
        var best = model.FindBestFit(new BestFitOptions(1690), cancellationToken: Token).GetFitOrThrow();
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

    private static Posterior Fit(Model model) =>
        model.Sample(new NutsOptions(1690) { Chains = 1, Warmup = 50, Draws = 20 }, cancellationToken: Token);

    private static Model Declare(Dimension mode)
    {
        var groups = GroupIndex.Create(Series.Create(["B", "A"], name: "child"), ["A", "B"]);
        var model = new Model();
        var p = model.ProportionsBy("p", new Dirichlet(2, 3), groups, mode);
        model.Observe("words", new Multinomial(p, groups), Response.Multinomial([[3, 1], [2, 4]]));
        return model;
    }
}
