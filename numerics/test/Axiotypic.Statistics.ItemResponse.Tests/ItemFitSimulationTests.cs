// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Fits many simulated sets of answers and compares the results with the values behind them.</summary>
[Trait("Tier", "Slow")]
public sealed class ItemFitSimulationTests
{
    private const int Threads = 4;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void NoOrdinaryItemIsSetAside()
    {
        const int Sets = 40;
        var bank = ItemFitTests.MakeBank(40);

        var fits = Fit(Sets, ItemModel.TwoParameter, set => bank.Simulate(1_000, seed: 100 + (ulong)set, cancellationToken: Token));

        Assert.All(fits, fit => Assert.Empty(fit.Unresolved));
    }

    [Fact]
    public void DifficultiesAreRightWhenHalfOfThePeopleGetHalfOfTheItems()
    {
        const int Sets = 30;
        var bank = ItemFitTests.MakeBank(40);

        var fits = Fit(Sets, ItemModel.TwoParameter, set =>
        {
            // The people come in a random order, so every second one is a random half. They get every second item.
            var responses = bank.Simulate(2_000, seed: 200 + (ulong)set, cancellationToken: Token);
            return new AnswerRows().Add(responses, (person, item) => person % 2 == 0 || (item + person / 2) % 2 == 0).ToResponses();
        });

        AssertAverageErrors(bank, fits, 0.05);
    }

    [Fact]
    public void DifficultiesAreRightWhenAFirstScoreChoosesTheRest()
    {
        const int Sets = 120;
        const int First = 10;

        // The first ten items cover the whole range. People with fewer than five yes answers then get only the next ten.
        var order = Enumerable.Range(0, 40).OrderBy(item => item % 4).ThenBy(item => item).ToArray();
        var ordered = ItemFitTests.MakeBank(40);
        var bank = ItemBank.FromDifficulty(order.Select(item => ordered.Items[item].Name),
            order.Select(item => ordered.Items[item].Discrimination), order.Select(item => ordered.Items[item].Difficulty));

        var fits = Fit(Sets, ItemModel.TwoParameter, set =>
        {
            var responses = bank.Simulate(2_000, seed: 300 + (ulong)set, cancellationToken: Token);
            int[] scores = [.. Enumerable.Range(0, 2_000).Select(person =>
                responses.GetAnswers(person).Answers.Span[..First].Count(true))];
            return new AnswerRows().Add(responses, (person, item) => item < 2 * First || scores[person] >= 5).ToResponses();
        });

        AssertAverageErrors(bank, fits, 0.15);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void IntervalsHoldTheTrueValuesAsOftenAsTheyShould(ItemModel model)
    {
        const int Sets = 1_000;
        const int Items = 10;
        const double Level = 0.95;
        var bank = ItemBank.FromDifficulty(Enumerable.Range(0, Items).Select(i => $"item {i}"),
            Enumerable.Range(0, Items).Select(i => model == ItemModel.Rasch ? 1.3 : 0.8 + 1.2 * (i * 7 % Items) / (Items - 1)),
            Enumerable.Range(0, Items).Select(i => -1.5 + 3.0 * i / (Items - 1)));

        var fits = Fit(Sets, model, set => bank.Simulate(500, seed: 1_000 + (ulong)set, cancellationToken: Token));

        var limit = 4 * Math.Sqrt(Level * (1 - Level) / Sets);
        Assert.All(bank.Items, (item, i) =>
        {
            Assert.Equal(Level, GetShare(item.Discrimination, fit => fit.Items[i].GetDiscriminationInterval(Level)), limit);
            Assert.Equal(Level, GetShare(item.Difficulty, fit => fit.Items[i].GetDifficultyInterval(Level)), limit);
        });

        double GetShare(double truth, Func<ItemFit, (double Lower, double Upper)> getInterval) =>
            fits.Count(fit => getInterval(fit) is var (lower, upper) && lower <= truth && truth <= upper) / (double)Sets;
    }

    private static void AssertAverageErrors(ItemBank bank, ItemFit[] fits, double limit) => Assert.All(bank.Items, item =>
    {
        var errors = fits.Select(fit => fit.Bank.Items.Single(fitted => fitted.Name == item.Name).Difficulty - item.Difficulty);
        Assert.InRange(errors.Average(), -limit, limit);
    });

    /// <summary>Fits a number of sets, several at once.</summary>
    private static ItemFit[] Fit(int sets, ItemModel model, Func<int, ItemResponses> makeSet)
    {
        var fits = new ItemFit[sets];
        Parallel.For(0, sets, new ParallelOptions { MaxDegreeOfParallelism = Threads, CancellationToken = Token },
            set => fits[set] = ItemResponseModel.Fit(makeSet(set), model, cancellationToken: Token).GetFitOrThrow());
        return fits;
    }
}
