// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Runs the C# examples of the library's README. If a result here changes, change it there too.</summary>
public sealed class ReadmeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] s_words = ["ball", "dog", "milk", "car", "jump", "tree", "think", "because"];
    private static readonly double[] s_discrimination = [1.2, 1.5, 1.8, 2.0, 1.6, 1.4, 1.9, 1.3];
    private static readonly double[] s_difficulty = [-1.6, -1.2, -0.7, -0.3, 0.2, 0.6, 1.1, 1.7];
    private static readonly ItemBank s_bank = ItemBank.FromDifficulty(s_words, s_discrimination, s_difficulty);

    private static readonly ItemResponses s_answers = ItemResponses.Create(
        Series.Create(["Zoe", "Zoe", "Zoe", "Adam", "Adam", "Adam", "Adam", "Adam"]),
        Series.Create(["milk", "jump", "think", "ball", "dog", "milk", "car", "jump"]),
        Series.Create([1, 1, 0, 1, 1, 1, 1, 1]));

    [Fact]
    public void TheScoresMatch()
    {
        var scores = s_bank.Score(s_answers, cancellationToken: Token);
        var zoe = scores["Zoe"];
        var (lower, upper) = zoe.GetInterval(level: 0.95);

        Assert.Equal("0.44 with an error of 0.64", zoe.ToString());
        Assert.Equal((-0.81, 1.69), (Math.Round(lower, 2), Math.Round(upper, 2)));
        Assert.StartsWith("""
            Person     Score     Error  Answers
            ------  --------  --------  -------
            Zoe     0.441749  0.639172        3
            Adam    0.974159  0.696586        5

            Score: mean of the posterior. The error treats the item values as exact.
            """.ReplaceLineEndings(), scores.ToString().ReplaceLineEndings(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheRaschListMatches()
    {
        var rasch = ItemBank.FromRasch(["ball", "dog"], difficulty: [-2.1, 0.4], abilityMean: 0.5,
            abilityStandardDeviation: 1.3);

        Assert.Equal("ball: discrimination 1.3, difficulty -2", rasch.Items[0].ToString());
    }

    [Fact]
    public void ThePriorOfOneGroupMatches()
    {
        var older = s_bank.WithPrior(AbilityPrior.Normal(mean: 0.8, standardDeviation: 0.6));
        var both = s_bank.WithPrior(
            AbilityPrior.Mixture(weights: [300, 200], means: [-0.4, 0.8], standardDeviations: [0.9, 0.6]));

        Assert.Equal("0.78 with an error of 0.49", older.Score(s_answers, cancellationToken: Token)["Zoe"].ToString());
        Assert.Equal(0.08, both.Prior.Mean, 1e-15);
    }

    [Fact]
    public void TheInformationMatches()
    {
        var middle = s_bank.Information(ability: 0);
        var high = s_bank.Information(ability: 2);

        Assert.Equal((3.45, 1.32), (Math.Round(middle, 2), Math.Round(high, 2)));
        Assert.Equal((0.54, 0.87), (Math.Round(1 / Math.Sqrt(middle), 2), Math.Round(1 / Math.Sqrt(high), 2)));
    }

    [Fact]
    public void TheSimulationMatches()
    {
        var simulated = s_bank.Simulate(people: 1_000, seed: 42, cancellationToken: Token);
        var held = s_bank.Score(simulated, cancellationToken: Token)
            .Zip(simulated.TrueAbilities!,
                (score, truth) => score.GetInterval(0.95) is var (low, high) && low <= truth && truth <= high)
            .Count(isHeld => isHeld);

        Assert.Equal(950, held);
    }

    [Fact]
    public void TheFitMatches()
    {
        var sample = s_bank.Simulate(people: 1_000, seed: 42, cancellationToken: Token);
        var fit = ItemResponseModel.Fit(sample, ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow();

        var milk = fit.Items[2];
        var (easiest, hardest) = milk.GetDifficultyInterval(level: 0.95);

        Assert.Equal("milk: discrimination 1.78 with an error of 0.19, difficulty -0.63 with an error of 0.07", milk.ToString());
        Assert.Equal((-0.76, -0.51), (Math.Round(easiest, 2), Math.Round(hardest, 2)));
        Assert.Equal("0.50 with an error of 0.66", fit.Bank.Score(s_answers, cancellationToken: Token)["Zoe"].ToString());
    }

    [Fact]
    public void TheChecksMatch()
    {
        var rows = s_bank.Simulate(people: 2_000, seed: 42, cancellationToken: Token).ToDataFrame();
        var asked = rows.Column<string>("item");
        var said = rows.Column<int>("answer")
            .Select((answer, row) => asked[row] == "think" && row / s_words.Length % 5 == 0 ? 1 : answer);
        var guesses = ItemResponses.Create(rows.Column<string>("person"), asked, Series.Create([.. said]));

        var guessFit = ItemResponseModel.Fit(guesses, ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow();
        var checks = guessFit.CheckItems(guesses, cancellationToken: Token);

        Assert.Equal(["think", "milk", "jump"], checks.OrderBy(check => check.PValue).Take(3).Select(check => check.Name));
        Assert.Equal("think: a gap of 0.066, with a p-value of 2.5E-05", checks["think"].ToString());
        Assert.Equal("milk: a gap of 0.026, with a p-value of 0.13", checks["milk"].ToString());
        Assert.Contains("about 0.4 fall below 0.05 by chance.", checks.ToString(), StringComparison.Ordinal);
        Assert.Equal("below -1.5: 134 people, 0.22 said yes, and the model expects 0.10", checks["think"].Levels[0].ToString());
    }

    [Fact]
    public void TheCheckOfThePairsMatches()
    {
        var rows = s_bank.Simulate(people: 1_000, seed: 42, cancellationToken: Token).ToDataFrame();
        var asked = rows.Column<string>("item");
        var ticks = rows.Column<int>("answer").ToArray();
        var copied = ticks.Select((tick, row) => asked[row] == "dog" && row / s_words.Length % 4 == 0 ? ticks[row - 1] : tick);
        var lists = ItemResponses.Create(rows.Column<string>("person"), asked, Series.Create([.. copied]));

        var listFit = ItemResponseModel.Fit(lists, ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow();
        var pairs = listFit.CheckPairs(lists, cancellationToken: Token);
        var tested = pairs.Where(pair => !double.IsNaN(pair.PValue)).ToArray();
        var adjusted = PValueAdjustment.BenjaminiHochberg([.. tested.Select(pair => pair.PValue)]);

        Assert.Equal(
        [
            "ball and dog: an extra correlation of 0.24, with a p-value of 1.1E-09 (2.9E-08 after the adjustment)",
            "ball and milk: an extra correlation of -0.12, with a p-value of 0.00065 (0.009 after the adjustment)",
        ], tested.Zip(adjusted).Where(pair => pair.Second < 0.05)
            .Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.First} ({pair.Second:G2} after the adjustment)")));
        Assert.Equal(28, pairs.TestedCount);

        // Without one of the two words that are alike, the other pair no longer stands out.
        var fewer = new AnswerRows().Add(lists, (_, item) => lists.Items[item] != "dog").ToResponses();
        var again = ItemResponseModel.Fit(fewer, ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow()
            .CheckPairs(fewer, cancellationToken: Token);
        Assert.Equal("ball and milk: an extra correlation of -0.07, with a p-value of 0.044", again.MinBy(pair => pair.PValue)!.ToString());
        Assert.Equal(21, again.TestedCount);
    }

    [Fact]
    public void TheCheckOfTheGroupsMatches()
    {
        string[] snowWords = ["snow", "sled", "mitten", "scarf", "boot"];
        string[] townWords = ["milk", "dog", "ball", "tree", "jump", .. snowWords];
        double[] inNorth = [-1.6, -1.0, -0.2, 0.6, 1.2, -0.8, 0.9, 0.2, 0.5, -0.4];
        double[] inSouth = [.. townWords.Zip(inNorth, (word, place) => snowWords.Contains(word) ? place + 1 : place)];
        List<string> names = [], heard = [];
        List<int> known = [];
        var towns = new Dictionary<string, string>();
        foreach (var (town, places, seed) in new[] { ("north", inNorth, 1UL), ("south", inSouth, 2UL) })
        {
            var table = ItemBank.FromDifficulty(townWords, Enumerable.Repeat(1.5, 10), places)
                .Simulate(people: 600, seed, cancellationToken: Token).ToDataFrame();
            foreach (var (number, item, answer) in table.Column<string>("person")
                .Zip(table.Column<string>("item"), table.Column<int>("answer")))
            {
                names.Add($"{town} {number}");
                heard.Add(item);
                known.Add(answer);
                towns[$"{town} {number}"] = town;
            }
        }

        var twoTowns = ItemResponses.Create(Series.Create([.. names]), Series.Create([.. heard]), Series.Create([.. known]));
        var townFit = ItemResponseModel.Fit(twoTowns, ItemModel.Rasch, towns, cancellationToken: Token).GetFitOrThrow();
        var all = townFit.CheckGroups(twoTowns, towns, cancellationToken: Token);
        var linked = townFit.CheckGroups(twoTowns, towns, linkingItems: ["milk", "dog", "ball"], cancellationToken: Token);

        Assert.Equal(
            ["tree: harder for north by 0.69, with a p-value of 9.7E-13", "snow: harder for south by 0.59, with a p-value of 4.7E-09"],
            all.OrderBy(check => check.PValue).Take(2).Select(check => check.ToString()));
        Assert.Equal(["snow", "mitten", "scarf", "boot", "sled", "tree", "jump"],
            linked.OrderBy(check => check.PValue).Select(check => check.Name));
        Assert.Equal("snow: harder for south by 0.93, with a p-value of 1.8E-16", linked["snow"].ToString());
        Assert.Equal("tree: harder for north by 0.18, with a p-value of 0.12", linked["tree"].ToString());
        Assert.Equal(-0.236, linked["snow"].ChanceDifference, 0.0005);
        Assert.Contains("Each difference is south minus north, for people of equal ability.", linked.ToString(), StringComparison.Ordinal);

        int[] asked = [.. Enumerable.Range(0, names.Count).Where(row => heard[row] != "jump" || towns[names[row]] == "north")];
        var fewer = ItemResponses.Create(Series.Create([.. asked.Select(row => names[row])]),
            Series.Create([.. asked.Select(row => heard[row])]), Series.Create([.. asked.Select(row => known[row])]));
        var fewerFit = ItemResponseModel.Fit(fewer, ItemModel.Rasch, towns, cancellationToken: Token).GetFitOrThrow();
        var checks = fewerFit.CheckGroups(fewer, towns, linkingItems: ["milk", "dog", "ball"], cancellationToken: Token);

        Assert.Equal(["jump: no p-value, because a group gave fewer than five yes or fewer than five no answers"],
            checks.Where(check => check.BlankReason is not null).Select(check => check.ToString()));
    }

    [Fact]
    public void TheCheckOfPeopleMatches()
    {
        var questions = Enumerable.Range(1, 20).Select(number => $"question {number}");
        var quiz = ItemBank.FromDifficulty(questions, Enumerable.Repeat(1.4, 20),
            Enumerable.Range(0, 20).Select(place => -1.9 + 0.2 * place));
        var sheets = quiz.Simulate(people: 500, seed: 42, cancellationToken: Token).ToDataFrame();
        int[] marks = [.. sheets.Column<int>("answer")];
        Array.Reverse(marks, 6 * 20, 20);
        var marked = ItemResponses.Create(sheets.Column<string>("person"), sheets.Column<string>("item"),
            Series.Create(marks));

        var people = quiz.CheckPeople(marked, cancellationToken: Token);
        var allowed = PValueAdjustment.BenjaminiHochberg([.. people.Select(person => person.PValue)]);

        Assert.Equal(23, people.Count(person => person.PValue < 0.05));
        var (found, value) = Assert.Single(people.Zip(allowed), person => person.Second < 0.05);
        Assert.Equal("person 7: an agreement of -1.29, with a p-value of 7.2E-11 (3.6E-08 after the adjustment)",
            string.Create(CultureInfo.InvariantCulture, $"{found} ({value:G2} after the adjustment)"));
    }

    [Fact]
    public void TheCheckOfAbilityMatches()
    {
        var twoAges = AbilityPrior.Mixture(weights: [0.3, 0.7], means: [1.4, -0.6], standardDeviations: [0.4, 0.4]);
        var mixed = s_bank.WithPrior(twoAges).Simulate(people: 2_000, seed: 42, cancellationToken: Token);

        var normalFit = ItemResponseModel.Fit(mixed, ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow();
        var bentFit = ItemResponseModel.Fit(mixed, ItemModel.TwoParameter, AbilityShape.Estimated, cancellationToken: Token)
            .GetFitOrThrow();

        Assert.Equal("""
            Ability       Assumed share  Estimated share
            ------------  -------------  ---------------
            below -1.5            0.067             0.01
            -1.5 to -0.5          0.242            0.411
            -0.5 to 0.5           0.383            0.273
            0.5 to 1.5            0.242            0.192
            above 1.5             0.067            0.115

            2000 people. The gap is 0.152. The p-value is 9.9E-15.
            """.ReplaceLineEndings(),
            normalFit.CheckAbility(mixed, cancellationToken: Token).ToString().ReplaceLineEndings().TrimEnd());
        Assert.Equal(5, normalFit.CheckItems(mixed, cancellationToken: Token).Count(check => check.PValue < 0.05));
        Assert.Equal(1, bentFit.CheckItems(mixed, cancellationToken: Token).Count(check => check.PValue < 0.05));
    }

    [Fact]
    public void TheSavedBankMatches()
    {
        var sample = s_bank.Simulate(people: 1_000, seed: 42, cancellationToken: Token);
        var fit = ItemResponseModel.Fit(sample, ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow();
        var path = Path.GetTempFileName();
        try
        {
            using (var file = File.Create(path))
            {
                fit.Bank.Save(file);
            }

            using var saved = File.OpenRead(path);
            var loaded = ItemBank.Load(saved);

            Assert.Equal("0.50 with an error of 0.66", loaded.Score(s_answers, cancellationToken: Token)["Zoe"].ToString());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheAdaptiveTestMatches()
    {
        var range = Enumerable.Range(0, 200);
        var vocabulary = ItemBank.FromDifficulty(
            range.Select(i => $"word {i}"), range.Select(i => 1.5 + 0.1 * (i % 10)), range.Select(i => -2.5 + 0.025 * i));
        var rules = new AdaptiveTestOptions { MinimumItems = 10, MaximumItems = 40, StandardError = 0.25 };
        var test = new AdaptiveTest(vocabulary, rules);
        while (test.Next is { } next)
        {
            test.Record(next, Says(next));
        }

        Assert.Equal("0.52 with an error of 0.25, after 14 words", $"{test.Score}, after {test.Answers.Count} words");

        var started = new AdaptiveTest(vocabulary, rules);
        Assert.Equal("word 99", started.Next);
        started.Record("word 99", answer: true);
        var continued = AdaptiveTest.Resume(vocabulary, [.. started.AnsweredItems], [.. started.Answers], rules);
        Assert.Equal(started.Next, continued.Next);

        var pupils = vocabulary.Simulate(people: 2_000, seed: 7, cancellationToken: Token);
        var replay = AdaptiveTest.Replay(vocabulary, pupils, rules, cancellationToken: Token);
        Assert.Equal("""
            Result                             Value
            ---------------------------------  -----
            People                              2000
            Mean number of items                14.9
            Items never used                      75
            Correlation with the full score    0.976
            Correlation with the true ability   0.97

            The short score and the full score share answers, so their correlation looks better than it should.
            """.ReplaceLineEndings(), replay.ToString().ReplaceLineEndings().TrimEnd());

        static bool Says(string word) => int.Parse(word.AsSpan(5), CultureInfo.InvariantCulture) < 120;
    }

    [Fact]
    public void TheFitWithGroupsMatches()
    {
        List<string> children = [], asked = [];
        List<int> said = [];
        var ages = new Dictionary<string, string>();
        foreach (var (age, average, range, seed) in new[] { ("younger", -0.8, ..5, 1UL), ("older", 0.8, 3.., 2UL) })
        {
            var form = ItemBank.FromDifficulty(s_words[range], s_discrimination[range], s_difficulty[range])
                .WithPrior(AbilityPrior.Normal(average, standardDeviation: 0.6));
            var rows = form.Simulate(people: 1_000, seed, cancellationToken: Token).ToDataFrame();
            foreach (var (number, item, answer) in rows.Column<string>("person")
                .Zip(rows.Column<string>("item"), rows.Column<int>("answer")))
            {
                children.Add($"{age} {number}");
                asked.Add(item);
                said.Add(answer);
                ages[$"{age} {number}"] = age;
            }
        }

        var twoAges = ItemResponses.Create(Series.Create([.. children]), Series.Create([.. asked]), Series.Create([.. said]));
        var one = ItemResponseModel.Fit(twoAges, ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow();
        var two = ItemResponseModel.Fit(twoAges, ItemModel.TwoParameter, ages, cancellationToken: Token).GetFitOrThrow();

        Assert.Equal((-0.20, -0.61), (Math.Round(one.Items[2].Difficulty, 2), Math.Round(two.Items[2].Difficulty, 2)));
        Assert.Equal("younger: 1000 people, with a mean of -0.76 and a standard deviation of 0.65", two.Groups[0].ToString());
    }

    [Fact]
    public void TheSampleDoesNotSettleTheShape()
    {
        var sample = s_bank.Simulate(people: 1_000, seed: 42, cancellationToken: Token);

        var bent = ItemResponseModel.Fit(sample, ItemModel.TwoParameter, AbilityShape.Estimated, cancellationToken: Token);

        Assert.True(bent is ItemFitResult.Failure { Error: ItemFitError.UnresolvedShape });
    }
}
