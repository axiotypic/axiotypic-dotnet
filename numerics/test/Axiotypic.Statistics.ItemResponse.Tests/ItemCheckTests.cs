// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class ItemCheckTests
{
    private const double SciPyTolerance = 1e-7;
    private const double MirtTolerance = 1e-4;

    // The library adds up a range of ability from nodes that lie up to 0.15 apart. SciPy uses 120 nodes in each range.
    private const double ShareTolerance = 1e-5;

    private static readonly JsonElement s_checks = ReferenceFile.Load("checks.json").GetProperty("cases");
    private static readonly JsonElement s_gaps = ReferenceFile.Load("gaps.json").GetProperty("cases");
    private static readonly JsonElement s_sets = ReferenceFile.Load("fits.json").GetProperty("sets");
    private static readonly JsonElement s_groups = ReferenceFile.Load("groups.json");
    private static readonly JsonElement s_shape = ReferenceFile.Load("shape.json");

    private static readonly string[] s_names = ["four items", "answers missing", "groups", "shape", "two lengths"];
    private static readonly ItemBank s_bank = ItemFitTests.MakeBank(12);
    private static readonly ItemResponses s_responses = s_bank.Simulate(600, seed: 20);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, ItemModel> Cases =>
    [
        .. from name in s_names
           from model in Enum.GetValues<ItemModel>()
           select new TheoryDataRow<string, ItemModel>(name, model),
    ];

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheChecksMatchSciPy(string name, ItemModel model)
    {
        var expected = s_checks.EnumerateArray().Single(check => check.GetProperty("name").GetString() == name &&
            check.GetProperty("model").GetString() == (model == ItemModel.Rasch ? "rasch" : "twoParameter"));
        var (responses, groups) = Read(name);
        var fit = groups is not null
            ? ItemResponseModel.Fit(responses, model, groups, cancellationToken: Token).GetFitOrThrow()
            : ItemResponseModel.Fit(responses, model, name is "shape" or "two lengths" ? AbilityShape.Estimated : AbilityShape.Normal,
                cancellationToken: Token).GetFitOrThrow();

        var checks = fit.CheckItems(responses, groups, cancellationToken: Token);

        Assert.Equal(fit.Items.Count, checks.TestedCount);
        for (var i = 0; i < fit.Items.Count; i++)
        {
            var check = checks[$"item {i}"];
            Assert.Equal(expected.GetProperty("pValues")[i].GetDouble(), check.PValue, SciPyTolerance);
            Assert.Equal(expected.GetProperty("gaps")[i].GetDouble(), check.Gap, SciPyTolerance);
            Assert.Equal(check.AnswerCount, check.Levels.Sum(level => level.PersonCount), 1e-6);
            Assert.All(check.Levels, (level, place) =>
            {
                var numbers = ReferenceFile.Doubles(expected.GetProperty("levels")[i][place]).ToArray();
                Assert.Equal(numbers[0], level.PersonCount, ShareTolerance * check.AnswerCount);
                Assert.Equal(numbers[1], level.YesShare, ShareTolerance);
                Assert.Equal(numbers[2], level.ModelShare, ShareTolerance);
            });
        }
    }

    [Theory]
    [InlineData(ItemModel.Rasch, "rasch")]
    [InlineData(ItemModel.TwoParameter, "twoParameter")]
    public void TheGapsMatchMirt(ItemModel model, string name)
    {
        var (responses, _) = Read("shape");
        var fit = Fit(responses, model);

        var checks = fit.CheckItems(responses, cancellationToken: Token);

        Assert.All(ReferenceFile.Doubles(ReferenceFile.Find(s_gaps, name).GetProperty("gaps")),
            (gap, i) => Assert.Equal(gap, checks[$"item {i}"].Gap, MirtTolerance));
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 12)]
    [InlineData(ItemModel.Rasch, 8)]
    [InlineData(ItemModel.TwoParameter, 12)]
    [InlineData(ItemModel.TwoParameter, 8)]
    public void OneThreadAndFourGiveTheSameChecks(ItemModel model, int asked)
    {
        // Leave out other items for each person, so that few of them answered the same ones.
        var responses = new AnswerRows().Add(s_responses, (person, item) => (item * 5 + person) % 12 < asked - person % 3).ToResponses();
        var fit = Fit(responses, model);

        var one = fit.CheckItems(responses, cancellationToken: Token);
        var four = fit.CheckItems(responses, maxDegreeOfParallelism: 4, cancellationToken: Token);

        Assert.Equal(one.Select(Describe), four.Select(Describe));
    }

    [Fact]
    public void AnItemThatSomePeopleGuessHasTheLargestGap()
    {
        const int Guessed = 8;
        var rows = new AnswerRows();
        var ordinary = s_bank.Simulate(3_000, seed: 21, cancellationToken: Token);
        for (var person = 0; person < ordinary.People.Count; person++)
        {
            var (items, answers) = ordinary.GetAnswers(person);
            for (var i = 0; i < items.Length; i++)
            {
                // Every fourth person says yes to this item, whatever they know.
                var isGuess = items.Span[i] == Guessed && person % 4 == 0;
                rows.Add(ordinary.People[person], ordinary.Items[items.Span[i]], answers.Span[i] || isGuess ? 1 : 0);
            }
        }

        var responses = rows.ToResponses();
        var checks = Fit(responses, ItemModel.TwoParameter).CheckItems(responses, cancellationToken: Token);
        var guessed = checks[Guessed];

        Assert.InRange(guessed.PValue, 0, 1e-6);
        Assert.Equal(guessed, checks.MaxBy(check => check.Gap));
        Assert.Equal(guessed, checks.MinBy(check => check.PValue));

        // People with little ability say yes more often than any curve of the model can allow.
        Assert.True(guessed.Levels[0].YesShare > guessed.Levels[0].ModelShare + 0.05);
    }

    [Fact]
    public void ARaschFitFindsAnItemThatIsSteeperThanTheOthers()
    {
        var bank = ItemBank.FromDifficulty(Enumerable.Range(0, 10).Select(i => $"item {i}"),
            Enumerable.Range(0, 10).Select(i => i == 4 ? 3.0 : 1.2), Enumerable.Range(0, 10).Select(i => -1.5 + i / 3.0));
        var responses = bank.Simulate(1_500, seed: 22, cancellationToken: Token);

        var rasch = Fit(responses, ItemModel.Rasch).CheckItems(responses, cancellationToken: Token);
        var both = Fit(responses, ItemModel.TwoParameter).CheckItems(responses, cancellationToken: Token);

        Assert.InRange(rasch["item 4"].PValue, 0, 1e-6);
        Assert.Equal("item 4", rasch.MaxBy(check => check.Gap)!.Name);
        Assert.InRange(both["item 4"].PValue, 0.01, 1);
    }

    [Theory]
    [InlineData(AbilityShape.Normal)]
    [InlineData(AbilityShape.Estimated)]
    public void ASavedFitGivesTheSameChecks(AbilityShape shape)
    {
        var responses = s_bank.WithPrior(AbilityPrior.Bent(new BentNormal(-2, 3))).Simulate(1_500, seed: 70, cancellationToken: Token);
        var fit = ItemResponseModel.Fit(responses, ItemModel.TwoParameter, shape, cancellationToken: Token).GetFitOrThrow();
        using var file = new MemoryStream();
        fit.Save(file);
        file.Position = 0;

        var checks = ItemFit.Load(file).CheckItems(responses, cancellationToken: Token);

        Assert.Equal(fit.CheckItems(responses, cancellationToken: Token).Select(Describe), checks.Select(Describe));
    }

    [Fact]
    public void TheOrderOfTheAnswersDoesNotMatter()
    {
        // Another order rounds the sums in another way. Use several sets, because that rarely shows in one.
        const int Sets = 10;
        const double Tolerance = 1e-9;
        var bank = ItemBank.FromDifficulty(Enumerable.Range(0, 12).Select(item => $"word {item}"),
            Enumerable.Range(0, 12).Select(item => 0.8 + item % 4 * 0.4), Enumerable.Range(0, 12).Select(item => -2 + item / 3.0));
        for (var set = 0; set < Sets; set++)
        {
            var responses = bank.Simulate(500, (ulong)set, cancellationToken: Token);
            var backwards = new AnswerRows();
            for (var person = responses.People.Count - 1; person >= 0; person--)
            {
                var (items, answers) = responses.GetAnswers(person);
                for (var i = items.Length - 1; i >= 0; i--)
                {
                    backwards.Add(responses.People[person], responses.Items[items.Span[i]], answers.Span[i] ? 1 : 0);
                }
            }

            var fit = Fit(responses, ItemModel.TwoParameter);
            var expected = fit.CheckItems(responses, cancellationToken: Token);
            var actual = fit.CheckItems(backwards.ToResponses(), cancellationToken: Token);

            Assert.All(expected.Zip(actual), pair =>
            {
                Assert.Equal(pair.First.Name, pair.Second.Name);
                Assert.Equal(pair.First.PValue, pair.Second.PValue, Tolerance);
                Assert.Equal(pair.First.Gap, pair.Second.Gap, Tolerance);
            });
        }
    }

    [Fact]
    public void ACurveThatGetsSteeperWithoutEndHasNoGap()
    {
        // The second item fits a step from a small chance to certainty better than any curve.
        var bank = ItemBank.FromDifficulty(["A", "B", "C", "D", "E"], [1.3, 1.3, 1.3, 1.3, 1.3], [-1, -0.5, 0, 0.5, 1]);
        var responses = bank.Simulate(100, seed: 23, cancellationToken: Token);

        var checks = Fit(responses, ItemModel.Rasch).CheckItems(responses, cancellationToken: Token);

        Assert.Equal(double.NaN, checks["B"].Gap);
        Assert.InRange(checks["B"].PValue, 0, 1);
        Assert.All(checks["B"].Levels,
            level => Assert.Equal((double.NaN, double.NaN, double.NaN), (level.PersonCount, level.YesShare, level.ModelShare)));
        Assert.Equal("below -1.5: the answers cannot tell", checks["B"].Levels[0].ToString());
        Assert.Contains("A blank means that the answers cannot tell.", checks.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TheRangesOfAbilityHoldEveryYes(ItemModel model)
    {
        // With few people, many of the best curves are steep.
        const int Sets = 40;
        var bank = ItemBank.FromDifficulty(["A", "B", "C", "D", "E"], [1.3, 1.3, 1.3, 1.3, 1.3], [-1, -0.5, 0, 0.5, 1]);
        var (settled, unsettled) = (0, 0);
        for (var set = 0; set < Sets; set++)
        {
            var responses = bank.Simulate(100, (ulong)set, cancellationToken: Token);
            if (ItemResponseModel.Fit(responses, model, cancellationToken: Token) is not ItemFitResult.Fitted { Fit: var fit })
            {
                continue;
            }

            foreach (var (item, check) in fit.Items.Zip(fit.CheckItems(responses, cancellationToken: Token)))
            {
                if (double.IsNaN(check.Gap))
                {
                    unsettled++;
                    continue;
                }

                settled++;
                Assert.Equal(item.AnswerCount, check.Levels.Sum(level => level.PersonCount), 1e-5);
                Assert.Equal(item.YesCount,
                    check.Levels.Sum(level => level.PersonCount > 0 ? level.PersonCount * level.YesShare : 0), 1e-5);
            }
        }

        Assert.InRange(settled, 3 * unsettled, int.MaxValue);
        Assert.NotEqual(0, unsettled);
    }

    [Fact]
    public void ASteepCurveGetsNodesThatAreCloserTogether()
    {
        // One item is much steeper than the slope that a Rasch fit gives to all of them.
        const double Tolerance = 1e-7;
        var bank = ItemBank.FromDifficulty(Enumerable.Range(0, 12).Select(item => $"word {item}"),
            Enumerable.Range(0, 12).Select(item => item == 6 ? 12.0 : 1.2), Enumerable.Range(0, 12).Select(item => -1.5 + item / 4.0));
        var responses = bank.Simulate(2_000, seed: 31, cancellationToken: Token);
        var fit = Fit(responses, ItemModel.Rasch);
        var answers = FittedAnswers.Create(fit, responses, groups: null, workers: 1, Token);
        var fine = answers.Refine(1, Token).Refine(1, Token).Refine(1, Token);
        var search = new ItemCurveSearch(fine);
        search.Improve(search.Start(6));
        search.CountPeople();

        // Work out the gap again on the finest nodes.
        var (squares, people) = (0.0, 0.0);
        for (var node = 0; node < search.YesCounts.Length; node++)
        {
            var count = search.YesCounts[node] + search.NoCounts[node];
            var distance = search.YesChances[node] - search.ModelChances[node];
            (squares, people) = (squares + count * distance * distance, people + count);
        }

        Assert.True(answers.Likelihood.IsTooCoarseFor(search.Best.GetSteepness(9)));
        Assert.Equal(Math.Sqrt(squares / people), fit.CheckItems(responses, cancellationToken: Token)["word 6"].Gap, Tolerance);
    }

    [Theory]
    [InlineData(-0.3, 1.5, 0)]
    [InlineData(0.4, -2, 0.3)]
    [InlineData(-1, 0, 0.5)]
    [InlineData(2, 1.1, -1e-9)]
    [InlineData(1, 30, 25)]
    public void TheSteepnessIsThatOfTheNearestPole(double intercept, double slope, double square)
    {
        // Look for the point nearest to the real line where one plus the odds is 0.
        var steepness = new ItemCurveSearch.Curve(intercept, slope, square).GetSteepness(1e12);

        var nearest = Math.PI / steepness;
        var discriminant = Complex.Sqrt(new Complex(slope * slope - 4 * square * intercept, 4 * square * Math.PI));
        var poles = square == 0 ? [new Complex(-intercept, Math.PI) / slope]
            : new[] { (-slope + discriminant) / (2 * square), (-slope - discriminant) / (2 * square) };
        Assert.All(poles, pole => Assert.Equal(-1, Complex.Exp(intercept + pole * (slope + pole * square)).Real, 1e-5));
        Assert.Equal(poles.Min(pole => Math.Abs(pole.Imaginary)), nearest, 1e-6 * nearest);
    }

    [Fact]
    public void ACurveWithoutASlopeHasNoPole() =>
        Assert.Equal(0, new ItemCurveSearch.Curve(1, 0, 0).GetSteepness(9));

    [Fact]
    public void AnItemThatWasSetAsideHasNoCheck()
    {
        var rows = new AnswerRows().Add(s_responses);
        for (var person = 0; person < s_responses.People.Count; person++)
        {
            rows.Add(s_responses.People[person], "one yes", person == 0 ? 1 : 0);
        }

        var responses = rows.ToResponses();
        var fit = Fit(responses, ItemModel.TwoParameter);
        var checks = fit.CheckItems(responses, cancellationToken: Token);

        Assert.Equal("one yes", Assert.Single(fit.Unresolved).Name);
        Assert.Equal(fit.Items.Select(item => item.Name), checks.Select(check => check.Name));
        Assert.Throws<ArgumentException>(() => checks["one yes"]);
    }

    [Fact]
    public void OtherAnswersAreRefused()
    {
        var fit = Fit(s_responses, ItemModel.TwoParameter);
        var people = s_responses.People;
        var items = s_responses.Items;

        // Two people swap their answers to one item, so that the counts stay the same.
        var (first, second) = (0, Enumerable.Range(0, people.Count).First(person => Get(person) != Get(0)));
        var swapped = new AnswerRows().Add(s_responses, (person, item) => item > 0 || (person != first && person != second))
            .Add(people[first], items[0], Get(second) ? 1 : 0).Add(people[second], items[0], Get(first) ? 1 : 0).ToResponses();

        Refuse("The answers are not the ones that were fitted.", swapped);
        Refuse("The answers to the item word 0 are not the ones that were fitted.",
            new AnswerRows().Add(s_responses, (person, item) => item > 0 || person > 0).ToResponses());
        Refuse("There are no answers to the item word 3.",
            new AnswerRows().Add(s_responses, (_, item) => item != 3).ToResponses());
        Refuse("The fit has no item another.", new AnswerRows().Add(s_responses).Add(people[0], "another", 1).ToResponses());
        Assert.Throws<ArgumentNullException>("responses", () => fit.CheckItems(null!, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism",
            () => fit.CheckItems(s_responses, maxDegreeOfParallelism: 0, cancellationToken: Token));

        void Refuse(string message, ItemResponses responses) => Assert.StartsWith(message,
            Assert.Throws<ArgumentException>(nameof(responses), () => fit.CheckItems(responses, cancellationToken: Token)).Message,
            StringComparison.Ordinal);

        bool Get(int person) => s_responses.GetAnswers(person).Answers.Span[0];
    }

    [Fact]
    public void TheGroupsMustBeTheOnesThatWereFitted()
    {
        var (responses, groups) = Read("groups");
        var fit = ItemResponseModel.Fit(responses, ItemModel.TwoParameter, groups!, cancellationToken: Token).GetFitOrThrow();
        var moved = new Dictionary<string, string>(groups!);
        var older = moved.First(entry => entry.Value == "older").Key;
        var younger = moved.First(entry => entry.Value == "younger").Key;
        (moved[older], moved[younger]) = ("younger", "older");
        var renamed = groups!.ToDictionary(entry => entry.Key, entry => entry.Value + "s");

        Assert.StartsWith("The fit has groups.", Refuse(fit, null, "groups"), StringComparison.Ordinal);
        Assert.StartsWith("The answers or the groups are not", Refuse(fit, moved, "responses"), StringComparison.Ordinal);
        Assert.StartsWith("The fit has no group", Refuse(fit, renamed, "groups"), StringComparison.Ordinal);
        Assert.StartsWith("The fit has no groups.",
            Refuse(Fit(responses, ItemModel.TwoParameter), groups, "groups"), StringComparison.Ordinal);

        string Refuse(ItemFit checkedFit, IReadOnlyDictionary<string, string>? used, string parameter) =>
            Assert.Throws<ArgumentException>(parameter, () => checkedFit.CheckItems(responses, used, cancellationToken: Token)).Message;
    }

    [Fact]
    public void ACanceledTokenStopsTheCheck()
    {
        var fit = Fit(s_responses, ItemModel.TwoParameter);

        Assert.ThrowsAny<OperationCanceledException>(
            () => fit.CheckItems(s_responses, cancellationToken: new CancellationToken(canceled: true)));
    }

    [Fact]
    public void APassMatchesASumOverManyAbilities()
    {
        // The other answers put the first person high up, and a steep easy item says that they are low. Without that item, the
        // nodes that matter are far from the ones that the person's weights hold.
        double[] slopes = [40, 2, 2, 2, 2, 2, 2];
        double[] difficulties = [-2, 0, 0, 0, 0, 0, 0];
        string[] rows = ["0111111", "1010101"];
        var answers = Weigh(rows, slopes, difficulties);

        var pass = new ItemCurveSearch(answers).Start(0);
        var withoutFarNodes = new ItemCurveSearch(answers, largestEnd: 1).Start(0);

        var derivatives = new double[3];
        var information = new double[9];
        foreach (var row in rows)
        {
            // The chance of each answer to the steep item, and how it moves, with the other answers fixed.
            var (yes, no, all) = (0.0, 0.0, 0.0);
            var moves = new double[3];
            for (var step = -9_000; step <= 9_000; step++)
            {
                var ability = step / 1_000.0;
                var weight = Math.Exp(-ability * ability / 2);
                for (var item = 1; item < slopes.Length; item++)
                {
                    weight *= GetChance(item, row[item] == '1', ability);
                }

                var chance = GetChance(0, true, ability);
                (yes, no, all) = (yes + weight * chance, no + weight * GetChance(0, false, ability), all + weight);
                for (var function = 0; function < 3; function++)
                {
                    moves[function] += weight * chance * GetChance(0, false, ability) * Math.Pow(ability, function);
                }
            }

            for (var i = 0; i < 3; i++)
            {
                derivatives[i] += row[0] == '1' ? moves[i] / yes : -moves[i] / no;
                for (var j = 0; j < 3; j++)
                {
                    information[3 * i + j] += moves[i] * moves[j] / (yes * no);
                }
            }
        }

        Assert.All(derivatives, (value, i) => Assert.Equal(value, pass.Derivatives[i], 1e-9 * Math.Abs(value)));
        Assert.All(information, (value, i) => Assert.Equal(value, pass.Information[i], 1e-9 * Math.Abs(value)));
        Assert.NotEqual(information[0], withoutFarNodes.Information[0], 1e-3 * information[0]);

        double GetChance(int item, bool answer, double ability) =>
            1 / (1 + Math.Exp((answer ? -1 : 1) * slopes[item] * (ability - difficulties[item])));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TheNodesOfAPersonGiveTheResultOfAllNodes(ItemModel model)
    {
        const double Tolerance = 1e-9;
        var answers = FittedAnswers.Create(Fit(s_responses, model), s_responses, groups: null, workers: 1, Token);
        var (some, all) = (new ItemCurveSearch(answers), new ItemCurveSearch(answers, largestEnd: -1));

        for (var item = 0; item < answers.Data.ItemCount; item++)
        {
            Assert.True(some.Improve(some.Start(item)));
            Assert.True(all.Improve(all.Start(item)));
            some.CountPeople();
            all.CountPeople();

            for (var node = 0; node < answers.Likelihood.NodeCount; node++)
            {
                Assert.Equal(all.YesChances[node], some.YesChances[node], Tolerance);
                Assert.Equal(all.YesCounts[node], some.YesCounts[node], Tolerance);
                Assert.Equal(all.NoCounts[node], some.NoCounts[node], Tolerance);
                Assert.Equal(all.ModelChances[node], some.ModelChances[node], Tolerance);
            }
        }
    }

    [Fact]
    public void AnItemThatTooFewPeopleAnsweredHasNoGap()
    {
        var search = new ItemCurveSearch(Weigh(["011", "101"], [1, 1, 1], [0, 0, 0]));

        Assert.False(search.Improve(search.Start(0)));
    }

    [Fact]
    public void TheTableShowsTheSmallestPValuesFirst()
    {
        var checks = new ItemChecks(
        [
            new ItemCheck("a", 90, 0.01, 0.5, []),
            new ItemCheck("b", 80, double.NaN, double.NaN, []),
            new ItemCheck("c", 70, 0.125, 0.001, []),
        ]);
        var frame = checks.ToDataFrame();

        Assert.Equal((3, 2), (checks.Count, checks.TestedCount));
        Assert.Equal("""
            Item  Answers    Gap  P-value
            ----  -------  -----  -------
            c          70  0.125    0.001
            a          90   0.01      0.5
            b          80

            2 items have a p-value. If the model is right for all of them, about 0.1 fall below 0.05 by chance.
            A blank means that the answers cannot tell.
            """.ReplaceLineEndings(), checks.ToString().ReplaceLineEndings().TrimEnd());
        Assert.Equal(["a", "b", "c"], frame.Column<string>("item"));
        Assert.Equal([90, 80, 70], frame.Column<int>("answers"));
        Assert.Equal([0.01, double.NaN, 0.125], frame.Column<double>("gap"));
        Assert.Equal([0.5, double.NaN, 0.001], frame.Column<double>("pValue"));
        Assert.Equal("c: a gap of 0.125, with a p-value of 0.001", checks[2].ToString());
        Assert.Throws<ArgumentOutOfRangeException>(() => checks[3]);
        Assert.Throws<ArgumentException>("item", () => checks["d"]);
        Assert.DoesNotContain("b  ", TextContentWriter.Render(checks, new ContentOptions { MaxRows = 2 }), StringComparison.Ordinal);
    }

    [Fact]
    public void ARangeOfAbilityDescribesItself()
    {
        Assert.Equal("below -1.5: 12 people, 0.25 said yes, and the model expects 0.11",
            new ItemCheckLevel(double.NegativeInfinity, -1.5, 12.3, 0.25, 0.111).ToString());
        Assert.Equal("-0.5 to 0.5: 12 people, 0.25 said yes, and the model expects 0.11",
            new ItemCheckLevel(-0.5, 0.5, 12.3, 0.25, 0.111).ToString());
        Assert.Equal("above 1.5: 12 people, 0.25 said yes, and the model expects 0.11",
            new ItemCheckLevel(1.5, double.PositiveInfinity, 12.3, 0.25, 0.111).ToString());
    }

    [Fact]
    public void TheCultureDoesNotChangeTheTextOfARange()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");

            Assert.Equal("1,5", 1.5.ToString("0.#", CultureInfo.CurrentCulture));
            Assert.Equal("-1.5 to -0.5: 12 people, 0.25 said yes, and the model expects 0.11",
                new ItemCheckLevel(-1.5, -0.5, 12.3, 0.25, 0.111).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>Weighs the abilities of a few people for items with known values.</summary>
    private static FittedAnswers Weigh(string[] rows, double[] slopes, double[] difficulties)
    {
        var responses = AnswerRows.Read(rows).ToResponses();
        var items = responses.Items.Select((name, item) => new FittedItem(name, slopes[item], difficulties[item], 0, 0,
            rows.Length, rows.Count(row => row[item] == '1')));

        // The check compares the likelihood with that of the fit, so work it out first.
        var data = FitData.Create(responses, [.. Enumerable.Range(0, slopes.Length)], Token);
        var likelihood = new MarginalLikelihood(data, 480, MarginalLikelihood.Range, workers: 1);
        var logLikelihood = likelihood.Evaluate(new ItemValues(slopes, [.. slopes.Zip(difficulties, (slope, place) => -slope * place)]),
            NormalCurves.Create(data), Token);
        var fit = new ItemFit(ItemModel.TwoParameter, AbilityShape.Normal, [.. items], [], [], AbilityPrior.StandardNormal, logLikelihood,
            rows.Length, likelihood.NodeCount, 1);
        return FittedAnswers.Create(fit, responses, groups: null, workers: 1, Token);
    }

    private static ItemFit Fit(ItemResponses responses, ItemModel model) =>
        ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow();

    private static (string, double, double, string) Describe(ItemCheck check) =>
        (check.Name, check.Gap, check.PValue, string.Join("; ", check.Levels));

    private static (ItemResponses Responses, Dictionary<string, string>? Groups) Read(string name)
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
