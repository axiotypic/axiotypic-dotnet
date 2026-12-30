// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples;

/// <summary>Checks the learning model of the BehaviorModels sample. ReferenceValues/README.md explains the limits.</summary>
public sealed class LearningModelTests
{
    // The first person has a learning rate of 1/2 and the second of 1/4. The sensitivity is 2.
    private static readonly double[] s_point = [0, 0, Math.Log(2), 0, -Math.Log(3)];
    private static readonly double[][] s_tookFirst = [[1, 0], [0, 1], [1, 0], [0, 1], [1, 1]];
    private static readonly double[][] s_reward = [[1, 1], [0, 1], [0, 0], [1, 0], [1, 1]];

    // Worked out by hand. For the first person, the values before each trial are 1/2 and 1/2, 3/4 and 1/2, 3/4 and 1/4,
    // 3/8 and 1/4, and 3/8 and 5/8. The log odds are twice the difference.
    [Theory]
    [InlineData(1, 0, 0)]
    [InlineData(2, 0.5, -0.25)]
    [InlineData(3, 1, 0)]
    [InlineData(4, 0.25, 0.3125)]
    [InlineData(5, -0.5, 0)]
    public void ChangingTheLastChoiceChangesTheDensityByItsLogOdds(int trials, double first, double second)
    {
        double[] logOdds = [first, second];
        for (var person = 0; person < logOdds.Length; person++)
        {
            Assert.Equal(logOdds[person], LogDensity(trials, person, 1) - LogDensity(trials, person, 0), 1e-12);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void TheTruthHasNoPreferredRankAmongThePosteriorDraws()
    {
        const int Datasets = 100, Chains = 4, People = 20, Trials = 12;
        const ulong FirstSeed = 1_432_000;

        // The statistic moves in steps of 0.1. With the right model, each of the five quantities has a chance of less than
        // 0.0002 of a value over this limit.
        const double Limit = 22.15;
        string[] quantities = ["center", "spread", "sensitivity", "rate of the first person", "log likelihood"];
        double[] firstPays = [.. Enumerable.Range(0, Trials).Select(t => t < Trials / 2 ? 0.8 : 0.2)];
        int[][] ranks = [.. Enumerable.Range(0, Datasets).AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(dataset =>
        {
            // Draw every true value from its prior, then play the task with it.
            var seed = FirstSeed + (2 * (ulong)dataset);
            var random = new Philox(seed);
            double Normal() => NormalDistribution.Standard.Sample(random);
            var center = Normal() - 1;
            var spread = Math.Abs(Normal());
            var sensitivity = Math.Exp(1 + (0.5 * Normal()));
            double[] rates = [.. Enumerable.Range(0, People).Select(_ => LearningModel.Chance(center + (spread * Normal())))];
            var data = LearningModel.Play(rates, sensitivity, firstPays, random);
            double[] truth = [center, spread, sensitivity, rates[0], LogLikelihood(data, rates, sensitivity)];

            // Neighboring draws are related, so take one draw from each independent chain.
            var fit = LearningModel.Build(data).Sample(new NutsOptions(seed + 1)
            {
                Chains = Chains,
                Warmup = 150,
                Draws = 25,
                MaxDegreeOfParallelism = 1
            });
            double[] Last(string name, int element = 0) => [.. fit[name].ByChain(element).Select(draws => draws[^1])];
            double[][] lastRates = [.. Enumerable.Range(0, People).Select(person => Last("rate", person))];
            var lastSensitivity = Last("sensitivity");
            double[] lastLogLikelihood = [.. Enumerable.Range(0, Chains).Select(chain =>
                LogLikelihood(data, [.. lastRates.Select(rate => rate[chain])], lastSensitivity[chain]))];

            // One person stands for the group. The 20 share its center and spread, so they are not 20 results.
            double[][] draws = [Last("center"), Last("spread"), lastSensitivity, lastRates[0], lastLogLikelihood];
            return draws.Select((values, i) => values.Count(value => value < truth[i])).ToArray();
        })];

        for (var i = 0; i < quantities.Length; i++)
        {
            int[] counts = [.. Enumerable.Range(0, Chains + 1).Select(rank => ranks.Count(row => row[i] == rank))];
            const double Expected = Datasets / (Chains + 1.0);
            var chiSquared = counts.Sum(count => (count - Expected) * (count - Expected) / Expected);
            var message = $"{quantities[i]}: {string.Join(' ', counts)}, chi-squared {chiSquared:F1}, first seed {FirstSeed}";
            TestContext.Current.TestOutputHelper?.WriteLine(message);
            Assert.True(chiSquared < Limit, message);
        }
    }

    private static double LogDensity(int trials, int person, double lastChoice)
    {
        double[][] tookFirst = [.. s_tookFirst.Take(trials).Select(trial => trial.ToArray())];
        tookFirst[^1][person] = lastChoice;
        return LearningModel.Build(new(tookFirst, s_reward[..trials])).Compile().Evaluate(s_point, new double[s_point.Length]);
    }

    internal static double LogLikelihood(Choices data, double[] rates, double sensitivity) =>
        rates.Select((rate, person) => LogChances(data, person, rate, sensitivity).Sum()).Sum();

    // The logarithm of the chance of each choice that this person made. Plain arithmetic, which shares no code with the model.
    internal static double[] LogChances(Choices data, int person, double rate, double sensitivity)
    {
        var chances = new double[data.Reward.Length];
        var (first, second) = (0.5, 0.5);
        for (var t = 0; t < chances.Length; t++)
        {
            var gap = sensitivity * (first - second);
            var reward = data.Reward[t][person];
            if (data.TookFirst[t][person] == 1)
            {
                chances[t] = -Math.Log(1 + Math.Exp(-gap));
                first = ((1 - rate) * first) + (rate * reward);
            }
            else
            {
                chances[t] = -Math.Log(1 + Math.Exp(gap));
                second = ((1 - rate) * second) + (rate * reward);
            }
        }

        return chances;
    }
}
