// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Counts the false alarms of the check of people, and how often it finds someone who tosses a coin.</summary>
[Trait("Tier", "Slow")]
public sealed class PersonCheckSimulationTests
{
    private const int Threads = 4;
    private const double Level = 0.05;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    public void PeopleWhoFollowTheModelAreSeldomFlagged(ItemModel model, bool hasForms)
    {
        const int Sets = 1_000;
        var bank = MakeBank(hasForms ? 30 : 20, model);

        // Each form has the ten items that both share, and ten of its own.
        var sets = Run(Sets, set =>
        {
            var responses = bank.Simulate(hasForms ? 1_000 : 500, seed: 60_000 + (ulong)set, cancellationToken: Token);
            return Check(!hasForms ? responses : new AnswerRows()
                .Add(responses, (person, item) => item % 3 == 0 || item % 3 == 1 + person % 2).ToResponses(), model);
        });
        var checks = sets.SelectMany(set => set).ToArray();
        Assert.DoesNotContain(checks, check => double.IsNaN(check.PValue));

        // The people of one set share a fit, so count the share of each set once. Averaging over the abilities that the answers allow
        // makes the p-value a little cautious, so the rate is below 5% by more than chance. It must not be above, or far below.
        // A search looks at the smallest values, so limit those too.
        var shares = sets.Select(set => GetShare([.. set], Level)).ToArray();
        var average = shares.Average();
        var error = Math.Sqrt(shares.Sum(share => (share - average) * (share - average)) / (Sets - 1) / Sets);
        TestContext.Current.TestOutputHelper?.WriteLine($"{average:P3} of the people, with a standard error of {error:P3}");
        Assert.InRange(average, 0.04 + 4 * error, Level + 4 * error);
        Assert.InRange(GetShare(checks, 0.01), 0.005, 0.015);
        Assert.InRange(GetShare(checks, 0.001), 0, 0.002);
        Assert.InRange(GetShare(checks, 0.0001), 0, 0.0003);
        Assert.Equal(1, GetMeanAgreement(checks), 0.05);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void AShortTestGivesNoExtraFalseAlarms(ItemModel model)
    {
        var bank = MakeBank(8, model);

        var checks = Run(200, set => Check(bank.Simulate(1_000, seed: 61_000 + (ulong)set, cancellationToken: Token), model))
            .SelectMany(set => set).ToArray();

        Assert.InRange(GetShare(checks, Level), 0.03, 0.06);
        Assert.InRange(GetShare(checks, 0.001), 0, 0.002);
    }

    [Theory]
    [InlineData(ItemModel.Rasch, -2)]
    [InlineData(ItemModel.Rasch, 2)]
    [InlineData(ItemModel.TwoParameter, -2)]
    [InlineData(ItemModel.TwoParameter, 2)]
    public void PeopleFarFromTheAverageLookNormalToo(ItemModel model, double ability)
    {
        // These people come from another population than the prior says.
        var bank = MakeBank(20, model);
        var responses = bank.WithPrior(AbilityPrior.Normal(ability, 0.01)).Simulate(20_000, seed: 62_000, Threads, Token);

        var checks = bank.CheckPeople(responses, Threads, Token);

        Assert.InRange(GetShare(checks, Level), 0.025, 0.06);
        Assert.InRange(GetShare(checks, 0.001), 0, 0.002);
        Assert.Equal(1, GetMeanAgreement(checks), 0.1);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void SomeoneWhoTossesACoinIsFound(ItemModel model)
    {
        const int Sets = 200;
        var bank = MakeBank(40, model);

        // The chance of a yes to these items is 0.5, give or take 0.001, whatever the ability.
        var coins = ItemBank.FromDifficulty(bank.Items.Select(item => item.Name), Enumerable.Repeat(0.001, 40),
            Enumerable.Repeat(0.0, 40));

        var checks = Run(Sets, set =>
        {
            // Person 1 comes from the coins, and the others from the bank.
            var coin = coins.Simulate(1, seed: 64_000 + (ulong)set, cancellationToken: Token);
            var responses = bank.Simulate(500, seed: 63_000 + (ulong)set, cancellationToken: Token);
            var rows = new AnswerRows().Add(coin).Add(responses, (person, _) => person != 0);
            return Check(rows.ToResponses(), model)[coin.People[0]];
        });

        Assert.InRange(GetShare(checks, Level), 0.8, 1);
        Assert.Equal(0, GetMeanAgreement(checks), 0.1);
    }

    private static PersonChecks Check(ItemResponses responses, ItemModel model) =>
        ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow().Bank
            .CheckPeople(responses, cancellationToken: Token);

    private static double GetShare(IReadOnlyCollection<PersonCheck> checks, double level) =>
        checks.Count(check => check.PValue < level) / (double)checks.Count;

    private static double GetMeanAgreement(IEnumerable<PersonCheck> checks) =>
        checks.Where(check => !double.IsNaN(check.Agreement)).Average(check => check.Agreement);

    private static ItemBank MakeBank(int items, ItemModel model) => ItemBank.FromDifficulty(
        Enumerable.Range(0, items).Select(i => $"item {i}"),
        Enumerable.Range(0, items).Select(i => model == ItemModel.Rasch ? 1.3 : 0.8 + 1.4 * ((i * 7 + 3) % items) / (items - 1)),
        Enumerable.Range(0, items).Select(i => -2 + 4.0 * i / (items - 1)));

    /// <summary>Works on a number of sets, several at once.</summary>
    private static T[] Run<T>(int sets, Func<int, T> work)
    {
        var results = new T[sets];
        Parallel.For(0, sets, new ParallelOptions { MaxDegreeOfParallelism = Threads, CancellationToken = Token },
            set => results[set] = work(set));
        return results;
    }
}
