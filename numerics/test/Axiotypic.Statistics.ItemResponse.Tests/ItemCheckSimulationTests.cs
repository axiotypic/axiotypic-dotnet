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
    [InlineData(ItemModel.Rasch, 3, 3)]
    [InlineData(ItemModel.Rasch, 12, 4)]
    [InlineData(ItemModel.TwoParameter, 3, 3)]
    [InlineData(ItemModel.TwoParameter, 12, 4)]
    public void AShortTestGivesTheRightNumberOfFalseAlarmsToo(ItemModel model, int items, int asked)
    {
        // The values of the other items take up most of the evidence against an item in a test this short.
        const int Sets = 1_000;
        var bank = ItemBank.FromDifficulty(Enumerable.Range(0, items).Select(i => $"item {i}"), Enumerable.Repeat(1.3, items),
            Enumerable.Range(0, items).Select(i => -1 + 2.0 * i / (items - 1)));

        // Each person answers items that follow each other in a circle.
        var checks = Run(Sets, set =>
        {
            var responses = bank.Simulate(1_000, seed: 10_000 + (ulong)set, cancellationToken: Token);
            return Check(asked == items ? responses : new AnswerRows()
                .Add(responses, (person, item) => (item + person) % items < asked).ToResponses(), model);
        });

        var limit = 4 * Math.Sqrt(Level * (1 - Level) / Sets);
        Assert.All(checks, check => Assert.Equal(items, check.TestedCount));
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

        var checks = Run(Sets, set => Check(Simulate(bank, 2_000, 20_000 + (ulong)set, Guessed,
            ability => 0.2 + 0.8 * GetChance(bank.Items[Guessed].Discrimination, bank.Items[Guessed].Difficulty, ability)), model));

        Assert.Equal(1.16, bank.Items[Guessed].Difficulty, 0.01);
        Assert.InRange(GetShare(checks, bank.Items[Guessed].Name), 0.8, 1);
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 5)]
    [InlineData(ItemModel.Rasch, 20)]
    [InlineData(ItemModel.TwoParameter, 5)]
    [InlineData(ItemModel.TwoParameter, 20)]
    public void TheGapIsRightInAShortTestToo(ItemModel model, int items)
    {
        // The last item has a curve that levels off below an ability of -1, which the model does not allow and the check does. The
        // people are many, so that chance adds little.
        const int Sets = 40;
        var bank = MakeBank(items, model);
        var name = bank.Items[^1].Name;

        var results = Run(Sets, set =>
        {
            var responses = Simulate(bank, 10_000, 30_000 + (ulong)set, items - 1, GetTruth);
            var fit = ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow();
            return (Check: fit.CheckItems(responses, cancellationToken: Token)[name], Item: fit.Items[^1]);
        });

        // The distance between the true curve and the average curve of the model, over a normal ability.
        var (discrimination, difficulty) = (results.Average(result => result.Item.Discrimination), results.Average(result => result.Item.Difficulty));
        var (squares, people, lowYes, lowPeople) = (0.0, 0.0, 0.0, 0.0);
        for (var step = -600; step <= 600; step++)
        {
            var ability = step / 100.0;
            var weight = Math.Exp(-ability * ability / 2);
            var distance = GetTruth(ability) - GetChance(discrimination, difficulty, ability);
            (squares, people) = (squares + weight * distance * distance, people + weight);
            if (ability < -1.5)
            {
                (lowYes, lowPeople) = (lowYes + weight * GetTruth(ability), lowPeople + weight);
            }
        }

        var gap = Math.Sqrt(squares / people);
        Assert.Equal(gap, results.Average(result => result.Check.Gap), 0.1 * gap);
        Assert.Equal(lowYes / lowPeople, results.Average(result => result.Check.Levels[0].YesShare), 0.02);

        static double GetTruth(double ability) => 1 / (1 + Math.Exp(1 - ability - 0.3 * ability * ability));
    }

    /// <summary>Simulates answers where one item has a curve of its own.</summary>
    private static ItemResponses Simulate(ItemBank bank, int people, ulong seed, int item, Func<double, double> curve)
    {
        var responses = bank.Simulate(people, seed, cancellationToken: Token);
        var random = new Philox(seed);
        var rows = new AnswerRows().Add(responses, (_, other) => other != item);
        for (var person = 0; person < people; person++)
        {
            rows.Add(responses.People[person], responses.Items[item], random.NextDouble() < curve(responses.TrueAbilities![person]) ? 1 : 0);
        }

        return rows.ToResponses();
    }

    private static double GetChance(double discrimination, double difficulty, double ability) =>
        1 / (1 + Math.Exp(-discrimination * (ability - difficulty)));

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
