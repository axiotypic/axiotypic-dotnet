// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Fits many simulated sets of answers and compares the results with the values behind them.</summary>
[Trait("Tier", "Slow")]
public sealed class ItemFitSimulationTests
{
    private const int Threads = 4;

    // The first ten items cover the whole range, and so do the next ten.
    private static readonly ItemBank s_routeBank = MakeRouteBank();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void NoOrdinaryItemIsSetAside()
    {
        const int Sets = 40;
        var bank = ItemFitTests.MakeBank(40);

        var fits = Run(Sets, set =>
            Fit(bank.Simulate(1_000, seed: 100 + (ulong)set, cancellationToken: Token), ItemModel.TwoParameter));

        Assert.All(fits, fit => Assert.Empty(fit.Unresolved));
    }

    [Fact]
    public void DifficultiesAreRightWhenHalfOfThePeopleGetHalfOfTheItems()
    {
        const int Sets = 30;
        var bank = ItemFitTests.MakeBank(40);

        var fits = Run(Sets, set =>
        {
            // The people come in a random order, so every second one is a random half. They get every second item.
            var responses = bank.Simulate(2_000, seed: 200 + (ulong)set, cancellationToken: Token);
            return Fit(new AnswerRows().Add(responses, (person, item) => person % 2 == 0 || (item + person / 2) % 2 == 0)
                .ToResponses(), ItemModel.TwoParameter);
        });

        Assert.InRange(GetLargestAverageError(bank, fits, item => item.Difficulty), 0, 0.05);
    }

    [Fact]
    public void DifficultiesAreRightWithoutGroupsWhenAFirstScoreChoosesTheRest()
    {
        const int Sets = 120;

        var one = Run(Sets, set => Fit(SimulateRoutes(set).Responses, ItemModel.TwoParameter));
        var routes = Run(Sets, set => Fit(SimulateRoutes(set), ItemModel.TwoParameter));

        // The people on one route do not follow a normal curve, so a group for each route does harm.
        Assert.InRange(GetLargestAverageError(s_routeBank, one, item => item.Difficulty), 0, 0.15);
        Assert.InRange(GetLargestAverageError(s_routeBank, routes, item => item.Difficulty), 0.3, 1);
    }

    [Fact]
    public void DifficultiesAreRightWithGroupsWhenAgeChoosesTheItems()
    {
        // With 30 sets, chance alone can bring the largest average error with groups above 0.05. Without them the error is so
        // large that 30 sets show it.
        const int Sets = 240;
        const int SetsWithoutGroups = 30;
        var bank = ItemFitTests.MakeBank(40);

        // The means are two standard deviations of a group apart. Over everyone, the standard deviation is 1.
        var deviation = Math.Sqrt(0.5);

        var one = Run(SetsWithoutGroups, set => Fit(Simulate(set).Responses, ItemModel.TwoParameter));
        var two = Run(Sets, set => Fit(Simulate(set), ItemModel.TwoParameter));

        Assert.InRange(GetLargestAverageError(bank, two, item => item.Difficulty), 0, 0.05);
        Assert.InRange(GetLargestAverageError(bank, one, item => item.Difficulty), 0.15, 1);
        Assert.Equal(-deviation, two.Average(fit => fit.Groups[0].Mean), 0.02);
        Assert.Equal(deviation, two.Average(fit => fit.Groups[0].StandardDeviation), 0.02);
        Assert.Equal(deviation, two.Average(fit => fit.Groups[1].StandardDeviation), 0.02);

        GroupedAnswers Simulate(int set) => GroupedAnswers.Simulate(bank, seed: 400 + (ulong)set,
            [("younger", 1_000, -deviation, deviation), ("older", 1_000, deviation, deviation)],
            (group, _, item) => group == 1 || item < 20);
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

        var fits = Run(Sets, set => Fit(bank.Simulate(500, seed: 1_000 + (ulong)set, cancellationToken: Token), model));

        var limit = 4 * Math.Sqrt(Level * (1 - Level) / Sets);
        Assert.All(bank.Items, (item, i) =>
        {
            Assert.Equal(Level, GetShare(item.Discrimination, fit => fit.Items[i].GetDiscriminationInterval(Level)), limit);
            Assert.Equal(Level, GetShare(item.Difficulty, fit => fit.Items[i].GetDifficultyInterval(Level)), limit);
        });

        double GetShare(double truth, Func<ItemFit, (double Lower, double Upper)> getInterval) =>
            fits.Count(fit => getInterval(fit) is var (lower, upper) && lower <= truth && truth <= upper) / (double)Sets;
    }

