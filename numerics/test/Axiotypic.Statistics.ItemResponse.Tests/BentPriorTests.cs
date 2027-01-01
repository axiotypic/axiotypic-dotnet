// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Tests scores that start from a curve with an estimated shape.</summary>
public sealed class BentPriorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ThePriorHasAMeanOfZeroAndADeviationOfOne()
    {
        var prior = AbilityPrior.Bent(new BentNormal(-1.2, 2.5));

        Assert.Equal(0, prior.Mean, 1e-15);
        Assert.Equal(1, prior.StandardDeviation, 1e-15);
        Assert.Equal("a curve with an estimated shape, a mean of 0 and a standard deviation of 1", prior.ToString());
    }

    [Fact]
    public void AShapeWithoutABendGivesTheScoresOfTheNormalCurve()
    {
        var bank = ItemFitTests.MakeBank(8);
        var bent = bank.WithPrior(AbilityPrior.Bent(new BentNormal(0, 0)));
        var responses = bank.Simulate(50, seed: 60, cancellationToken: Token);

        foreach (var method in Enum.GetValues<ScoreMethod>())
        {
            Assert.All(bank.Score(responses, method, Token).Zip(bent.Score(responses, method, Token)), pair =>
            {
                Assert.Equal(pair.First.Value, pair.Second.Value, 1e-9);
                Assert.Equal(pair.First.StandardError, pair.Second.StandardError, 1e-9);
            });
        }
    }

    [Fact]
    public void EachScoreMatchesAFineGrid()
    {
        var random = new Philox(20261231);
        for (var trial = 0; trial < 60; trial++)
        {
            var count = 1 + (int)(8 * random.NextDouble());
            var bank = ItemBank.FromDifficulty(Enumerable.Range(0, count).Select(i => $"item {i}"),
                Enumerable.Range(0, count).Select(_ => Math.Exp(-1.5 + 3 * random.NextDouble())),
                Enumerable.Range(0, count).Select(_ => -4 + 8 * random.NextDouble()));
            var shape = new BentNormal(-10 + 20 * random.NextDouble(), -10 + 16 * random.NextDouble());
            bank = bank.WithPrior(AbilityPrior.Bent(shape));
            string[] names = [.. bank.Items.Select(item => item.Name)];
            int[] answers = [.. names.Select(_ => random.NextDouble() < 0.5 ? 1 : 0)];

            // The curve can have a second hump 12 standard deviations away.
            const double Step = 0.002;
            double[] abilities = [.. Enumerable.Range(-15_000, 30_001).Select(i => i * Step)];
            double[] logs = [.. abilities.Select(GetLogDensity)];
            var highest = logs.Max();
            double[] densities = [.. logs.Select(log => Math.Exp(log - highest))];
            var total = densities.Sum();
            var center = abilities.Zip(densities, (ability, density) => ability * density).Sum() / total;
            var spread = Math.Sqrt(abilities.Zip(densities, (x, density) => (x - center) * (x - center) * density).Sum() / total);

            var mean = bank.ScorePerson(names, answers);
            var mode = bank.ScorePerson(names, answers, ScoreMethod.PosteriorMode);

            Assert.Equal(center, mean.Value, 1e-9);
            Assert.Equal(spread, mean.StandardError, 1e-9);
            Assert.True(GetLogDensity(mode.Value) >= highest - 1e-10, $"In trial {trial}, the mode {mode.Value} is not the highest.");

            const double Width = 1e-4;
            var curvature = (GetLogDensity(mode.Value + Width) - 2 * GetLogDensity(mode.Value) + GetLogDensity(mode.Value - Width)) /
                (Width * Width);
            Assert.Equal(1, mode.StandardError * Math.Sqrt(-curvature), 1e-4);

            double GetLogDensity(double ability) =>
                shape.GetLogDensity(shape.Mean + shape.Deviation * ability) - bank.Items
                    .Select((item, i) => BentNormal.LogCosh(item.Discrimination * (ability - item.Difficulty) / 2) + Math.Log(2) -
                        (answers[i] - 0.5) * item.Discrimination * (ability - item.Difficulty))
                    .Sum();
        }
    }

    [Fact]
    public void APersonWithoutAnswersGetsTheMeanAndTheSpreadOfTheCurve()
    {
        var bank = ItemFitTests.MakeBank(3).WithPrior(AbilityPrior.Bent(new BentNormal(-3, 5)));

        var score = bank.ScorePerson([], []);

        Assert.Equal(0, score.Value, 1e-12);
        Assert.Equal(1, score.StandardError, 1e-12);
    }

    [Fact]
    public void SimulatedPeopleComeFromTheCurve()
    {
        const int People = 20_000;
        var shape = new BentNormal(-1.5, 2.5);
        var bank = ItemFitTests.MakeBank(4).WithPrior(AbilityPrior.Bent(shape));

        var abilities = bank.Simulate(People, seed: 61, cancellationToken: Token).TrueAbilities!;

        // Four standard errors. The mean of tanh has an error of its deviation over the root of the number of people.
        Assert.Equal(0, abilities.Average(), 4 / Math.Sqrt(People));
        Assert.Equal(shape.TanhMean, abilities.Average(ability => Math.Tanh(shape.Mean + shape.Deviation * ability)),
            4 * Math.Sqrt(shape.Information.First / People));
        Assert.Equal(shape.LogCoshMean,
            abilities.Average(ability => BentNormal.LogCosh(shape.Mean + shape.Deviation * ability)),
            4 * Math.Sqrt(shape.Information.Second / People));
    }

    [Fact]
    public void CancelingDuringTheOnlyPersonStopsTheScoring()
    {
        var bank = ItemFitTests.MakeBank(5).WithPrior(AbilityPrior.Bent(new BentNormal(1, 1)));
        var responses = bank.Simulate(1, seed: 62, cancellationToken: Token);

        // Cancel after the check before the only person, so that the calculation has to stop.
        Assert.All([ScoreMethod.PosteriorMean, ScoreMethod.PosteriorMode], method =>
        {
            using var source = new CancellationTokenSource();

            var thrown = Assert.Throws<OperationCanceledException>(
                () => bank.ScoreWith(_ => source.Cancel(), responses, method, source.Token));

            Assert.Equal(source.Token, thrown.CancellationToken);
        });
    }
}
