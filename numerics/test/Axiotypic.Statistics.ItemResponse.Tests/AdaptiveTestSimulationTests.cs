// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// Counts how often the intervals of adaptive tests hold the true ability, and compares chosen items with random ones. The
/// library's README gives these numbers. If a result here changes, change it there too.
/// </summary>
[Trait("Tier", "Slow")]
public sealed class AdaptiveTestSimulationTests
{
    private const int Threads = 4;
    private const double Level = 0.95;

    private static readonly AdaptiveTestOptions s_twentyItems = new() { MaximumItems = 20 };
    private static readonly AdaptiveTestOptions s_untilAnError = new() { MinimumItems = 5, MaximumItems = 40, StandardError = 0.3 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IntervalsHoldTheTruthForPeopleFromThePopulation(bool stopsAtAnError)
    {
        const int People = 20_000;
        var bank = MakeBank(200);
        var people = bank.Simulate(People, seed: 1, Threads, Token);

        var replay = AdaptiveTest.Replay(bank, people, stopsAtAnError ? s_untilAnError : s_twentyItems, Threads, Token);

        var share = GetShareHeld(replay.Scores, people.TrueAbilities!);
        Report($"{share:P2} held, {replay.MeanLength:F2} items");
        Assert.Equal(Level, share, 4 * Math.Sqrt(Level * (1 - Level) / People));
    }

    [Theory]
    [InlineData(-2, 0.9252)]
    [InlineData(-1, 0.9486)]
    [InlineData(0, 0.9610)]
    [InlineData(1, 0.9557)]
    [InlineData(2, 0.9286)]
    public void TheRateAtOneAbilityDiffersFromTheOneInThePopulation(double ability, double expected)
    {
        const int People = 20_000;
        var bank = MakeBank(200);
        var people = SimulateAt(bank, ability, People, seed: 2);

        var share = GetShareHeld(AdaptiveTest.Replay(bank, people, s_twentyItems, Threads, Token).Scores, people.TrueAbilities!);

        // The seed is fixed, so only rounding on another machine can change the number.
        Report($"{share:P2} held");
        Assert.Equal(expected, share, 0.0005);
        if (Math.Abs(ability) != 1)
        {
            Assert.True(Math.Abs(share - Level) > 4 * Math.Sqrt(Level * (1 - Level) / People));
        }
    }

    [Theory]
    [InlineData(200, 60, 0.888)]
    [InlineData(500, 40, 0.928)]
    [InlineData(2_000, 20, 0.945)]
    public void ItemsFittedToFewPeopleGiveIntervalsThatAreTooShort(int fitted, int sets, double expected)
    {
        var bank = MakeBank(200);
        var shares = new double[sets];
        Parallel.For(0, sets, new ParallelOptions { MaxDegreeOfParallelism = Threads, CancellationToken = Token }, set =>
        {
            var found = Fit(bank, fitted, seed: 1_000 + (ulong)set);
            var people = bank.Simulate(1_000, seed: 5_000 + (ulong)set, cancellationToken: Token);
            var replay = AdaptiveTest.Replay(found, Keep(people, found), s_twentyItems, cancellationToken: Token);
            shares[set] = GetShareHeld(replay.Scores, people.TrueAbilities!);
        });

        var average = shares.Average();
        var error = Math.Sqrt(shares.Sum(share => (share - average) * (share - average)) / (sets - 1) / sets);
        Report($"{average:P2} held, with a standard error of {error:P2}");
        Assert.Equal(expected, average, 0.002);
    }

    [Fact]
    public void ChosenItemsGiveBetterScoresThanRandomOnes()
    {
        const int Items = 680;
        const int People = 2_000;
        const int Length = 25;
        var bank = MakeBank(Items);
        var found = Fit(bank, 1_461, seed: 3, Threads);
        var people = bank.Simulate(People, seed: 4, Threads, Token);
        var given = Keep(people, found);
        var random = new Philox(5);
        var drawn = new AnswerRows();
        for (var person = 0; person < People; person++)
        {
            // Each number is distinct, so the smallest ones belong to a random set of items.
            double[] keys = [.. Enumerable.Range(0, given.Items.Count).Select(_ => random.NextDouble())];
            var limit = keys.Order().ElementAt(Length);
            var (places, answers) = given.GetAnswers(person);
            for (var i = 0; i < places.Length; i++)
            {
                if (keys[places.Span[i]] < limit)
                {
                    drawn.Add(given.People[person], given.Items[places.Span[i]], answers.Span[i] ? 1 : 0);
                }
            }
        }

        var replay = AdaptiveTest.Replay(found, given, new() { MaximumItems = Length }, Threads, Token);

        var randomScores = found.Score(drawn.ToResponses(), cancellationToken: Token);
        Assert.All(randomScores, score => Assert.Equal(Length, score.AnswerCount));
        var chosen = Correlate(replay.Scores, people.TrueAbilities!);
        var other = Correlate(randomScores, people.TrueAbilities!);
        Report($"{chosen:F4} for chosen items and {other:F4} for random ones, {replay.NeverUsed} never used");

        // Fisher's transformation gives a correlation a standard error of about 1 / sqrt(n - 3).
        Assert.True(Math.Atanh(chosen) - Math.Atanh(other) > 4 * Math.Sqrt(2.0 / (People - 3)));
    }

    private static ItemBank MakeBank(int items) => ItemBank.FromDifficulty(
        Enumerable.Range(0, items).Select(i => $"item {i}"),
        Enumerable.Range(0, items).Select(i => 0.8 + 1.4 * ((i * 7 + 3) % items) / (items - 1)),
        Enumerable.Range(0, items).Select(i => -2.5 + 5.0 * i / (items - 1)));

    /// <summary>Gives everyone the same ability, and otherwise draws the answers as <see cref="ItemBank.Simulate"/> does.</summary>
    private static ItemResponses SimulateAt(ItemBank bank, double ability, int people, ulong seed)
    {
        var items = bank.Items.Count;
        var answers = new bool[people * items];
        for (var person = 0; person < people; person++)
        {
            // Simulate draws an ability first. That draw has no use here.
            var random = PhiloxStreams.Create(seed, RandomStreamOperation.NumericsItemResponses, job: person);
            _ = NormalDistribution.Standard.Sample(random);
            for (var item = 0; item < items; item++)
            {
                answers[person * items + item] = random.NextDouble() < bank.Items[item].Probability(ability);
            }
        }

        return ItemResponses.CreateFull([.. Enumerable.Range(1, people).Select(i => $"person {i}")],
            [.. bank.Items.Select(item => item.Name)], answers, [.. Enumerable.Repeat(ability, people)]);
    }

    private static ItemBank Fit(ItemBank bank, int people, ulong seed, int threads = 1) => ItemResponseModel.Fit(
        bank.Simulate(people, seed, cancellationToken: Token), ItemModel.TwoParameter, threads, cancellationToken: Token).GetFitOrThrow().Bank;

    /// <summary>Leaves out the answers to items that the fit set aside.</summary>
    private static ItemResponses Keep(ItemResponses people, ItemBank bank)
    {
        var names = bank.Items.Select(item => item.Name).ToHashSet();
        return new AnswerRows().Add(people, (_, item) => names.Contains(people.Items[item])).ToResponses();
    }

    private static double GetShareHeld(AbilityScores scores, IReadOnlyList<double> abilities) => scores
        .Zip(abilities, (score, truth) => score.GetInterval(Level) is var (low, high) && low <= truth && truth <= high)
        .Count(isHeld => isHeld) / (double)scores.Count;

    private static double Correlate(AbilityScores scores, IReadOnlyList<double> abilities) =>
        Stats.PearsonCorrelation<double>(scores.Select(score => score.Value).ToArray(), abilities.ToArray());

    private static void Report(FormattableString text) =>
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant(text));
}
