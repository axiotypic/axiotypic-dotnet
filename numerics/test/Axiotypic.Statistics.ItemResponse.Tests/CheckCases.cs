// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The answers and fits that <c>checks.py</c> and <c>pairs.py</c> check.</summary>
internal static class CheckCases
{
    private static readonly JsonElement s_sets = ReferenceFile.Load("fits.json").GetProperty("sets");
    private static readonly JsonElement s_groups = ReferenceFile.Load("groups.json");
    private static readonly JsonElement s_shape = ReferenceFile.Load("shape.json");

    private static readonly string[] s_names = ["four items", "answers missing", "groups", "shape", "two lengths"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, ItemModel> All =>
    [
        .. from name in s_names
           from model in Enum.GetValues<ItemModel>()
           select new TheoryDataRow<string, ItemModel>(name, model),
    ];

    /// <summary>Finds the expected values of a case.</summary>
    public static JsonElement Find(JsonElement cases, string name, ItemModel model) =>
        cases.EnumerateArray().Single(check => check.GetProperty("name").GetString() == name &&
            check.GetProperty("model").GetString() == (model == ItemModel.Rasch ? "rasch" : "twoParameter"));

    public static ItemFit Fit(string name, ItemModel model)
    {
        var (responses, groups) = Read(name);
        return groups is not null
            ? ItemResponseModel.Fit(responses, model, groups, cancellationToken: Token).GetFitOrThrow()
            : ItemResponseModel.Fit(responses, model, name is "shape" or "two lengths" ? AbilityShape.Estimated : AbilityShape.Normal,
                cancellationToken: Token).GetFitOrThrow();
    }

    /// <summary>Weighs the abilities of a few people for items with known values.</summary>
    public static FittedAnswers Weigh(string[] rows, double[] slopes, double[] difficulties) =>
        Weigh(AnswerRows.Read(rows).ToResponses(), ItemModel.TwoParameter, slopes, difficulties, [], groupOfPerson: null);

    /// <summary>Weighs the abilities of people for items and groups with known values.</summary>
    public static FittedAnswers Weigh(ItemResponses responses, ItemModel model, double[] slopes, double[] difficulties,
        AbilityGroup[] groups, int[]? groupOfPerson)
    {
        // The check compares the likelihood with that of the fit, so work it out first.
        var data = FitData.Create(responses, [.. Enumerable.Range(0, slopes.Length)], groupOfPerson, Math.Max(1, groups.Length), Token);
        var curves = groupOfPerson is null
            ? NormalCurves.Create(data)
            : new NormalCurves([.. groups.Select(group => group.Mean)], [.. groups.Select(group => group.StandardDeviation)], fixedCurve: 0);
        var likelihood = new MarginalLikelihood(data, 480, curves.Range, workers: 1);
        var logLikelihood = likelihood.Evaluate(new ItemValues(slopes, [.. slopes.Zip(difficulties, (slope, place) => -slope * place)]),
            curves, Token);
        var items = responses.Items.Select((name, item) => new FittedItem(name, slopes[item], difficulties[item], 0, 0,
            data.ItemStarts[item + 1] - data.ItemStarts[item], data.YesCounts[item]));
        var fit = new ItemFit(model, AbilityShape.Normal, [.. items], [.. groups], [], AbilityPrior.StandardNormal, logLikelihood,
            responses.People.Count, likelihood.NodeCount, 1);
        var names = groupOfPerson?.Index().ToDictionary(person => responses.People[person.Index], person => groups[person.Item].Name);
        return FittedAnswers.Create(fit, responses, names, workers: 1, Token);
    }

    public static (ItemResponses Responses, Dictionary<string, string>? Groups) Read(string name)
    {
        if (name == "two lengths")
        {
            // Every second person did not answer three of the ten items.
            var all = Read("shape").Responses;
            return (new AnswerRows().Add(all, (person, item) => person % 2 == 0 || item % 3 != 1).ToResponses(), null);
        }

        if (name is "groups" or "shape")
        {
            var source = name == "groups" ? s_groups : s_shape;
            var responses = AnswerRows.Read(source.GetProperty("answers").EnumerateArray().Select(row => row.GetString()!)).ToResponses();
            return (responses, name == "shape" ? null : s_groups.GetProperty("groups").EnumerateArray().Index()
                .ToDictionary(row => $"person {row.Index}", row => row.Item.GetInt32() == 0 ? "younger" : "older"));
        }

        var set = ReferenceFile.Find(s_sets, name);
        var people = set.GetProperty("people").EnumerateArray().Select(count => count.GetInt32());
        var answers = set.GetProperty("answers").EnumerateArray().Select(row => row.GetString()!);
        return (AnswerRows.Read(people.Zip(answers).SelectMany(row => Enumerable.Repeat(row.Second, row.First))).ToResponses(), null);
    }
}
