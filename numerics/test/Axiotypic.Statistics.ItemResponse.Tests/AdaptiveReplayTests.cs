// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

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
