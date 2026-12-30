// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class SimulationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const int People = 20_000;

    // The test of 15 items in ReferenceValues.
    private static readonly double[] s_discrimination =
        [0.8, 1.1, 1.4, 0.9, 1.7, 1.2, 2.0, 1.0, 1.5, 1.3, 0.7, 1.8, 1.1, 1.6, 1.2];

    private static readonly double[] s_difficulty =
        [-2.0, -1.6, -1.3, -1.0, -0.7, -0.4, -0.2, 0.0, 0.2, 0.5, 0.7, 1.0, 1.3, 1.7, 2.2];

    private static readonly ItemBank s_bank = ItemBank.FromDifficulty(
        s_difficulty.Select((_, i) => $"item {i}"), s_discrimination, s_difficulty);

    [Fact]
    public void OneThreadAndFourGiveTheSameAnswers()
    {
        var bank = s_bank.WithPrior(AbilityPrior.Mixture([1, 2], [-1, 0.5], [0.5, 1]));

        var one = bank.Simulate(500, seed: 11, cancellationToken: Token);
        var four = bank.Simulate(500, seed: 11, maxDegreeOfParallelism: 4, cancellationToken: Token);

        Assert.Equal(one.People, four.People);
        Assert.Equal(one.TrueAbilities, four.TrueAbilities);
        Assert.Equal(one.ToDataFrame().Column<int>("answer"), four.ToDataFrame().Column<int>("answer"));
    }

    [Fact]
    public void MorePeopleKeepTheFirstOnes()
    {
        var few = s_bank.Simulate(10, seed: 11, cancellationToken: Token);
        var many = s_bank.Simulate(30, seed: 11, cancellationToken: Token);
        var other = s_bank.Simulate(10, seed: 12, cancellationToken: Token);

        Assert.Equal(["person 1", "person 2", "person 3"], few.People.Take(3));
        Assert.Equal(few.TrueAbilities, many.TrueAbilities!.Take(10));
        Assert.Equal(few.ToDataFrame().Column<int>("answer"), many.ToDataFrame().Column<int>("answer").Take(150));
        Assert.NotEqual(few.TrueAbilities, other.TrueAbilities);
    }

    [Fact]
    public void ThePublishedOrderOfDrawsGivesTheSamePerson()
    {
        var responses = s_bank.Simulate(4, seed: 11, cancellationToken: Token);
        var random = PhiloxStreams.Create(11, RandomStreamOperation.NumericsItemResponses, job: 3);

        var ability = NormalDistribution.Standard.Sample(random);
        int[] answers = [.. s_bank.Items.Select(item => random.NextDouble() < item.Probability(ability) ? 1 : 0)];

        Assert.Equal(ability, responses.TrueAbilities![3]);
        Assert.Equal(answers, responses.ToDataFrame().Column<int>("answer").Skip(45));
    }

    [Fact]
    public void IntervalsHoldTheTrueAbilityOfTheirShareOfThePopulation()
    {
        const double Level = 0.95;
        var responses = s_bank.Simulate(People, seed: 2_026, maxDegreeOfParallelism: 4, cancellationToken: Token);

        var scores = s_bank.Score(responses, cancellationToken: Token);
        var held = 0;
        for (var i = 0; i < People; i++)
        {
            var (lower, upper) = scores[i].GetInterval(Level);
            held += lower <= responses.TrueAbilities![i] && responses.TrueAbilities[i] <= upper ? 1 : 0;
        }

        var error = Math.Sqrt(Level * (1 - Level) / People);
        Assert.Equal(Level, (double)held / People, 4 * error);
    }

    [Fact]
    public void IntervalsMissTheirRateIfTheItemsCannotTellTwoGroupsApart()
    {
        // The posterior has a peak for each group, and a normal curve around its mean misses most of the smaller group.
        var bank = ItemBank.FromDifficulty(["weak"], [0.2], [0])
            .WithPrior(AbilityPrior.Mixture([85, 15], [0, 2], [0.1, 0.1]));
        var responses = bank.Simulate(People, seed: 2_026, maxDegreeOfParallelism: 4, cancellationToken: Token);

        var held = bank.Score(responses, cancellationToken: Token)
            .Zip(responses.TrueAbilities!,
                (score, truth) => score.GetInterval(0.95) is var (low, high) && low <= truth && truth <= high)
            .Count(isHeld => isHeld);

        Assert.Equal(0.86, (double)held / People, 0.01);
    }

    [Fact]
    public void SimulatedPeopleFollowThePriorAndTheItems()
    {
        var prior = AbilityPrior.Mixture([1, 3], [-1.5, 0.5], [0.4, 0.8]);
        var responses = s_bank.WithPrior(prior).Simulate(People, seed: 5, maxDegreeOfParallelism: 4, cancellationToken: Token);
        var abilities = responses.TrueAbilities!;

        var mean = abilities.Average();
        var deviation = Math.Sqrt(abilities.Average(ability => (ability - mean) * (ability - mean)));
        var answers = responses.ToDataFrame().Column<int>("answer").ToArray();
        Assert.Equal(prior.Mean, mean, 4 * prior.StandardDeviation / Math.Sqrt(People));
        Assert.Equal(prior.StandardDeviation, deviation, 0.02);
        for (var item = 0; item < s_bank.Items.Count; item++)
        {
            var expected = abilities.Average(s_bank.Items[item].Probability);
            var share = Enumerable.Range(0, People).Average(person => (double)answers[person * s_bank.Items.Count + item]);

            // The largest standard error of a share is ½ / √people.
            Assert.Equal(expected, share, 4 * 0.5 / Math.Sqrt(People));
        }
    }

    [Fact]
    public void ASimulationChecksItsArguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>("people", () => s_bank.Simulate(0, seed: 1, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("people", () => s_bank.Simulate(int.MaxValue / 10, seed: 1, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism",
            () => s_bank.Simulate(1, seed: 1, maxDegreeOfParallelism: 0, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(
            () => s_bank.Simulate(1, seed: 1, cancellationToken: new CancellationToken(canceled: true)));
    }
}
