// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Compares scores with the plan, with mpmath and with the R package catR.</summary>
public sealed class ScoreReferenceTests
{
    // The values of the plan have eight decimals.
    private const double PlanTolerance = 1e-7;
    private const double ScoresTolerance = 1e-9;
    private const double CatRTolerance = 1e-8;

    private static readonly string[] s_fourItems = ["first", "second", "third", "fourth"];
    private static readonly JsonElement s_scores = ReferenceFile.Load("scores.json");
    private static readonly JsonElement s_catR = ReferenceFile.Load("catr.json");

    private static readonly ItemBank s_twoParameter = ItemBank.FromDifficulty(s_fourItems,
        [1.12724010, 1.43811229, 1.80261498, 1.12008270], [-0.98524221, -0.29006150, 0.35011921, 0.93254584]);

    private static readonly ItemBank s_rasch = ItemBank.FromDifficulty(s_fourItems,
        [1.34455639, 1.34455639, 1.34455639, 1.34455639], [-0.88328557, -0.30179478, 0.40588634, 0.83256565]);

    public static TheoryData<string, ScoreMethod> Cases => GetCases(s_scores);

    public static TheoryData<string, ScoreMethod> CatRCases => GetCases(s_catR);

    [Fact]
    public void ThePlansTwoParameterScoreMatches()
    {
        var score = s_twoParameter.ScorePerson(s_fourItems, [1, 1, 0, 0]);

        Assert.Equal(-0.03998884, score.Value, PlanTolerance);
        Assert.Equal(0.63488196, score.StandardError, PlanTolerance);
        Assert.Equal(1.71009733, s_twoParameter.Information(0), PlanTolerance);
    }

    [Fact]
    public void ThePlansRaschScoreMatches()
    {
        var score = s_rasch.ScorePerson(s_fourItems, [1, 1, 0, 0]);

        Assert.Equal(0.00968669, score.Value, PlanTolerance);
        Assert.Equal(0.64999157, score.StandardError, PlanTolerance);
        Assert.Equal(1.51293089, s_rasch.Information(0), PlanTolerance);
    }

    [Fact]
    public void ThePlansScoreWithTwoGroupsMatches()
    {
        var bank = s_twoParameter.WithPrior(AbilityPrior.Mixture([1, 1], [-0.8, 0.8], [0.6, 0.6]));

        var score = bank.ScorePerson(s_fourItems, [1, 1, 0, 0]);

        Assert.Equal(-0.05055651, score.Value, PlanTolerance);
        Assert.Equal(0.71010622, score.StandardError, PlanTolerance);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EachScoreMatchesMpmath(string name, ScoreMethod method)
    {
        var expected = ReferenceFile.Find(s_scores.GetProperty("cases"), name).GetProperty("scores");

        Compare(name, method, expected, ScoresTolerance);
    }

    [Theory]
    [MemberData(nameof(CatRCases))]
    public void EachScoreMatchesCatR(string name, ScoreMethod method)
    {
        var expected = ReferenceFile.Find(s_catR.GetProperty("cases"), name);

        Compare(name, method, expected, CatRTolerance);
    }

    [Theory]
    [InlineData(ScoreMethod.PosteriorMean)]
    [InlineData(ScoreMethod.PosteriorMode)]
    [InlineData(ScoreMethod.WeightedLikelihood, Traits = ["Tier", "Slow"])]
    [InlineData(ScoreMethod.MaximumLikelihood)]
    public void TheErrorsOverAllAnswerPatternsMatch(ScoreMethod method)
    {
        var averages = s_scores.GetProperty("averages");
        var ability = averages.GetProperty("ability").GetDouble();
        var test = s_scores.GetProperty("test");
        double[] discrimination = ReferenceFile.Doubles(test.GetProperty("discrimination"));
        double[] difficulty = ReferenceFile.Doubles(test.GetProperty("difficulty"));
        string[] names = [.. discrimination.Select((_, i) => $"item {i}")];
        var bank = ItemBank.FromDifficulty(names, discrimination, difficulty);
        double[] chance = [.. bank.Items.Select(item => item.Probability(ability))];

        var (total, without, first, second) = (0.0, 0.0, 0.0, 0.0);
        var answers = new int[names.Length];
        for (var pattern = 0; pattern < 1 << names.Length; pattern++)
        {
            var weight = 1.0;
            for (var i = 0; i < answers.Length; i++)
            {
                answers[i] = (pattern >> i) & 1;
                weight *= answers[i] == 1 ? chance[i] : 1 - chance[i];
            }

            var score = bank.ScorePerson(names, answers, method);
            if (!score.HasValue)
            {
                without += weight;
                continue;
            }

            total += weight;
            first += weight * (score.Value - ability);
            second += weight * (score.Value - ability) * (score.Value - ability);
        }

        var expected = averages.GetProperty(GetName(method));
        Assert.Equal(expected.GetProperty("averageError").GetDouble(), first / total, ScoresTolerance);
        Assert.Equal(expected.GetProperty("typicalError").GetDouble(), Math.Sqrt(second / total), ScoresTolerance);
        Assert.Equal(method == ScoreMethod.MaximumLikelihood ? averages.GetProperty("withoutFiniteScore").GetDouble() : 0,
            without, ScoresTolerance);
    }

    private static TheoryData<string, ScoreMethod> GetCases(JsonElement file)
    {
        var data = new TheoryData<string, ScoreMethod>();
        foreach (var entry in file.GetProperty("cases").EnumerateArray())
        {
            foreach (var method in Enum.GetValues<ScoreMethod>())
            {
                data.Add(entry.GetProperty("name").GetString()!, method);
            }
        }

        return data;
    }

    private static void Compare(string name, ScoreMethod method, JsonElement expected, double tolerance)
    {
        var entry = ReferenceFile.Find(s_scores.GetProperty("cases"), name);
        double[] discrimination = ReferenceFile.Doubles(entry.GetProperty("discrimination"));
        int[] answers = [.. entry.GetProperty("answers").EnumerateArray().Select(answer => answer.GetInt32())];
        string[] names = [.. discrimination.Select((_, i) => $"item {i}")];
        double[][] prior = [.. entry.GetProperty("prior").EnumerateArray().Select(ReferenceFile.Doubles)];
        var bank = ItemBank.FromDifficulty(names, discrimination, ReferenceFile.Doubles(entry.GetProperty("difficulty")))
            .WithPrior(AbilityPrior.Mixture(prior.Select(part => part[0]), prior.Select(part => part[1]),
                prior.Select(part => part[2])));

        var score = bank.ScorePerson(names, answers, method);

        Assert.Equal(answers.Length, score.AnswerCount);
        Assert.Equal(method, score.Method);
        if (expected.TryGetProperty(GetName(method), out var values))
        {
            Assert.True(score.HasValue);
            Assert.Equal(values[0].GetDouble(), score.Value, tolerance);
            Assert.Equal(values[1].GetDouble(), score.StandardError, tolerance);
        }
        else
        {
            // Only maximum likelihood can have no finite score, and only if every answer is the same.
            Assert.Equal(ScoreMethod.MaximumLikelihood, method);
            Assert.Single(answers.Distinct());
            Assert.False(score.HasValue);
        }
    }

    private static string GetName(ScoreMethod method) => JsonNamingPolicy.CamelCase.ConvertName(method.ToString());
}
