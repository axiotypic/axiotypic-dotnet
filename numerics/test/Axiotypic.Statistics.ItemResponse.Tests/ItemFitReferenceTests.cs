// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Compares fits with the plan, with SciPy, with the R packages ltm and mirt, and with a mixed model.</summary>
public sealed class ItemFitReferenceTests
{
    // The values of the plan have eight decimals.
    private const double PlanTolerance = 1e-7;
    private const double SciPyTolerance = 1e-7;

    // ltm's own values are up to 2e-6 from those of SciPy.
    private const double LtmTolerance = 1e-5;
    private const double MirtTolerance = 1e-4;

    private static readonly JsonElement s_sets = ReferenceFile.Load("fits.json").GetProperty("sets");
    private static readonly JsonElement s_ltm = ReferenceFile.Load("ltm.json").GetProperty("cases");
    private static readonly JsonElement s_groups = ReferenceFile.Load("groups.json");
    private static readonly JsonElement s_shape = ReferenceFile.Load("shape.json");
    private static readonly JsonElement s_mirt = ReferenceFile.Load("mirt.json").GetProperty("cases");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, ItemModel> Cases =>
    [
        .. from set in s_sets.EnumerateArray()
           from model in Enum.GetValues<ItemModel>()
           select new TheoryDataRow<string, ItemModel>(set.GetProperty("name").GetString()!, model),
    ];

