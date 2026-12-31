// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Counts the false alarms of the checks of pairs, and how often they find two items that are alike.</summary>
[Trait("Tier", "Slow")]
public sealed class ItemPairCheckSimulationTests
{
    private const int Threads = 4;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    public void PairsThatFollowTheModelAreFlaggedAsOftenAsTheyShouldBe(ItemModel model, bool hasForms)
    {
        const int Sets = 1_000;
        var bank = MakeBank(12, model, 1.5);

        // Each form has the four items that both share, and four of its own.
        var checks = Run(Sets, set =>
        {
            var responses = bank.Simulate(hasForms ? 600 : 500, seed: 40_000 + (ulong)set, cancellationToken: Token);
            return Check(!hasForms ? responses : new AnswerRows()
                .Add(responses, (person, item) => item % 3 == 0 || item % 3 == 1 + person % 2).ToResponses(), model);
        });

        // Nobody answered two items that belong to different forms.
        Assert.Equal(hasForms ? 50 : 66, CheckFalseAlarms(checks));

        // A search of many pairs needs small p-values to be right too.
        Assert.InRange(GetShareBelow(0.01), 0.008, 0.012);
        Assert.InRange(GetShareBelow(0.001), 0.0005, 0.0015);

        double GetShareBelow(double level) => checks.Sum(check => check.Count(pair => pair.PValue < level)) /
            (double)checks.Sum(check => check.TestedCount);
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 3, 3)]
    [InlineData(ItemModel.Rasch, 8, 4)]
    [InlineData(ItemModel.TwoParameter, 4, 4)]
    [InlineData(ItemModel.TwoParameter, 8, 4)]
    public void AShortTestGivesTheRightNumberOfFalseAlarmsToo(ItemModel model, int items, int asked)
    {
        // The values of the fit take up most of the evidence about a pair in a test this short.
        const int Sets = 500;
        var bank = MakeBank(items, model, 1);

        // Each person answers items that follow each other in a circle.
        var checks = Run(Sets, set =>
        {
            var responses = bank.Simulate(asked == items ? 1_500 : 1_000, seed: 50_000 + (ulong)set, cancellationToken: Token);
            return Check(asked == items ? responses : new AnswerRows()
                .Add(responses, (person, item) => (item + person) % items < asked).ToResponses(), model);
        });

        // In a circle of eight, an item shares people with the three before it and the three after it.
        Assert.Equal(asked == items ? items * (items - 1) / 2 : items * (asked - 1), CheckFalseAlarms(checks));
    }

    [Fact]
    public void ManyItemsThatSayLittleGiveTheRightNumberOfFalseAlarmsToo()
    {
        // Only the first three items say much about ability, so a pair of them has little else to go by.
        const int Items = 9;
        const int Sets = 500;
        var bank = ItemBank.FromDifficulty(Enumerable.Range(0, Items).Select(i => $"item {i}"),
            Enumerable.Range(0, Items).Select(i => i < 3 ? 1.5 : 0.2), Enumerable.Range(0, Items).Select(i => i < 3 ? 0.75 * (i - 1) : 0));

        var checks = Run(Sets, set =>
        {
            var responses = bank.Simulate(800, seed: 70_000 + (ulong)set, cancellationToken: Token);
            return ItemResponseModel.Fit(responses, ItemModel.TwoParameter, cancellationToken: Token) is ItemFitResult.Fitted { Fit: var fit }
                ? fit.CheckPairs(responses, cancellationToken: Token)
                : null;
        });

        // Items that say so little sometimes leave the fit without an answer.
        var fitted = checks.OfType<ItemPairChecks>().ToArray();
        Assert.InRange(fitted.Length, 0.8 * Sets, Sets);
        Assert.Equal(Items * (Items - 1) / 2, CheckFalseAlarms(fitted));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void AnAnswerThatDecidesTheNextItemDoesNotMakeAPairLookAlike(ItemModel model)
    {
        // Everyone who said yes to the first item got the last one, and one in five of the others did.
        const int Items = 10;
        const int Sets = 100;
        var bank = MakeBank(Items, model, 1);

        var checks = Run(Sets, set =>
        {
            var all = bank.Simulate(2_000, seed: 80_000 + (ulong)set, cancellationToken: Token);
            var responses = new AnswerRows().Add(all, (person, item) => item < Items - 1 || person % 5 == 0 ||
                all.GetAnswers(person).Answers.Span[0]).ToResponses();
            return Check(responses, model)["item 0", $"item {Items - 1}"];
        });

        Assert.All(checks, check => Assert.InRange(check.ExtraCorrelation, -1, 1));
        Assert.Equal(0, checks.Average(check => check.ExtraCorrelation), 0.02);
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 5, 2_000)]
    [InlineData(ItemModel.Rasch, 20, 500)]
    [InlineData(ItemModel.TwoParameter, 8, 1_000)]
    [InlineData(ItemModel.TwoParameter, 20, 500)]
    public void AnItemThatRepeatsAnotherForThreePeopleInTenIsFound(ItemModel model, int items, int people)
    {
        const int Sets = 200;
        const double Repeats = 0.3;
        var bank = MakeBank(items, model, 1.5);
        var (first, second) = (items / 2 - 1, items / 2);

        var checks = Run(Sets, set =>
        {
            var responses = bank.Simulate(people, seed: 60_000 + (ulong)set, cancellationToken: Token);
            var random = new Philox(60_000 + (ulong)set);
            var rows = new AnswerRows().Add(responses, (_, item) => item != second);
            for (var person = 0; person < people; person++)
            {
                var answers = responses.GetAnswers(person).Answers.Span;
                rows.Add(responses.People[person], responses.Items[second],
                    answers[random.NextDouble() < Repeats ? first : second] ? 1 : 0);
            }

            return Check(rows.ToResponses(), model)[$"item {first}", $"item {second}"];
        });

        Assert.InRange(checks.Count(check => check.PValue < 0.05) / (double)Sets, 0.8, 1);
        var truth = GetCorrelation(bank.Items[first], bank.Items[second], Repeats);
        Assert.Equal(truth, checks.Average(check => check.ExtraCorrelation), 0.1 * truth);
    }

    /// <summary>Checks the share of p-values below 5% for each pair.</summary>
    /// <returns>The number of pairs with a p-value in any set.</returns>
    private static int CheckFalseAlarms(ItemPairChecks[] checks)
    {
        // A fit can set an item aside, so go by the names. A pair of an easy and a hard item has a p-value in only some of the sets.
        const double Level = 0.05;
        var pairs = checks.SelectMany(check => check).Where(pair => !double.IsNaN(pair.PValue))
            .GroupBy(pair => string.CompareOrdinal(pair.First, pair.Second) < 0 ? (pair.First, pair.Second) : (pair.Second, pair.First))
            .ToArray();
        Assert.All(pairs, pair => Assert.Equal(Level, pair.Count(check => check.PValue < Level) / (double)pair.Count(),
            4 * Math.Sqrt(Level * (1 - Level) / pair.Count())));
        return pairs.Length;
    }

    /// <summary>
    /// Gets the correlation of two answers at equal ability, averaged over a normal ability, if the second repeats the first.
    /// </summary>
    private static double GetCorrelation(BankItem first, BankItem second, double repeats)
    {
        var (covariance, firstSpread, secondSpread) = (0.0, 0.0, 0.0);
        for (var step = -700; step <= 700; step++)
        {
            var ability = step / 100.0;
            var weight = Math.Exp(-ability * ability / 2);
            var yes = GetChance(first);
            var otherYes = repeats * yes + (1 - repeats) * GetChance(second);
            covariance += weight * repeats * yes * (1 - yes);
            firstSpread += weight * yes * (1 - yes);
            secondSpread += weight * otherYes * (1 - otherYes);

            double GetChance(BankItem item) => 1 / (1 + Math.Exp(-item.Discrimination * (ability - item.Difficulty)));
        }

        return covariance / Math.Sqrt(firstSpread * secondSpread);
    }

    private static ItemBank MakeBank(int items, ItemModel model, double largest) => ItemBank.FromDifficulty(
        Enumerable.Range(0, items).Select(i => $"item {i}"),
        Enumerable.Range(0, items).Select(i => model == ItemModel.Rasch ? 1.3 : 0.8 + 1.4 * ((i * 7 + 3) % items) / (items - 1)),
        Enumerable.Range(0, items).Select(i => largest * (-1 + 2.0 * i / (items - 1))));

    private static ItemPairChecks Check(ItemResponses responses, ItemModel model) =>
        ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow()
            .CheckPairs(responses, cancellationToken: Token);

    /// <summary>Works on a number of sets, several at once.</summary>
    private static T[] Run<T>(int sets, Func<int, T> work)
    {
        var results = new T[sets];
        Parallel.For(0, sets, new ParallelOptions { MaxDegreeOfParallelism = Threads, CancellationToken = Token },
            set => results[set] = work(set));
        return results;
    }
}