    [Fact]
    public void AnEstimatedShapeReducesTheErrorsWhenAbilityIsExponential()
    {
        const int Sets = 100;
        var bank = ItemFitTests.MakeBank(10);

        var (normal, estimated) = FitBothShapes(Sets, set => SimulateExponential(bank, 1_000, seed: 500 + (ulong)set));

        // A few sets do not settle the shape.
        Assert.InRange(estimated.Length, 95, Sets);
        Assert.True(GetLargestAverageError(bank, estimated, item => item.Difficulty) <
            0.5 * GetLargestAverageError(bank, normal, item => item.Difficulty));
        Assert.True(GetLargestAverageError(bank, estimated, item => item.Discrimination) <
            0.5 * GetLargestAverageError(bank, normal, item => item.Discrimination));
    }

    [Fact]
    public void AnEstimatedShapeHasACostWhenAbilityIsNormal()
    {
        const int Sets = 100;
        var bank = ItemFitTests.MakeBank(10);

        var (normal, estimated) = FitBothShapes(Sets,
            set => bank.Simulate(1_000, seed: 600 + (ulong)set, cancellationToken: Token));

        // A curve that is close to normal says little about the two numbers, so many sets do not settle them.
        Assert.InRange(estimated.Length, 40, 80);
        Assert.InRange(GetLargestAverageError(bank, normal, item => item.Discrimination), 0, 0.1);
        Assert.InRange(GetLargestAverageError(bank, estimated, item => item.Discrimination), 0.1, 0.3);
        Assert.InRange(GetLargestAverageError(bank, estimated, item => item.Difficulty), 0, 0.1);
    }

    /// <summary>Fits both shapes, and keeps the sets that settle the shape.</summary>
    private static (ItemFit[] Normal, ItemFit[] Estimated) FitBothShapes(int sets, Func<int, ItemResponses> simulate)
    {
        var pairs = Run(sets, set =>
        {
            var responses = simulate(set);
            return (Normal: Fit(responses, ItemModel.TwoParameter), Estimated: ItemResponseModel.Fit(responses,
                ItemModel.TwoParameter, AbilityShape.Estimated, cancellationToken: Token));
        }).Where(pair => pair.Estimated is ItemFitResult.Fitted).ToArray();
        return ([.. pairs.Select(pair => pair.Normal)], [.. pairs.Select(pair => pair.Estimated.GetFitOrThrow())]);
    }

    /// <summary>Simulates people whose ability follows an exponential curve with a mean of 0 and a deviation of 1.</summary>
    private static ItemResponses SimulateExponential(ItemBank bank, int people, ulong seed)
    {
        var random = new Philox(seed);
        var rows = new AnswerRows();
        for (var person = 0; person < people; person++)
        {
            var ability = -Math.Log(1 - random.NextDouble()) - 1;
            foreach (var item in bank.Items)
            {
                rows.Add($"person {person}", item.Name, random.NextDouble() < item.Probability(ability) ? 1 : 0);
            }
        }

        return rows.ToResponses();
    }

    private static ItemBank MakeRouteBank()
    {
        var ordered = ItemFitTests.MakeBank(40);
        var items = Enumerable.Range(0, 40).OrderBy(item => item % 4).ThenBy(item => item).Select(item => ordered.Items[item]).ToArray();
        return ItemBank.FromDifficulty(items.Select(item => item.Name), items.Select(item => item.Discrimination),
            items.Select(item => item.Difficulty));
    }

    /// <summary>
    /// Simulates 2,000 people who all get the first 20 items. Those with at least five yes answers to the first ten also get
    /// the other 20. The groups are the two routes.
    /// </summary>
    private static GroupedAnswers SimulateRoutes(int set)
    {
        var responses = s_routeBank.Simulate(2_000, seed: 300 + (ulong)set, cancellationToken: Token);
        bool[] isLong = [.. Enumerable.Range(0, 2_000).Select(person => responses.GetAnswers(person).Answers.Span[..10].Count(true) >= 5)];
        return new GroupedAnswers(
            new AnswerRows().Add(responses, (person, item) => item < 20 || isLong[person]).ToResponses(),
            responses.People.Index().ToDictionary(row => row.Item, row => isLong[row.Index] ? "long" : "short"));
    }

    /// <summary>Gets the largest error of any item, after averaging the errors of each item over the fits.</summary>
    private static double GetLargestAverageError(ItemBank bank, ItemFit[] fits, Func<BankItem, double> get) =>
        bank.Items.Max(item => Math.Abs(fits.Average(fit =>
            get(fit.Bank.Items.Single(fitted => fitted.Name == item.Name)) - get(item))));

    private static ItemFit Fit(ItemResponses responses, ItemModel model) =>
        ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow();

    private static ItemFit Fit(GroupedAnswers answers, ItemModel model) =>
        ItemResponseModel.Fit(answers.Responses, model, answers.Groups, cancellationToken: Token).GetFitOrThrow();

    /// <summary>Works on a number of sets, several at once.</summary>
    private static T[] Run<T>(int sets, Func<int, T> work)
    {
        var results = new T[sets];
        Parallel.For(0, sets, new ParallelOptions { MaxDegreeOfParallelism = Threads, CancellationToken = Token },
            set => results[set] = work(set));
        return results;
    }
}
