// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class AdaptiveReplayTests
{
    private static readonly ItemBank s_bank = ItemFitTests.MakeBank(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void NobodyIsAskedAnItemThatTheyDidNotAnswer()
    {
        // Every third person had a short form. Nobody was asked the last item.
        var full = s_bank.Simulate(300, seed: 1, cancellationToken: Token);
        var given = new AnswerRows()
            .Add(full, (person, item) => item != 29 && (person % 3 != 0 || item % 5 == 0)).ToResponses();
        var options = new AdaptiveTestOptions { MaximumItems = 8, ExcludedItems = ["word 10"] };

        var replay = AdaptiveTest.Replay(s_bank, given, options, cancellationToken: Token);

        Assert.Null(replay.TrueCorrelation);
        Assert.Null(replay.UsedAnswers.TrueAbilities);
        Assert.Equal(given.People, replay.Scores.People);
        Assert.Equal(given.People, replay.UsedAnswers.People);
        var used = new HashSet<string>();
        for (var person = 0; person < given.People.Count; person++)
        {
            var answered = ReadAnswers(given, person).ToDictionary();
            var asked = ReadAnswers(replay.UsedAnswers, person);

            // The short form has 6 items, and one of them is excluded.
            Assert.Equal(person % 3 == 0 ? 5 : 8, asked.Length);
            Assert.All(asked, each => Assert.Equal(answered[each.Key], each.Value));

            // A test that leaves out everything the person did not answer asks the same items in the same order.
            var test = new AdaptiveTest(s_bank, options with
            {
                ExcludedItems = ["word 10", .. s_bank.Items.Select(item => item.Name).Where(name => !answered.ContainsKey(name))],
            });
            while (test.Next is { } next)
            {
                test.Record(next, answered[next]);
            }

            Assert.Equal(test.AnsweredItems, asked.Select(each => each.Key));
            Assert.Equal(test.Score.Value, replay.Scores[person].Value);
            Assert.Equal(test.Score.StandardError, replay.Scores[person].StandardError);
            used.UnionWith(test.AnsweredItems);
        }

        // An item that had no chance does not count as never used.
        string[] unused = [.. s_bank.Items.Select(item => item.Name).Where(name => name is not ("word 10" or "word 29") && !used.Contains(name))];
        Assert.NotEmpty(unused);
        Assert.Equal(unused, replay.UnusedItems);
        Assert.Equal(unused.Length, replay.NeverUsed);
        Assert.Equal((5 * 100 + 8 * 200) / 300.0, replay.MeanLength, 1e-12);
    }

    [Fact]
    public void OfTwoEqualItemsTheFirstInTheBankWinsInAnyOrderOfTheAnswers()
    {
        var bank = ItemBank.FromDifficulty(["a", "b", "c"], [1.5, 1.5, 1.5], [0, 0, 0]);
        var given = new AnswerRows().Add("Zoe", "c", 1).Add("Zoe", "b", 0).Add("Zoe", "a", 1).Add("Adam", "c", 1).Add("Adam", "b", 0)
            .ToResponses();

        var replay = AdaptiveTest.Replay(bank, given, new() { MaximumItems = 1 }, cancellationToken: Token);

        Assert.Equal(["a", "b"], replay.UsedAnswers.ToDataFrame().Column<string>("item"));
    }

    [Fact]
    public void TheUsedAnswersNameOnlyTheItemsThatTheyHold()
    {
        // Nobody can get c, and Mia answered nothing else. Zoe answered b before a, and the test asks for a first.
        var bank = ItemBank.FromDifficulty(["a", "b", "c", "d"], [2, 1.5, 1, 1], [0, 0, 0, 5]);
        var given = new AnswerRows().Add("Mia", "c", 1).Add("Zoe", "d", 0).Add("Zoe", "b", 0).Add("Zoe", "a", 1).Add("Adam", "a", 0)
            .ToResponses();
        var options = new AdaptiveTestOptions { MaximumItems = 2, ExcludedItems = ["c"] };

        var used = AdaptiveTest.Replay(bank, given, options, cancellationToken: Token).UsedAnswers;

        // Real answers list the items in the order in which they first appear.
        Assert.Equal(["a", "b"], used.Items);
        Assert.Equal(["Mia", "Zoe", "Adam"], used.People);
        Assert.Equal([], ReadAnswers(used, 0));
        Assert.Equal([new("a", true), new("b", false)], ReadAnswers(used, 1));
        Assert.Equal([new("a", false)], ReadAnswers(used, 2));

        // So a bank without the other items can score them.
        var small = ItemBank.FromDifficulty(["a", "b"], [2, 1.5], [0, 0]);
        Assert.Equal([0, 2, 1], small.Score(used, cancellationToken: Token).Select(score => score.AnswerCount));
    }

    [Fact]
    public void SimulatedAnswersThatWereUsedKeepTheOrderOfTheBank()
    {
        var people = s_bank.Simulate(50, seed: 8, cancellationToken: Token);

        var replay = AdaptiveTest.Replay(s_bank, people, new() { MaximumItems = 3 }, cancellationToken: Token);

        var unused = replay.UnusedItems.ToHashSet();
        Assert.NotEmpty(unused);
        Assert.Equal(people.Items.Where(item => !unused.Contains(item)), replay.UsedAnswers.Items);
        Assert.NotEqual(replay.UsedAnswers.Items[0], ReadAnswers(replay.UsedAnswers, 0)[0].Key);
        Assert.Equal(people.TrueAbilities!, replay.UsedAnswers.TrueAbilities!);
        for (var person = 0; person < people.People.Count; person++)
        {
            Assert.Subset(ReadAnswers(people, person).ToHashSet(), ReadAnswers(replay.UsedAnswers, person).ToHashSet());
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.1)]
    public void ScoresThatDifferOnlyByRoundingHaveNoCorrelation(double difficulty)
    {
        // Everyone has one yes to the same two items, and only the number of yes answers matters if the items are equally steep.
        var bank = ItemBank.FromDifficulty(["easy", "hard"], [1, 1], [-difficulty, difficulty]);
        var rows = new AnswerRows();
        for (var i = 0; i < 100; i++)
        {
            rows.Add($"person {i}", "easy", i % 2).Add($"person {i}", "hard", 1 - i % 2);
        }

        var replay = AdaptiveTest.Replay(bank, rows.ToResponses(), new() { MaximumItems = 1 }, cancellationToken: Token);

        Assert.NotEqual(replay.Scores[0].Value, replay.Scores[1].Value, 0.1);
        Assert.Equal(double.NaN, replay.Correlation);
    }

    [Fact]
    public void ShortScoresThatDifferOnlyByRoundingHaveNoCorrelationWithTheTruth()
    {
        // Everyone who stays has two yes answers to three equally steep items.
        var bank = ItemBank.FromDifficulty(["a", "b", "c"], [1, 1, 1], [-0.7, 0.1, 0.9]);
        var people = bank.Simulate(500, seed: 9, cancellationToken: Token);
        var yes = Enumerable.Range(0, 500).Where(i => ReadAnswers(people, i).Count(answer => answer.Value) == 2)
            .Select(i => people.People[i]).ToHashSet();
        var kept = people.KeepPeople(yes.Contains);

        var replay = AdaptiveTest.Replay(bank, kept, cancellationToken: Token);

        Assert.Equal(double.NaN, replay.TrueCorrelation);
        Assert.Equal(double.NaN, replay.Correlation);
    }

    [Fact]
    public void ScoresThatDifferALittleStillHaveACorrelation()
    {
        // A no to an item this hard says almost nothing, but the two items do not say the same.
        var bank = ItemBank.FromDifficulty(["hard", "harder"], [1, 1], [14, 15]);
        var given = new AnswerRows().Add("Zoe", "hard", 0).Add("Adam", "harder", 0).ToResponses();

        var replay = AdaptiveTest.Replay(bank, given, cancellationToken: Token);

        Assert.InRange(replay.Scores["Adam"].Value - replay.Scores["Zoe"].Value, 1e-7, 1e-5);
        Assert.Equal(1, replay.Correlation, 1e-9);
    }

    [Fact]
    public void EachPersonCostsLessMemoryThanTheBank()
    {
        const int Items = 20_000;
        var bank = ItemBank.FromDifficulty(Enumerable.Range(0, Items).Select(i => $"item {i}"), Enumerable.Repeat(1.0, Items),
            Enumerable.Range(0, Items).Select(i => -2 + 4.0 * i / Items));
        var few = MakePeople(50);
        var many = MakePeople(250);

        var extra = Measure(many) - Measure(few);

        // One flag for each item of the bank would already take this much.
        Assert.InRange(extra / 200, 0, Items - 1);

        long Measure(ItemResponses people) => AllocationCounter.Allocated(
            () => AdaptiveTest.Replay(bank, people, new() { MaximumItems = 1 }, cancellationToken: Token));

        static ItemResponses MakePeople(int count)
        {
            var rows = new AnswerRows();
            for (var i = 0; i < count; i++)
            {
                rows.Add($"person {i}", "item 9000", i % 2).Add($"person {i}", "item 11000", i % 3 == 0 ? 1 : 0);
            }

            return rows.ToResponses();
        }
    }

    [Fact]
    public void TheCorrelationsCompareTheShortScores()
    {
        var people = s_bank.Simulate(500, seed: 2, cancellationToken: Token);

        var replay = AdaptiveTest.Replay(s_bank, people, new() { MaximumItems = 6 }, cancellationToken: Token);

        var full = s_bank.Score(people, cancellationToken: Token);
        Assert.Equal(full.Select(score => score.Value), replay.FullScores.Select(score => score.Value));
        Assert.Equal(Correlate(replay.Scores, [.. full.Select(score => score.Value)]), replay.Correlation, 1e-12);
        Assert.Equal(Correlate(replay.Scores, people.TrueAbilities!), replay.TrueCorrelation!.Value, 1e-12);
        Assert.True(replay.TrueCorrelation < replay.Correlation);
        Assert.Equal(people.TrueAbilities!, replay.UsedAnswers.TrueAbilities!);
    }

    [Fact]
    public void TheNumberOfThreadsChangesNothing()
    {
        var people = s_bank.Simulate(200, seed: 3, cancellationToken: Token);
        var options = new AdaptiveTestOptions { MinimumItems = 3, StandardError = 0.45 };

        var one = AdaptiveTest.Replay(s_bank, people, options, cancellationToken: Token);
        var several = AdaptiveTest.Replay(s_bank, people, options, maxDegreeOfParallelism: 4, Token);

        Assert.Equal(one.Scores.Select(score => score.Value), several.Scores.Select(score => score.Value));
        Assert.Equal(one.UsedAnswers.ToDataFrame().Column<string>("item"), several.UsedAnswers.ToDataFrame().Column<string>("item"));
        Assert.Equal(one.Correlation, several.Correlation);
    }

    [Fact]
    public void AReplayThatCanAskNothingGivesThePrior()
    {
        var people = s_bank.Simulate(10, seed: 4, cancellationToken: Token);
        var options = new AdaptiveTestOptions { ExcludedItems = [.. s_bank.Items.Select(item => item.Name)] };

        var replay = AdaptiveTest.Replay(s_bank, people, options, cancellationToken: Token);

        Assert.All(replay.Scores, score => Assert.Equal((0, 1, 0), (score.Value, score.StandardError, score.AnswerCount)));
        Assert.Equal((0, 0), (replay.MeanLength, replay.NeverUsed));
        Assert.Equal(double.NaN, replay.Correlation);
        Assert.Equal(double.NaN, replay.TrueCorrelation);
    }

    [Fact]
    public void OnePersonHasNoCorrelation()
    {
        var replay = AdaptiveTest.Replay(s_bank, s_bank.Simulate(1, seed: 5, cancellationToken: Token), cancellationToken: Token);

        Assert.Equal(double.NaN, replay.Correlation);
        Assert.Equal(double.NaN, replay.TrueCorrelation);
        Assert.Equal(30, replay.MeanLength);
    }

    [Fact]
    public void TheReportSaysThatTheScoresShareAnswers()
    {
        var people = s_bank.Simulate(200, seed: 6, cancellationToken: Token);
        var real = new AnswerRows().Add(people).ToResponses();
        var options = new AdaptiveTestOptions { MaximumItems = 6 };

        var simulated = AdaptiveTest.Replay(s_bank, people, options, cancellationToken: Token).ToString();
        var report = AdaptiveTest.Replay(s_bank, real, options, cancellationToken: Token).ToString();

        Assert.Contains("share answers", report, StringComparison.Ordinal);
        Assert.Contains("true ability", simulated, StringComparison.Ordinal);
        Assert.DoesNotContain("true ability", report, StringComparison.Ordinal);
    }

    [Fact]
    public void TheArgumentsAreChecked()
    {
        var people = s_bank.Simulate(2, seed: 7, cancellationToken: Token);
        var other = new AnswerRows().Add("Zoe", "another item", 1).ToResponses();

        Assert.Throws<ArgumentNullException>("bank", () => AdaptiveTest.Replay(null!, people, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("responses", () => AdaptiveTest.Replay(s_bank, null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("responses", () => AdaptiveTest.Replay(s_bank, other, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism",
            () => AdaptiveTest.Replay(s_bank, people, maxDegreeOfParallelism: 0, cancellationToken: Token));
        Assert.ThrowsAny<OperationCanceledException>(
            () => AdaptiveTest.Replay(s_bank, people, cancellationToken: new CancellationToken(canceled: true)));
    }

    private static KeyValuePair<string, bool>[] ReadAnswers(ItemResponses responses, int person)
    {
        var (items, answers) = responses.GetAnswers(person);
        return [.. items.ToArray().Zip(answers.ToArray(), (item, answer) => KeyValuePair.Create(responses.Items[item], answer))];
    }

    // The definition of a correlation, from the average product of the distances to the two averages.
    private static double Correlate(AbilityScores scores, IReadOnlyList<double> others)
    {
        var (mean, otherMean) = (scores.Average(score => score.Value), others.Average());
        var products = scores.Zip(others, (score, other) => (score.Value - mean) * (other - otherMean)).Sum();
        return products / Math.Sqrt(scores.Sum(score => Math.Pow(score.Value - mean, 2)) * others.Sum(other => Math.Pow(other - otherMean, 2)));
    }
}
