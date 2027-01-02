// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Checks the calculation of scores for long, uneven and extreme tests.</summary>
public sealed class ScoreCalculationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(680)]
    public void TwiceAsManyNodesGiveTheSameMean(int count)
    {
        var bank = CreateBank(count);
        var answers = bank.Simulate(people: 20, seed: 3, cancellationToken: Token);
        for (var person = 0; person < answers.People.Count; person++)
        {
            var likelihood = GetLikelihood(bank, answers, person);

            var (value, error) = AbilityEstimator.GetPosteriorMean(likelihood, bank.Prior, 2, Token);
            var (finer, finerError) = AbilityEstimator.GetPosteriorMean(likelihood, bank.Prior, 4, Token);

            Assert.Equal(finer, value, 1e-6);
            Assert.Equal(finerError, error, 1e-6);
        }
    }

    [Theory]
    [InlineData(5, 0.3)]
    [InlineData(20, 0.3)]
    [InlineData(100, 1.5)]
    public void AFewSteepItemsGetNodesThatAreCloseEnough(double discrimination, double difficulty)
    {
        // The curve of one steep item turns faster than the standard error alone suggests.
        var bank = ItemBank.FromDifficulty(["steep"], [discrimination], [difficulty]);
        var likelihood = new AbilityLikelihood(1);
        likelihood.Add(bank.Items[0], answer: true);

        var (value, error) = AbilityEstimator.GetPosteriorMean(likelihood, bank.Prior, 2, Token);
        var (finer, finerError) = AbilityEstimator.GetPosteriorMean(likelihood, bank.Prior, 8, Token);

        Assert.Equal(finer, value, 1e-13);
        Assert.Equal(finerError, error, 1e-13);
    }

    [Fact]
    public void TooFewNodesGiveAnotherMean()
    {
        // The test above can fail, because nodes that are four errors apart miss the posterior.
        var bank = CreateBank(680);
        var likelihood = GetLikelihood(bank, bank.Simulate(people: 1, seed: 3, cancellationToken: Token), 0);
        var mean = AbilityEstimator.GetPosteriorMean(likelihood, bank.Prior, 2, Token).Value;
        var (total, first) = (0.0, 0.0);
        for (var ability = -6.0; ability <= 6; ability += 0.2)
        {
            var density = Math.Exp(likelihood.GetLogLikelihood(ability) - likelihood.GetLogLikelihood(mean)
                - ability * ability / 2);
            total += density;
            first += density * ability;
        }

        Assert.True(Math.Abs(first / total - mean) > 1e-3);
    }

    [Fact]
    public void EachScoreIsTheHighestPointOnAFineGrid()
    {
        var random = new Philox(20261230);
        for (var trial = 0; trial < 60; trial++)
        {
            var count = 1 + (int)(8 * random.NextDouble());
            double[] discrimination = [.. Enumerable.Range(0, count).Select(_ => Math.Exp(-1.5 + 3 * random.NextDouble()))];
            double[] difficulty = [.. Enumerable.Range(0, count).Select(_ => -6 + 12 * random.NextDouble())];
            int[] answers = [.. Enumerable.Range(0, count).Select(_ => random.NextDouble() < 0.5 ? 1 : 0)];
            string[] names = [.. Enumerable.Range(0, count).Select(i => $"item {i}")];
            var curves = 1 + (int)(3 * random.NextDouble());
            double[] weights = [.. Enumerable.Range(0, curves).Select(_ => 0.1 + random.NextDouble())];
            double[] means = [.. Enumerable.Range(0, curves).Select(_ => -3 + 6 * random.NextDouble())];
            double[] deviations = [.. Enumerable.Range(0, curves).Select(_ => 0.2 + random.NextDouble())];
            var bank = ItemBank.FromDifficulty(names, discrimination, difficulty)
                .WithPrior(AbilityPrior.Mixture(weights, means, deviations));

            CheckHighest(ScoreMethod.PosteriorMode, ability => GetLogLikelihood(ability) + GetLogPrior(ability));
            CheckHighest(ScoreMethod.WeightedLikelihood,
                ability => GetLogLikelihood(ability) + Math.Log(bank.Information(ability)) / 2);
            if (answers.Distinct().Count() == 2)
            {
                CheckHighest(ScoreMethod.MaximumLikelihood, GetLogLikelihood);
            }

            void CheckHighest(ScoreMethod method, Func<double, double> function)
            {
                var score = bank.ScorePerson(names, answers, method).Value;
                var height = function(score);
                for (var step = -2_000; step <= 2_000; step++)
                {
                    var other = function(step / 50.0);
                    Assert.True(other <= height + 1e-9, $"In trial {trial}, {method} chose {score}, but {step / 50.0} is higher.");
                }
            }

            double GetLogLikelihood(double ability) => bank.Items
                .Select((item, i) => Math.Log(1 / (1 + Math.Exp((1 - 2 * answers[i]) * item.Discrimination
                    * (ability - item.Difficulty)))))
                .Sum();

            double GetLogPrior(double ability) => Math.Log(weights
                .Select((weight, i) => weight / deviations[i]
                    * Math.Exp(-0.5 * Math.Pow((ability - means[i]) / deviations[i], 2)))
                .Sum());
        }
    }

    [Fact]
    public void TheModeIsTheHighestOfTwoPeaksThatAreCloseTogether()
    {
        // The lower peak is at 1.13. Between it and the higher one, the posterior dips and rises within one step.
        string[] names = ["a", "b"];
        var bank = ItemBank.FromDifficulty(names, [0.01, 0.01], [0, 0])
            .WithPrior(AbilityPrior.Mixture([1, 4.41], [0, 2.5], [1, 2]));

        var score = bank.ScorePerson(names, [1, 0], ScoreMethod.PosteriorMode);

        Assert.Equal(1.95574, score.Value, 1e-4);
    }

    [Theory]
    [InlineData(new[] { 1.5208357737962324, 1.7910539534832601, 1.5563095666264695 },
        new[] { -2.07251611844288, 1.398387667210022, -1.2667255074562158 },
        new[] { 0.3276177710621604, 0.21270175868234517, 0.2582642007429662 })]
    [InlineData(new[] { 0.0, 0 }, new[] { -5.0, 4 }, new[] { 0.3, 0.2 })]
    [InlineData(new[] { 0.0, 0 }, new[] { -4.0, 5 }, new[] { 0.21, 0.37 })]
    public void AModeAtTheEndOfAStepIsFound(double[] logWeights, double[] means, double[] deviations)
    {
        ArgumentNullException.ThrowIfNull(means);

        // Without answers the walk starts at the peak of each curve. The slope one step away then equals its bound exactly.
        var bank = CreateBank(1).WithPrior(AbilityPrior.Mixture(logWeights.Select(Math.Exp), means, deviations));
        var highest = Enumerable.Range(0, means.Length).MaxBy(i => logWeights[i] - Math.Log(deviations[i]));

        var score = bank.ScorePerson([], [], ScoreMethod.PosteriorMode);

        Assert.Equal(means[highest], score.Value, 1e-9);
    }

    [Theory]
    [InlineData(new[] { 50.0, 50, 50, 50 }, new[] { -3.0, -2, 2, 4 })]
    [InlineData(new[] { 0.7, 0.7, 0.7, 0.7 }, new[] { -300.0, -200, 200, 400 })]
    [InlineData(new[] { 1.3, 1.3, 1.3, 1.3 }, new[] { -1.0, 0.5, 0.6, 2 })]
    public void TheSameTotalOnItemsOfEqualSlopeGivesTheSameLikeliestScore(double[] discrimination, double[] difficulty)
    {
        // At the highest point the chances of a yes add up to the number of yes answers, whichever items those were.
        string[] names = ["a", "b", "c", "d"];
        var bank = ItemBank.FromDifficulty(names, discrimination, difficulty);
        for (var total = 1; total < names.Length; total++)
        {
            var scores = Enumerable.Range(0, 16).Where(pattern => int.PopCount(pattern) == total)
                .Select(pattern => bank.ScorePerson(names, [.. names.Select((_, i) => pattern >> i & 1)],
                    ScoreMethod.MaximumLikelihood))
                .ToList();

            Assert.All(scores, score => Assert.Equal(scores[0].Value, score.Value, 1e-9));
            Assert.All(scores, score => Assert.Equal(1, score.StandardError / scores[0].StandardError, 1e-6));
        }
    }

    [Fact]
    public void SteepItemsFarApartHaveAKnownLikeliestScore()
    {
        // Two yes answers of four put the score between the second and the third item. Those two decide it, and they are
        // equally far from 0. The information is 2 · 50² · e^−100.
        string[] names = ["a", "b", "c", "d"];
        var bank = ItemBank.FromDifficulty(names, [50, 50, 50, 50], [-3, -2, 2, 4]);

        var score = bank.ScorePerson(names, [0, 0, 1, 1], ScoreMethod.MaximumLikelihood);

        Assert.Equal(0, score.Value, 1e-11);
        Assert.Equal((100 - Math.Log(5_000)) / 2, Math.Log(score.StandardError), 1e-9);
    }

    [Theory]
    [InlineData(ScoreMethod.PosteriorMean)]
    [InlineData(ScoreMethod.PosteriorMode)]
    public void AnswersCanOutweighAVerySmallWeight(ScoreMethod method)
    {
        // The second weight is e^−921 of the first, and the answer is e^−1,000 as likely under the first curve.
        var bank = ItemBank.FromDifficulty(["a"], [100], [0])
            .WithPrior(AbilityPrior.Mixture([1e200, 1e-200], [-10, 1], [0.01, 0.01]));

        var score = bank.ScorePerson(["a"], [1], method);

        Assert.Equal(1, score.Value, 1e-6);
        Assert.Equal(0.01, score.StandardError, 1e-6);
    }

    [Fact]
    public void ALikelihoodThatIsFlatBetweenDistantItemsStillHasOneHighestPoint()
    {
        // The slopes e^−(θ + 900) and 2e^−2(1,000 − θ) are equal at the highest point. Both are too small for a double.
        string[] names = ["low", "high"];
        var bank = ItemBank.FromDifficulty(names, [1, 2], [-900, 1_000]);
        var expected = (1_100 - Math.Log(2)) / 3;

        var score = bank.ScorePerson(names, [1, 0], ScoreMethod.MaximumLikelihood);

        // The information is e^−(θ + 900) + 4e^−2(1,000 − θ), which is three times its first part.
        Assert.Equal(expected, score.Value, 1e-9);
        Assert.Equal((expected + 900 - Math.Log(3)) / 2, Math.Log(score.StandardError), 1e-9);
    }

    [Fact]
    public void AnErrorThatIsTooLargeForADoubleIsInfinite()
    {
        string[] names = ["low", "high"];
        var bank = ItemBank.FromDifficulty(names, [10, 10], [-900, 1_000]);

        var score = bank.ScorePerson(names, [1, 0], ScoreMethod.MaximumLikelihood);

        Assert.Equal(50, score.Value, 1e-9);
        Assert.Equal(double.PositiveInfinity, score.StandardError);
        Assert.Equal((double.NegativeInfinity, double.PositiveInfinity), score.GetInterval(0.95));
    }

    [Theory]
    [InlineData(0.001, 0.01)]
    [InlineData(0.001, 10)]
    [InlineData(100, 0.01)]
    [InlineData(100, 10)]
    public void TheLimitsOfTheValuesGiveFiniteScores(double discrimination, double deviation)
    {
        string[] names = ["low", "middle", "high"];
        var bank = ItemBank.FromDifficulty(names, [discrimination, discrimination, discrimination], [-1_000, 0, 1_000])
            .WithPrior(AbilityPrior.Mixture([1, 1], [-1_000, 1_000], [deviation, deviation]));

        foreach (int[] answers in (int[][])[[0, 0, 0], [1, 0, 0], [0, 1, 0], [0, 0, 1], [1, 1, 1]])
        {
            foreach (var method in Enum.GetValues<ScoreMethod>())
            {
                if (method != ScoreMethod.MaximumLikelihood || answers.Distinct().Count() == 2)
                {
                    var score = bank.ScorePerson(names, answers, method);

                    Assert.True(double.IsFinite(score.Value));
                    Assert.True(score.StandardError > 0);
                }
            }
        }
    }

    [Fact]
    public void AnswersToEqualItemsHaveAKnownScore()
    {
        // With equal items the most likely chance of a yes is the share of yes answers. For three yes answers of three, the
        // weighted likelihood is highest where the chance is (3 + ½) / (3 + 1).
        string[] names = ["a", "b", "c"];
        var bank = ItemBank.FromDifficulty(names, [2, 2, 2], [0.5, 0.5, 0.5]);

        Assert.Equal(0.5 + Math.Log(2) / 2, bank.ScorePerson(names, [1, 0, 1], ScoreMethod.MaximumLikelihood).Value, 1e-11);
        Assert.Equal(0.5 + Math.Log(7) / 2, bank.ScorePerson(names, [1, 1, 1], ScoreMethod.WeightedLikelihood).Value, 1e-11);
    }

    [Fact]
    public void APersonWithoutAnswersGetsThePrior()
    {
        var bank = CreateBank(5).WithPrior(AbilityPrior.Mixture([1, 3], [-1, 1], [0.5, 0.5]));

        var mean = bank.ScorePerson([], []);
        var mode = bank.ScorePerson([], [], ScoreMethod.PosteriorMode);
        var normal = bank.WithPrior(AbilityPrior.Normal(0.3, 0.7)).ScorePerson([], [], ScoreMethod.PosteriorMode);

        Assert.Equal(0, mean.AnswerCount);
        Assert.Equal(0.5, mean.Value, 1e-15);
        Assert.Equal(1, mean.StandardError, 1e-15); // The variance is 0.25 within the curves and 0.75 between them.
        Assert.InRange(mode.Value, 0.99, 1);
        Assert.Equal((0.3, 0.7), (normal.Value, Math.Round(normal.StandardError, 15)));
        foreach (var method in (ScoreMethod[])[ScoreMethod.WeightedLikelihood, ScoreMethod.MaximumLikelihood])
        {
            var score = bank.ScorePerson([], [], method);

            Assert.False(score.HasValue);
            Assert.Equal((double.NaN, double.NaN), score.GetInterval(0.95));
            Assert.Equal("no finite score", score.ToString());
        }
    }

    [Fact]
    public void AFlatPosteriorHasAnInfiniteErrorAtItsMode()
    {
        // Two equal curves whose means are two standard deviations apart merge into one that is flat at the top.
        var bank = CreateBank(1).WithPrior(AbilityPrior.Mixture([1, 1], [-1, 1], [1, 1]));

        var score = bank.ScorePerson([], [], ScoreMethod.PosteriorMode);

        Assert.Equal(0, score.Value, 1e-4);
        Assert.True(score.StandardError > 1e3);
    }

    [Fact]
    public void ACanceledTokenStopsTheScoring()
    {
        var bank = CreateBank(5);
        var answers = bank.Simulate(people: 3, seed: 1, cancellationToken: Token);

        Assert.Throws<OperationCanceledException>(
            () => bank.Score(answers, cancellationToken: new CancellationToken(canceled: true)));
    }

    [Theory]
    [InlineData(ScoreMethod.PosteriorMean)]
    [InlineData(ScoreMethod.PosteriorMode)]
    [InlineData(ScoreMethod.WeightedLikelihood)]
    [InlineData(ScoreMethod.MaximumLikelihood)]
    public void CancelingDuringTheScoringStopsIt(ScoreMethod method)
    {
        var bank = CreateBank(4);
        var answers = bank.Simulate(people: 4, seed: 1, cancellationToken: Token);
        using var source = new CancellationTokenSource();
        var started = new List<int>();

        var thrown = Assert.Throws<OperationCanceledException>(() => bank.ScoreWith(person =>
        {
            started.Add(person);
            if (person == 1)
            {
                source.Cancel();
            }
        }, answers, method, source.Token));

        Assert.Equal(source.Token, thrown.CancellationToken);
        Assert.Equal([0, 1], started);
    }

    [Theory]
    [InlineData(ScoreMethod.PosteriorMean)]
    [InlineData(ScoreMethod.PosteriorMode)]
    [InlineData(ScoreMethod.WeightedLikelihood)]
    public void CancelingDuringTheLastPersonStopsTheScoring(ScoreMethod method)
    {
        // No check between people is left, so the calculation for this person has to stop. Maximum likelihood has no check there.
        // A single normal curve has its mode without a search, so the prior is a mixture.
        var bank = CreateBank(4).WithPrior(AbilityPrior.Mixture([1, 1], [-1, 1], [0.5, 0.5]));
        var answers = bank.Simulate(people: 1, seed: 1, cancellationToken: Token);
        using var source = new CancellationTokenSource();

        var thrown = Assert.Throws<OperationCanceledException>(
            () => bank.ScoreWith(_ => source.Cancel(), answers, method, source.Token));

        Assert.Equal(source.Token, thrown.CancellationToken);
    }

    private static ItemBank CreateBank(int count) => ItemBank.FromDifficulty(
        Enumerable.Range(0, count).Select(i => $"item {i}"),
        Enumerable.Range(0, count).Select(i => 0.8 + i % 9 / 5.0),
        Enumerable.Range(0, count).Select(i => -2.5 + 5.0 * i / Math.Max(count - 1, 1)));

    private static AbilityLikelihood GetLikelihood(ItemBank bank, ItemResponses responses, int person)
    {
        var likelihood = new AbilityLikelihood(bank.Items.Count);
        var (items, answers) = responses.GetAnswers(person);
        for (var i = 0; i < items.Length; i++)
        {
            likelihood.Add(bank.Items[items.Span[i]], answers.Span[i]);
        }

        return likelihood;
    }
}
