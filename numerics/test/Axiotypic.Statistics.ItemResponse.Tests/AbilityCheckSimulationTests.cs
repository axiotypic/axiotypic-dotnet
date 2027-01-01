// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Counts the false alarms of the check of ability, and how often it finds two populations.</summary>
[Trait("Tier", "Slow")]
public sealed class AbilityCheckSimulationTests
{
    private const int Threads = 4;
    private const double Level = 0.05;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    public void ANormalCurveIsFlaggedAsOftenAsItShouldBe(ItemModel model, bool hasForms)
    {
        const int Sets = 1_000;
        var bank = MakeBank(hasForms ? 15 : 12, model);

        // Each form has the five items that both share, and five of its own.
        var pValues = Run(Sets, set =>
        {
            var responses = bank.Simulate(hasForms ? 1_000 : 500, seed: 50_000 + (ulong)set, cancellationToken: Token);
            return GetPValues(!hasForms ? responses : new AnswerRows()
                .Add(responses, (person, item) => item % 3 == 0 || item % 3 == 1 + person % 2).ToResponses(), model)[0];
        });

        AssertRightRate(pValues);
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 4)]
    [InlineData(ItemModel.Rasch, 8)]
    [InlineData(ItemModel.TwoParameter, 5)]
    [InlineData(ItemModel.TwoParameter, 8)]
    public void AShortTestGivesTheRightNumberOfFalseAlarmsToo(ItemModel model, int items)
    {
        // The values of the items take up most of the evidence about the shape in a test this short.
        const int Sets = 400;
        var bank = MakeBank(items, model);

        AssertRightRate(Run(Sets,
            set => GetPValues(bank.Simulate(1_000, seed: 51_000 + (ulong)set, cancellationToken: Token), model)[0]));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void EachGroupGivesTheRightNumberOfFalseAlarmsToo(ItemModel model)
    {
        const int Sets = 400;
        var bank = MakeBank(12, model);

        var pValues = Run(Sets, set =>
        {
            var (responses, groups) = GroupedAnswers.Simulate(bank, 52_000 + (ulong)set,
                [("younger", 400, -0.5, 0.8), ("older", 400, 0.7, 1.1)], (group, _, item) => item % 4 != group);
            return GetPValues(responses, model, groups);
        });

        AssertRightRate([.. pValues.Select(group => group[0])]);
        AssertRightRate([.. pValues.Select(group => group[1])]);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TwoPopulationsAreFoundAndMeasured(ItemModel model)
    {
        // Three people in ten come from a population that is 3 standard deviations above the other.
        const int Sets = 200;
        const double Share = 0.3;
        const double Distance = 3;
        var deviation = 1 / Math.Sqrt(1 + Share * (1 - Share) * Distance * Distance);
        var (low, high) = (-Share * Distance * deviation, (1 - Share) * Distance * deviation);
        var bank = MakeBank(20, model)
            .WithPrior(AbilityPrior.Mixture([Share, 1 - Share], [high, low], [deviation, deviation]));

        var checks = Run(Sets, set =>
        {
            var responses = bank.Simulate(500, seed: 53_000 + (ulong)set, cancellationToken: Token);
            return ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow()
                .CheckAbility(responses, cancellationToken: Token)[0];
        });

        // The distance between the true curve and the normal one. The trial that chose the size allowed an average error of 25%.
        var gap = Enumerable.Range(-400, 801).Select(step => step / 100.0).Max(ability => Math.Abs(
            Share * Below((ability - high) / deviation) + (1 - Share) * Below((ability - low) / deviation) - Below(ability)));
        Assert.Equal(0.081, gap, 0.001);
        Assert.InRange(checks.Count(check => check.PValue < Level) / (double)Sets, 0.8, 1);
        Assert.InRange(checks.Count(check => double.IsNaN(check.Gap)), 0, Sets / 20);
        Assert.Equal(gap, checks.Where(check => !double.IsNaN(check.Gap)).Average(check => check.Gap), 0.25 * gap);

        static double Below(double z) => NormalDistribution.Standard.CumulativeProbability(z);
    }

    /// <summary>Gets the p-values alone, which needs no second fit.</summary>
    private static double[] GetPValues(ItemResponses responses, ItemModel model, IReadOnlyDictionary<string, string>? groups = null)
    {
        var fit = ItemResponseModel.FitWith(ItemFitSettings.Default, responses, model, groups, AbilityShape.Normal, 1, Token)
            .GetFitOrThrow();
        return [.. AbilityShapeTest.Run(FittedAnswers.Create(fit, responses, groups, workers: 1, Token), model == ItemModel.Rasch,
            workers: 1, Token).Select(evidence => evidence.PValue)];
    }

    private static void AssertRightRate(double[] pValues)
    {
        Assert.DoesNotContain(double.NaN, pValues);
        Assert.Equal(Level, pValues.Count(value => value < Level) / (double)pValues.Length,
            4 * Math.Sqrt(Level * (1 - Level) / pValues.Length));
    }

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
