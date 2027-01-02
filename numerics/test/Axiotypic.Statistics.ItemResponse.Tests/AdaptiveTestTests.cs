// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class AdaptiveTestTests
{
    private static readonly string[] s_words = ["ball", "dog", "milk", "car", "jump", "tree", "think", "because"];

    private static readonly ItemBank s_bank = ItemBank.FromDifficulty(s_words, [1.2, 1.5, 1.8, 2.0, 1.6, 1.4, 1.9, 1.3],
        [-1.6, -1.2, -0.7, -0.3, 0.2, 0.6, 1.1, 1.7]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Priors => ["shifted", "mixture", "bent"];

    [Fact]
    public void EachChoiceIsThatOfASeparateSearchOverTheWholeBank()
    {
        const int People = 1_000;
        const int Length = 15;

        // The last items are copies of the first ones, so a test must take the first of two equal items.
        const int Different = 100;
        const int Copies = 20;
        var random = new Philox(20270102);
        double[] slopes = [.. Enumerable.Range(0, Different).Select(_ => 0.5 + 2 * random.NextDouble())];
        double[] places = [.. Enumerable.Range(0, Different).Select(_ => -3 + 6 * random.NextDouble())];
        slopes = [.. slopes, .. slopes[..Copies]];
        places = [.. places, .. places[..Copies]];
        string[] names = [.. Enumerable.Range(0, slopes.Length).Select(i => $"item {i}")];
        var bank = ItemBank.FromDifficulty(names, slopes, places);
        var people = bank.Simulate(People, seed: 1, cancellationToken: Token);
        var copiesOfAskedItems = 0;
        for (var person = 0; person < People; person++)
        {
            var says = people.GetAnswers(person).Answers.ToArray();
            var test = new AdaptiveTest(bank, new() { MaximumItems = Length });

            // Keep the posterior on a grid of abilities from -8 to 8, which shares no code with the library.
            double[] posterior = [.. Enumerable.Range(0, 801).Select(i => Math.Exp(-GetAbility(i) * GetAbility(i) / 2))];
            var isAsked = new bool[names.Length];
            for (var step = 0; step < Length; step++)
            {
                var mean = posterior.Select((weight, i) => weight * GetAbility(i)).Sum() / posterior.Sum();
                Assert.Equal(mean, test.Score.Value, 1e-9);
                var (best, most) = (-1, 0.0);
                for (var item = 0; item < names.Length; item++)
                {
                    var chance = GetChance(item, mean);
                    var information = slopes[item] * slopes[item] * chance * (1 - chance);
                    if (!isAsked[item] && information > most)
                    {
                        (best, most) = (item, information);
                    }
                }

                Assert.Equal(names[best], test.Next);
                test.Record(names[best], says[best]);
                isAsked[best] = true;
                copiesOfAskedItems += best >= Different ? 1 : 0;
                for (var i = 0; i < posterior.Length; i++)
                {
                    var chance = GetChance(best, GetAbility(i));
                    posterior[i] *= says[best] ? chance : 1 - chance;
                }
            }

            Assert.Null(test.Next);
        }

        // The rule for two equal items had something to decide.
        Assert.True(copiesOfAskedItems > 0);

        static double GetAbility(int i) => (i - 400) / 50.0;

        double GetChance(int item, double ability) => 1 / (1 + Math.Exp(-slopes[item] * (ability - places[item])));
    }

    [Fact]
    public void ATestWithoutOptionsAsksEveryItemOnce()
    {
        var test = new AdaptiveTest(s_bank);

        Run(test, word => word.Length < 5);

        Assert.Equal(s_words.Order(), test.AnsweredItems.Order());
        Assert.Equal(test.AnsweredItems.Select(word => word.Length < 5 ? 1 : 0), test.Answers);
    }

    [Fact]
    public void ATestWithoutAnswersHasTheScoreOfThePrior()
    {
        var test = new AdaptiveTest(s_bank.WithPrior(AbilityPrior.Normal(0.6, 0.8)));

        Assert.Equal((0.6, 0.8, 0), (test.Score.Value, test.Score.StandardError, test.Score.AnswerCount));
        Assert.Empty(test.AnsweredItems);
        Assert.Empty(test.Answers);
    }

    [Fact]
    public void TheErrorStopsATestOnlyAfterTheFewestItems()
    {
        var people = s_bank.Simulate(200, seed: 2, cancellationToken: Token);
        var options = new AdaptiveTestOptions { MinimumItems = 3, MaximumItems = 6, StandardError = 0.55 };
        var lengths = new int[s_words.Length + 1];
        for (var person = 0; person < people.People.Count; person++)
        {
            var says = people.GetAnswers(person).Answers.ToArray();
            var test = new AdaptiveTest(s_bank, options);
            while (test.Next is { } next)
            {
                Assert.True(test.Answers.Count < 3 || test.Answers.Count < 6 && test.Score.StandardError > 0.55);
                test.Record(next, says[Array.IndexOf(s_words, next)]);
            }

            Assert.True(test.Answers.Count == 6 || test.Answers.Count >= 3 && test.Score.StandardError <= 0.55);
            lengths[test.Answers.Count]++;
        }

        // Both reasons to stop came up.
        Assert.True(lengths[4] + lengths[5] > 0);
        Assert.True(lengths[6] > 0);
    }

    [Fact]
    public void AnErrorThatThePriorAlreadyMeetsStillNeedsOneAnswer()
    {
        var test = new AdaptiveTest(s_bank, new() { StandardError = 2 });
        Assert.Equal("car", test.Next);

        test.Record("car", answer: true);

        Assert.Null(test.Next);
    }

    [Fact]
    public void TheStartDecidesOnlyTheFirstItem()
    {
        var plain = new AdaptiveTest(s_bank);
        var test = new AdaptiveTest(s_bank, new() { StartAbility = 1.2 });
        Assert.Equal(("car", "think"), (plain.Next, test.Next));
        Assert.Equal(plain.Score.Value, test.Score.Value);

        plain.Record("think", answer: false);
        test.Record("think", answer: false);

        Assert.Equal(plain.Next, test.Next);
        Assert.Equal(Read(plain.Score), Read(test.Score));
    }

    [Fact]
    public void AnExcludedItemIsNeverAsked()
    {
        List<string> excluded = ["car", "milk"];
        var test = new AdaptiveTest(s_bank, new() { ExcludedItems = excluded });

        // The test read the names when it was created.
        excluded.Clear();
        Run(test, _ => true);

        Assert.Equal(s_words.Except(["car", "milk"]).Order(), test.AnsweredItems.Order());
    }

    [Fact]
    public void AnyItemWithoutAnAnswerCanBeRecorded()
    {
        var test = new AdaptiveTest(s_bank, new() { MaximumItems = 2, ExcludedItems = ["ball"] });

        test.Record("ball", answer: true);
        test.Record("because", answer: false);
        Assert.Null(test.Next);
        test.Record("dog", answer: true);

        Assert.Null(test.Next);
        Assert.Equal(Read(s_bank.ScorePerson(["ball", "because", "dog"], [1, 0, 1])), Read(test.Score));
    }

    [Fact]
    public void AFailedRecordChangesNothing()
    {
        var test = new AdaptiveTest(s_bank);
        test.Record("car", answer: true);
        var (next, score) = (test.Next, Read(test.Score));

        Assert.Throws<ArgumentException>("item", () => test.Record("car", answer: false));
        Assert.Throws<ArgumentException>("item", () => test.Record("Dog", answer: false));
        Assert.Throws<ArgumentNullException>("item", () => test.Record(null!, answer: false));

        Assert.Equal((next, score), (test.Next, Read(test.Score)));
        Assert.Equal(["car"], test.AnsweredItems);
        Assert.Equal([1], test.Answers);
    }

    [Fact]
    public void TheNearestItemWinsWhereTheInformationIsTooSmallForADouble()
    {
        var bank = ItemBank.FromDifficulty(["far", "near"], [100, 100], [20, 10]);
        Assert.Equal(0, bank.Items[1].Information(0));

        Assert.Equal("near", new AdaptiveTest(bank).Next);
    }

    [Fact]
    public void ATestContinuesFromSavedAnswers()
    {
        var people = s_bank.Simulate(100, seed: 3, cancellationToken: Token);
        foreach (var options in new AdaptiveTestOptions[]
        {
            new(),
            new() { StartAbility = -1, ExcludedItems = ["tree"] },
            new() { MinimumItems = 2, MaximumItems = 6, StandardError = 0.6 },
        })
        {
            for (var person = 0; person < people.People.Count; person++)
            {
                var says = people.GetAnswers(person).Answers.ToArray();
                var test = new AdaptiveTest(s_bank, options);
                while (true)
                {
                    var again = AdaptiveTest.Resume(s_bank, [.. test.AnsweredItems], [.. test.Answers], options);
                    Assert.Equal(test.Next, again.Next);
                    Assert.Equal(Read(test.Score), Read(again.Score));
                    Assert.Equal(test.AnsweredItems, again.AnsweredItems);
                    Assert.Equal(test.Answers, again.Answers);
                    if (test.Next is not { } next)
                    {
                        break;
                    }

                    test.Record(next, says[Array.IndexOf(s_words, next)]);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Priors))]
    public void ATestAReplayAndTheBankGiveTheSameScores(string prior)
    {
        var bank = s_bank.WithPrior(prior switch
        {
            "shifted" => AbilityPrior.Normal(0.7, 1.4),
            "mixture" => AbilityPrior.Mixture([3, 2], [-0.9, 1.1], [0.5, 0.6]),
            _ => AbilityPrior.Bent(new BentNormal(-2, 3)),
        });
        using var file = new MemoryStream();
        bank.Save(file);
        file.Position = 0;
        var loaded = ItemBank.Load(file);
        var people = bank.Simulate(300, seed: 4, cancellationToken: Token);
        var options = new AdaptiveTestOptions { MinimumItems = 2, StandardError = 0.6 };
        var replay = AdaptiveTest.Replay(bank, people, options, cancellationToken: Token);
        var loadedReplay = AdaptiveTest.Replay(loaded, people, options, cancellationToken: Token);
        var scores = bank.Score(replay.UsedAnswers, cancellationToken: Token);
        var loadedScores = loaded.Score(loadedReplay.UsedAnswers, cancellationToken: Token);
        var otherLengths = 0;
        for (var person = 0; person < people.People.Count; person++)
        {
            var says = people.GetAnswers(person).Answers.ToArray();
            var test = new AdaptiveTest(bank, options);
            var loadedTest = new AdaptiveTest(loaded, options);
            var normal = new AdaptiveTest(s_bank, options);
            foreach (var each in new[] { test, loadedTest, normal })
            {
                Run(each, word => says[Array.IndexOf(s_words, word)]);
            }

            Assert.Equal(test.AnsweredItems, loadedTest.AnsweredItems);
            Assert.Equal(Read(test.Score), Read(loadedTest.Score));
            Assert.Equal(Read(test.Score), Read(replay.Scores[person]));
            Assert.Equal(Read(test.Score), Read(loadedReplay.Scores[person]));
            Assert.Equal(Read(test.Score), Read(scores[person]));
            Assert.Equal(Read(test.Score), Read(loadedScores[person]));
            Assert.Equal(Read(test.Score), Read(bank.ScorePerson(test.AnsweredItems, test.Answers)));
            Assert.NotEqual(Read(test.Score), Read(normal.Score));
            otherLengths += test.Answers.Count != normal.Answers.Count ? 1 : 0;
        }

        // The prior also decides when a test stops.
        Assert.True(otherLengths > 0);
    }

    [Fact]
    public void ResumeChecksTheAnswers()
    {
        Assert.Throws<ArgumentNullException>("bank", () => AdaptiveTest.Resume(null!, [], []));
        Assert.Throws<ArgumentNullException>("items", () => AdaptiveTest.Resume(s_bank, null!, []));
        Assert.Throws<ArgumentNullException>("answers", () => AdaptiveTest.Resume(s_bank, [], null!));
        Assert.Throws<ArgumentException>("answers", () => AdaptiveTest.Resume(s_bank, ["car"], []));
        Assert.Throws<ArgumentException>("answers", () => AdaptiveTest.Resume(s_bank, ["car"], [2]));
        Assert.Throws<ArgumentException>("items", () => AdaptiveTest.Resume(s_bank, ["cat"], [1]));
        Assert.Throws<ArgumentException>("items", () => AdaptiveTest.Resume(s_bank, ["car", "car"], [1, 1]));
    }

    [Fact]
    public void TheOptionsAreChecked()
    {
        Assert.Throws<ArgumentNullException>("bank", () => new AdaptiveTest(null!));
        AdaptiveTestOptions[] outside =
        [
            new() { StartAbility = double.NaN },
            new() { StartAbility = double.PositiveInfinity },
            new() { MinimumItems = 0 },
            new() { MaximumItems = 0 },
            new() { MinimumItems = 5, MaximumItems = 4 },
            new() { StandardError = 0 },
            new() { StandardError = double.NaN },
            new() { StandardError = double.PositiveInfinity },
        ];
        Assert.All(outside, each =>
        {
            Assert.Throws<ArgumentOutOfRangeException>("options", () => new AdaptiveTest(s_bank, each));
            Assert.Throws<ArgumentOutOfRangeException>("options", () => AdaptiveTest.Resume(s_bank, [], [], each));
            Assert.Throws<ArgumentOutOfRangeException>("options",
                () => AdaptiveTest.Replay(s_bank, s_bank.Simulate(1, seed: 1, cancellationToken: Token), each, cancellationToken: Token));
        });
        Assert.Throws<ArgumentException>("options", () => new AdaptiveTest(s_bank, new() { ExcludedItems = ["cat"] }));
        Assert.Throws<ArgumentException>("options", () => new AdaptiveTest(s_bank, new() { ExcludedItems = null! }));
    }

    private static void Run(AdaptiveTest test, Func<string, bool> says)
    {
        while (test.Next is { } next)
        {
            test.Record(next, says(next));
        }
    }

    private static (long Value, long Error, int Count) Read(AbilityScore score) =>
        (BitConverter.DoubleToInt64Bits(score.Value), BitConverter.DoubleToInt64Bits(score.StandardError), score.AnswerCount);
}
