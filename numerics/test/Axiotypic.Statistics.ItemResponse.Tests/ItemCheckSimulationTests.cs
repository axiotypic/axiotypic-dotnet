// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Counts the false alarms of the checks, and how often they find a fault.</summary>
[Trait("Tier", "Slow")]
public sealed class ItemCheckSimulationTests
{
    private const int Threads = 4;
    private const double Level = 0.05;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    public void AnItemThatFollowsTheModelIsFlaggedAsOftenAsItShouldBe(ItemModel model, bool hasForms)
    {
        const int Sets = 1_000;
        var bank = MakeBank(hasForms ? 30 : 20, model);

        // Each form has the ten items that both share, and ten of its own.
        var checks = Run(Sets, set =>
        {
            var responses = bank.Simulate(hasForms ? 1_000 : 500, seed: 10_000 + (ulong)set, cancellationToken: Token);
            return Check(!hasForms ? responses : new AnswerRows()
                .Add(responses, (person, item) => item % 3 == 0 || item % 3 == 1 + person % 2).ToResponses(), model);
        });

        var limit = 4 * Math.Sqrt(Level * (1 - Level) / Sets);
        Assert.All(bank.Items, item => Assert.Equal(Level, GetShare(checks, item.Name), limit));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void AnItemThatOneInFivePeopleGuessIsFound(ItemModel model)
    {
        const int Sets = 200;
        const int Guessed = 15;
        var bank = MakeBank(20, model);

        var checks = Run(Sets, set =>
        {
            var seed = 20_000 + (ulong)set;
            var responses = bank.Simulate(2_000, seed, cancellationToken: Token);
            var random = new Philox(seed);
            var rows = new AnswerRows().Add(responses, (_, item) => item != Guessed);
            for (var person = 0; person < responses.People.Count; person++)
            {
                var isYes = responses.GetAnswers(person).Answers.Span[Guessed] || random.NextDouble() < 0.2;
                rows.Add(responses.People[person], responses.Items[Guessed], isYes ? 1 : 0);
            }

            return Check(rows.ToResponses(), model);
        });

        Assert.Equal(1.16, bank.Items[Guessed].Difficulty, 0.01);
        Assert.InRange(GetShare(checks, bank.Items[Guessed].Name), 0.8, 1);
    }

    private static ItemBank MakeBank(int items, ItemModel model) => ItemBank.FromDifficulty(
        Enumerable.Range(0, items).Select(i => $"item {i}"),
        Enumerable.Range(0, items).Select(i => model == ItemModel.Rasch ? 1.3 : 0.8 + 1.4 * ((i * 7 + 3) % items) / (items - 1)),
        Enumerable.Range(0, items).Select(i => -2 + 4.0 * i / (items - 1)));

    private static ItemChecks Check(ItemResponses responses, ItemModel model) =>
        ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow()
            .CheckItems(responses, cancellationToken: Token);

    /// <summary>Gets the share of the sets in which an item has a p-value below the level.</summary>
    private static double GetShare(ItemChecks[] checks, string item) =>
        checks.Count(check => check[item].PValue < Level) / (double)checks.Length;

    /// <summary>Works on a number of sets, several at once.</summary>
    private static T[] Run<T>(int sets, Func<int, T> work)
    {
        var results = new T[sets];
        Parallel.For(0, sets, new ParallelOptions { MaxDegreeOfParallelism = Threads, CancellationToken = Token },
            set => results[set] = work(set));
        return results;
    }
}