    [Theory]
    [InlineData(ItemModel.TwoParameter, new[] { 1.12724010, 1.43811229, 1.80261498, 1.12008270 },
        new[] { -0.98524221, -0.29006150, 0.35011921, 0.93254584 }, -2434.16341378)]
    [InlineData(ItemModel.Rasch, new[] { 1.34455639, 1.34455639, 1.34455639, 1.34455639 },
        new[] { -0.88328557, -0.30179478, 0.40588634, 0.83256565 }, -2437.84658286)]
    public void ThePlansValuesMatch(ItemModel model, double[] discrimination, double[] difficulty, double logLikelihood)
    {
        ArgumentNullException.ThrowIfNull(discrimination);
        ArgumentNullException.ThrowIfNull(difficulty);

        // The number of people with each pattern of answers, from 0000 to 1111. The first digit is the answer to item 1.
        int[] people = [138, 19, 16, 7, 52, 15, 28, 16, 141, 28, 47, 29, 149, 58, 127, 130];
        var answers = AnswerRows.Read(people.SelectMany((count, pattern) => Enumerable.Repeat($"{pattern:b4}", count)));

        var fit = ItemResponseModel.Fit(answers.ToResponses(), model, cancellationToken: Token).GetFitOrThrow();

        Assert.Equal(1_000, fit.PersonCount);
        Assert.Equal(logLikelihood, fit.LogLikelihood, PlanTolerance);
        for (var item = 0; item < 4; item++)
        {
            Assert.Equal(discrimination[item], fit.Items[item].Discrimination, PlanTolerance);
            Assert.Equal(difficulty[item], fit.Items[item].Difficulty, PlanTolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheValuesAndErrorsFromSciPyMatch(string name, ItemModel model)
    {
        var set = ReferenceFile.Find(s_sets, name);
        var expected = set.GetProperty(model == ItemModel.Rasch ? "rasch" : "twoParameter");

        var fit = ItemResponseModel.Fit(Read(set), model, cancellationToken: Token).GetFitOrThrow();

        Assert.Equal(expected.GetProperty("logLikelihood").GetDouble(), fit.LogLikelihood, SciPyTolerance);
        Assert.All(expected.GetProperty("items").EnumerateArray(), (item, i) =>
        {
            Assert.Equal(item.GetProperty("discrimination").GetDouble(), fit.Items[i].Discrimination, SciPyTolerance);
            Assert.Equal(item.GetProperty("difficulty").GetDouble(), fit.Items[i].Difficulty, SciPyTolerance);
            Assert.Equal(item.GetProperty("discriminationError").GetDouble(), fit.Items[i].DiscriminationError, SciPyTolerance);
            Assert.Equal(item.GetProperty("difficultyError").GetDouble(), fit.Items[i].DifficultyError, SciPyTolerance);
        });
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheValuesAndErrorsFromLtmMatch(string name, ItemModel model)
    {
        var expected = ReferenceFile.Find(s_ltm, name + (model == ItemModel.Rasch ? ", Rasch" : ", two-parameter"));

        var fit = ItemResponseModel.Fit(Read(ReferenceFile.Find(s_sets, name)), model, cancellationToken: Token).GetFitOrThrow();

        Assert.Equal(expected.GetProperty("logLikelihood").GetDouble(), fit.LogLikelihood, LtmTolerance);
        Compare("discrimination", item => item.Discrimination);
        Compare("difficulty", item => item.Difficulty);
        Compare("discriminationError", item => item.DiscriminationError);
        Compare("difficultyError", item => item.DifficultyError);

        void Compare(string property, Func<FittedItem, double> get)
        {
            var values = ReferenceFile.Doubles(expected.GetProperty(property));
            Assert.Equal(values.Length, fit.Items.Count);
            Assert.All(values, (value, i) => Assert.Equal(value, get(fit.Items[i]), LtmTolerance));
        }
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void AFitWithGroupsMatchesSciPyAndMirt(ItemModel model)
    {
        var groupOfPerson = s_groups.GetProperty("groups").EnumerateArray().Index()
            .ToDictionary(row => $"person {row.Index}", row => row.Item.GetInt32() == 0 ? "younger" : "older");
        var answers = s_groups.GetProperty("answers").EnumerateArray().Select(row => row.GetString()!);

        var fit = ItemResponseModel.Fit(AnswerRows.Read(answers).ToResponses(), model, groupOfPerson, cancellationToken: Token)
            .GetFitOrThrow();

        // A fit keeps the order in which the items first appear, and the first person did not get all of them.
        var items = fit.Items.OrderBy(item => item.Name, StringComparer.Ordinal).ToArray();
        Assert.Equal(["younger", "older"], fit.Groups.Select(group => group.Name));
        Assert.Equal([200, 300], fit.Groups.Select(group => group.PersonCount));
        Compare(s_groups.GetProperty(model == ItemModel.Rasch ? "rasch" : "twoParameter"), SciPyTolerance);
        Compare(ReferenceFile.Find(s_mirt, model == ItemModel.Rasch ? "Rasch" : "two-parameter"), MirtTolerance);

        void Compare(JsonElement expected, double tolerance)
        {
            Assert.Equal(expected.GetProperty("logLikelihood").GetDouble(), fit.LogLikelihood, tolerance);
            AssertEach("discrimination", items.Select(item => item.Discrimination));
            AssertEach("difficulty", items.Select(item => item.Difficulty));
            AssertEach("means", fit.Groups.Select(group => group.Mean));
            AssertEach("deviations", fit.Groups.Select(group => group.StandardDeviation));

            void AssertEach(string property, IEnumerable<double> actual) => Assert.All(
                ReferenceFile.Doubles(expected.GetProperty(property)).Zip(actual, (left, right) => (left, right)),
                pair => Assert.Equal(pair.left, pair.right, tolerance));
        }
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void AFitWithAnEstimatedShapeMatchesSciPy(ItemModel model)
    {
        var expected = s_shape.GetProperty(model == ItemModel.Rasch ? "rasch" : "twoParameter");
        var responses = AnswerRows.Read(s_shape.GetProperty("answers").EnumerateArray().Select(row => row.GetString()!))
            .ToResponses();

        var fit = ItemResponseModel.Fit(responses, model, AbilityShape.Estimated, cancellationToken: Token).GetFitOrThrow();
        var scores = fit.Bank.Score(responses, cancellationToken: Token).Take(12).ToArray();

        Assert.Equal(expected.GetProperty("logLikelihood").GetDouble(), fit.LogLikelihood, SciPyTolerance);
        AssertEach("discrimination", fit.Items.Select(item => item.Discrimination));
        AssertEach("difficulty", fit.Items.Select(item => item.Difficulty));
        AssertEach("bends", [fit.Bank.Prior.Bend!.Tilt, fit.Bank.Prior.Bend.Split]);
        AssertEach("scores", scores.Select(score => score.Value));
        AssertEach("scoreErrors", scores.Select(score => score.StandardError));

        void AssertEach(string property, IEnumerable<double> actual) => Assert.All(
            ReferenceFile.Doubles(expected.GetProperty(property)).Zip(actual, (left, right) => (left, right)),
            pair => Assert.Equal(pair.left, pair.right, SciPyTolerance));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ARaschFitMatchesAMixedModel()
    {
        const int People = 1_000;
        const int Items = 20;
        var difficulty = Enumerable.Range(0, Items).Select(i => -2 + 4.0 * i / (Items - 1)).ToArray();
        var bank = ItemBank.FromDifficulty(difficulty.Select((_, i) => $"item {i}"), Enumerable.Repeat(1.3, Items), difficulty);
        var responses = bank.Simulate(People, seed: 34, cancellationToken: Token);

        // Each item has a coefficient, and each person a deviation. The first item is the reference level.
        int[] items = [.. Enumerable.Range(0, Items)];
        int[] people = [.. Enumerable.Range(0, People)];
        var answer = Series.Create(responses.ToDataFrame().Column<int>("answer").ToArray(), name: "answer");
        var item = Series.Create([.. people.SelectMany(_ => items)], name: "item", categories: new CategorySet<int>(items));
        var person = Series.Create([.. people.SelectMany(p => Enumerable.Repeat(p, Items))], name: "person",
            categories: new CategorySet<int>(people));
        var spec = Binomial(answer, 1).On(Intercept + Effect(item) + Varying(Intercept, person));
        var mixed = GeneralizedLinearMixedModel
            .Fit(spec, Token, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 25).GetFitOrThrow();

        var fit = ItemResponseModel.Fit(responses, ItemModel.Rasch, maxDegreeOfParallelism: 4, Token).GetFitOrThrow();

        // The mixed model has the log odds intercept + coefficient + deviation. The deviation has a standard deviation of
        // sigma, so the discrimination is sigma and the difficulty is −(intercept + coefficient) / sigma.
        var sigma = Math.Sqrt(mixed.Varying[0].Covariance[0, 0]);
        Assert.Equal(mixed.LogLikelihood, fit.LogLikelihood, 0.01);
        Assert.Equal(sigma, fit.Items[0].Discrimination, 0.001);
        for (var i = 0; i < Items; i++)
        {
            var coefficient = mixed.Coefficients[0] + (i == 0 ? 0 : mixed.Coefficients[i]);
            Assert.Equal(-coefficient / sigma, fit.Items[i].Difficulty, 0.001);
        }
    }

    private static ItemResponses Read(JsonElement set)
    {
        var people = set.GetProperty("people").EnumerateArray().Select(count => count.GetInt32());
        var answers = set.GetProperty("answers").EnumerateArray().Select(row => row.GetString()!);
        return AnswerRows.Read(people.Zip(answers).SelectMany(row => Enumerable.Repeat(row.Second, row.First))).ToResponses();
    }
}
