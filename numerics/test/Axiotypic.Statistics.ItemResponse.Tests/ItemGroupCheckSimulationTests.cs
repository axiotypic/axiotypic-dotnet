// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// Counts the false alarms of the checks of an item in two groups, and how often they find one that is harder for a group.
/// </summary>
[Trait("Tier", "Slow")]
public sealed class ItemGroupCheckSimulationTests
{
    private const int Threads = 4;

    // The time grows with the square of the number of items, so these tests are short.
    private const int Items = 6;
    private const int Faulty = 3;
    private const double Level = 0.05;

    private static readonly string[] s_links = ["item 0", "item 2", "item 5"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    public void ItemsThatWorkInTheSameWayAreFlaggedAsOftenAsTheyShouldBe(ItemModel model, bool hasLinks)
    {
        // The averages of the two groups are one standard deviation apart.
        var checks = Run(hasLinks ? 300 : 1_000, set => Check(model, seed: 90_000 + (ulong)set, people: 1_000, harder: 0, hasLinks));

        Assert.All(checks, check => Assert.Equal(hasLinks ? Items - s_links.Length : Items, check.TestedCount));
        AssertFalseAlarms(checks);
        AssertCentered(checks, check => check.DifficultyDifference, 0);
        AssertCentered(checks, check => check.ChanceDifference, 0);

        // An interval of 1.96 errors on each side holds the truth in 95% of the sets.
        AssertNear(0.95, checks, check => check.Count(item => Math.Abs(item.DifficultyDifference) < 1.96 * item.DifficultyDifferenceError) /
            (double)check.Count);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void PeopleWithDifferentFormsGiveTheRightNumberOfFalseAlarmsToo(ItemModel model)
    {
        // The first group did not get the two hardest items, and the second group did not get the two easiest ones. Six items are
        // left that link the groups. The groups differ in size.
        const int Forms = 10;
        var checks = Run(300, set => Check(model, seed: 100_000 + (ulong)set, people: 600, harder: 0, hasLinks: false,
            secondPeople: 1_500, keep: (group, _, item) => group == 0 ? item < Forms - 2 : item >= 2, items: Forms));

        Assert.All(checks, check => Assert.Equal(Forms - 4, check.TestedCount));
        AssertFalseAlarms(checks);
    }

    [Theory]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    public void AHarderItemIsFoundAndMeasured(ItemModel model, bool hasLinks)
    {
        const double Harder = 0.5;
        const int Sets = 200;
        var checks = Run(Sets, set => Check(model, seed: 110_000 + (ulong)set, people: 1_000, Harder, hasLinks)[$"item {Faulty}"]);

        Assert.InRange(checks.Count(check => check.PValue < Level), 0.8 * Sets, Sets);

        // The library gives everyone together a standard deviation of 1, and here it is the square root of 1 + 1/4.
        AssertNear(Harder / Math.Sqrt(1.25), checks, check => check.DifficultyDifference);
    }

    private static ItemGroupChecks Check(ItemModel model, ulong seed, int people, double harder, bool hasLinks,
        int? secondPeople = null, Func<int, int, int, bool>? keep = null, int items = Items)
    {
        var banks = new[] { 0, harder }.Select(added => ItemBank.FromDifficulty(
            Enumerable.Range(0, items).Select(i => $"item {i}"),
            Enumerable.Range(0, items).Select(i => model == ItemModel.Rasch ? 1.3 : 0.8 + 1.2 * (i * 7 % items) / (items - 1)),
            Enumerable.Range(0, items).Select(i => -1.5 + 3.0 * i / (items - 1) + (i == Faulty ? added : 0))));
        var answers = GroupedAnswers.Simulate([.. banks], seed, [("a", people, -0.5, 1), ("b", secondPeople ?? people, 0.5, 1)],
            keep ?? ((_, _, _) => true));
        return ItemResponseModel.Fit(answers.Responses, model, answers.Groups, cancellationToken: Token).GetFitOrThrow()
            .CheckGroups(answers.Responses, answers.Groups, hasLinks ? s_links : null, cancellationToken: Token);
    }

    private static void AssertFalseAlarms(ItemGroupChecks[] checks)
    {
        // The items of a set share people, so count the share of each set. A single item is a simple count.
        AssertNear(Level, checks, check => check.Count(item => item.PValue < Level) / (double)check.TestedCount);
        foreach (var name in checks[0].Where(item => !double.IsNaN(item.PValue)).Select(item => item.Name))
        {
            Assert.Equal(Level, checks.Count(check => check[name].PValue < Level) / (double)checks.Length,
                4 * Math.Sqrt(Level * (1 - Level) / checks.Length));
        }
    }

    private static void AssertCentered(ItemGroupChecks[] checks, Func<ItemGroupCheck, double> find, double expected)
    {
        foreach (var name in checks[0].Select(item => item.Name))
        {
            AssertNear(expected, checks, check => find(check[name]));
        }
    }

    /// <summary>Requires the average over the sets to be within four of its standard errors of a number.</summary>
    private static void AssertNear<T>(double expected, T[] sets, Func<T, double> find)
    {
        double[] values = [.. sets.Select(find)];
        var average = values.Average();
        var error = Math.Sqrt(values.Sum(value => (value - average) * (value - average)) / (values.Length - 1.0) / values.Length);
        Assert.Equal(expected, average, 4 * error);
    }

    /// <summary>Works on a number of sets, several at once.</summary>
    private static T[] Run<T>(int sets, Func<int, T> work)
    {
        var results = new T[sets];
        Parallel.For(0, sets, new ParallelOptions { MaxDegreeOfParallelism = Threads, CancellationToken = Token },
            set => results[set] = work(set));
        return results;
    }
}
