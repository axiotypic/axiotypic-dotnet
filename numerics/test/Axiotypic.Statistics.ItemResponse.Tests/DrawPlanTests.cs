// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

public sealed class DrawPlanTests
{
    private const int Fewest = 4_096;
    private const int FewestPerCurve = 512;
    private const int PerValue = 32;

    private static readonly NormalCurves s_oneCurve = new([0], [1], fixedCurve: 0);
    private static readonly NormalCurves s_twoCurves = new([0, 0.5], [1, 1], fixedCurve: 0);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(12, 4_096)]
    [InlineData(100, 6_400)]
    public void EveryoneWithTheSameItemsSharesOneBudget(int items, int expected)
    {
        // A two-parameter fit to 100 items has 200 values, and 32 draws for each are more than the fewest draws for an item.
        var draws = Plan([new AnsweredSet(Items(0, items), 0, 1_500)], items, s_oneCurve);

        Assert.Equal([expected], draws);
    }

    [Fact]
    public void PeopleWithTheSameItemsSplitTheDrawsByTheirNumber()
    {
        var draws = Plan([new AnsweredSet(Items(0, 10), 0, 3_000), new AnsweredSet(Items(10, 10), 0, 500),
            new AnsweredSet(Items(10, 10), 1, 1_500)], itemCount: 20, s_twoCurves);

        Assert.Equal([Fewest, Fewest / 4, 3 * Fewest / 4], draws);
    }

    [Fact]
    public void ASmallGroupGetsEnoughDrawsForItsOwnItemsAndItsCurve()
    {
        // The last item belongs to the small group alone. In the other plan, all its items belong to the large group too.
        var large = new AnsweredSet(Items(0, 10), 0, 100_000);

        Assert.Equal([Fewest, Fewest], Plan([large, new AnsweredSet(Items(1, 10), 1, 40)], itemCount: 11, s_twoCurves));
        Assert.Equal([Fewest, FewestPerCurve], Plan([large, new AnsweredSet(Items(1, 9), 1, 40)], itemCount: 10, s_twoCurves));
    }

    [Theory]
    [InlineData(100, 110, 16_384, 1)]
    [InlineData(680, 680, 1, 43_520)]
    public void TheMatricesOfABatchFitInMemory(int asked, int itemCount, int people, int drawsEach)
    {
        // Each person misses other items. Nothing here makes the matrices.
        var parts = Enumerable.Range(0, people).SelectMany(person => DrawPlan.Split(
            new AnsweredSet([.. Items(0, itemCount).Where(item => (item + itemCount - person % itemCount) % itemCount < asked)], 0, 1),
            drawsEach)).ToList();

        var batches = DrawPlan.GetBatches(parts, nodeCount: 121, matrices: 1).ToArray();

        // The matrices of each part have a row and a column for the two values of each item, and 8 bytes for each number.
        Assert.All(batches, batch => Assert.InRange(
            parts[batch].Sum(part => 8L * 2 * part.Set.Items.Length * 2 * part.Set.Items.Length), 1, 300_000_000));
        Assert.Equal(parts, batches.SelectMany(batch => parts[batch]));
        Assert.InRange(batches.Length, 1, parts.Count / 4);
        Assert.Equal(people * drawsEach, parts.Sum(part => part.Count));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TheSharesOfASmallGroupMatchThoseOfEveryPattern(ItemModel model)
    {
        // The first nine items go to 20,000 people, and the last nine of the twelve to 100 others.
        const int Listed = 9;
        const int Large = 20_000;
        var bank = ItemFitTests.MakeBank(12);
        var all = bank.Simulate(Large + 100, seed: 9, cancellationToken: Token);
        var responses = new AnswerRows().Add(all, (person, item) => person < Large ? item < 9 : item >= 3).ToResponses();
        var groups = all.People.Index().ToDictionary(person => person.Item, person => person.Index < Large ? "large" : "small");
        var fit = ItemResponseModel.Fit(responses, model, groups, cancellationToken: Token).GetFitOrThrow();
        var answers = FittedAnswers.Create(fit, responses, groups, workers: 1, Token);
        var isShared = model == ItemModel.Rasch;

        var exact = JointInformation.FindShares(answers, isShared, workers: 1, Token, Listed)!;
        var drawn = JointInformation.FindShares(answers, isShared, workers: 1, Token, Listed - 1)!;
        var exactPairs = JointInformation.CreatePairShares(answers, isShared, workers: 1, Token, Listed)!;
        var drawnPairs = JointInformation.CreatePairShares(answers, isShared, workers: 1, Token, Listed - 1)!;

        Assert.Equal(12, answers.Data.ItemCount);
        Assert.All(exact.Zip(drawn), pair =>
        {
            Assert.Equal(pair.First.Slope, pair.Second.Slope, 0.05);
            Assert.Equal(pair.First.Both, pair.Second.Both, 0.05);
            Assert.Equal(pair.First.Square, pair.Second.Square, 0.05);
        });

        // Nobody answered one of the first three items and one of the last three, so those nine pairs have no share.
        var (one, other) = (Find(exactPairs), Find(drawnPairs));
        Assert.Equal(66 - 9, one.Count(double.IsFinite));
        Assert.All(one.Zip(other).Where(pair => double.IsFinite(pair.First)),
            pair => Assert.Equal(pair.First, pair.Second, 0.05));

        static double[] Find(PairShares shares) =>
            [.. Enumerable.Range(0, 11).SelectMany(first => shares.Find(first, (_, _) => 0, _ => true))];
    }

    private static int[] Items(int first, int count) => [.. Enumerable.Range(first, count)];

    private static int[] Plan(List<AnsweredSet> sets, int itemCount, NormalCurves curves) =>
    [
        .. DrawPlan.Create(sets, new ValueLayout(itemCount, IsShared: false, curves.FreeCount), curves, Fewest, FewestPerCurve, PerValue)
            .Select(share => share.Draws),
    ];
}
