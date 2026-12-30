// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

public sealed class ObservedInformationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TheDerivativesMatchDifferences(ItemModel model)
    {
        const int Items = 8;
        const double Step = 1e-4;
        var isShared = model == ItemModel.Rasch;

        // People who answered every item, and people who answered half of them, take different paths through the code.
        var responses = new AnswerRows().Add(ItemFitTests.MakeBank(Items).Simulate(300, seed: 8, cancellationToken: Token),
            (person, item) => person % 2 == 0 || (person + item) % 4 < 2).ToResponses();
        var data = FitData.Create(responses, [.. Enumerable.Range(0, Items)], TestContext.Current.CancellationToken);

        // These are not the values that fit best, so the first derivatives are not zero.
        double[] values = isShared
            ? [.. Enumerable.Range(0, Items).Select(i => 2.0 - 0.5 * i), 1.3]
            : [.. Enumerable.Range(0, 2 * Items).Select(i => i % 2 == 0 ? 0.8 + 0.1 * i : 2.0 - 0.25 * i)];

        var (_, gradient, matrix) = Evaluate(values);
        for (var column = 0; column < values.Length; column++)
        {
            var above = Evaluate(Move(column, Step));
            var below = Evaluate(Move(column, -Step));
            Assert.Equal((above.LogLikelihood - below.LogLikelihood) / (2 * Step), gradient[column], 1e-5);
            for (var row = 0; row < values.Length; row++)
            {
                Assert.Equal((below.Gradient[row] - above.Gradient[row]) / (2 * Step),
                    matrix[row * values.Length + column], 1e-4);
            }
        }

        double[] Move(int place, double change)
        {
            double[] moved = [.. values];
            moved[place] += change;
            return moved;
        }

        (double LogLikelihood, double[] Gradient, double[] Matrix) Evaluate(double[] at)
        {
            var items = isShared
                ? new ItemValues([.. Enumerable.Repeat(at[^1], Items)], at[..Items])
                : new ItemValues([.. at.Where((_, i) => i % 2 == 0)], [.. at.Where((_, i) => i % 2 == 1)]);
            var (information, sums, logLikelihood) = GetInformation(data, items, isShared);
            return (logLikelihood, ObservedInformation.GetGradient(sums, isShared), information.Matrix.ToArray());
        }
    }

    [Theory]
    [InlineData(1.0, 0.0)]
    [InlineData(1.0, 0.7)]
    [InlineData(3.0, -0.4)]
    public void TheShareOfAFlatItemIsZeroAtEveryDifficulty(double slope, double difficulty)
    {
        // People who answer one item and nothing else settle the share of yes answers, and so one value of two. At a difficulty
        // of 0 the second derivative for the slope is itself zero, and a measure relative to that would miss the item.
        const int Items = 6;
        const int Others = 2_000;
        var bank = ItemFitTests.MakeBank(Items);
        var expected = GetShare(slope, difficulty);
        var rows = new AnswerRows().Add(bank.Simulate(500, seed: 9, cancellationToken: Token));
        for (var person = 0; person < Others; person++)
        {
            rows.Add($"other {person}", "alone", person < expected * Others ? 1 : 0);
        }

        var data = FitData.Create(rows.ToResponses(), [.. Enumerable.Range(0, Items + 1)], TestContext.Current.CancellationToken);
        var values = new ItemValues([.. bank.Items.Select(item => item.Discrimination), slope],
            [.. bank.Items.Select(item => item.Intercept), -slope * difficulty]);
        var (information, _, _) = GetInformation(data, values, isShared: false);

        var (share, parts) = information.GetFlattestDirection();

        // The count of yes answers is a whole number, so the values miss the best ones by a little.
        Assert.InRange(share, -1e-3, 1e-3);
        Assert.Equal(1, parts[^1], 1e-3);
        Assert.Equal(1, parts.Sum(), 1e-12);

        static double GetShare(double slope, double difficulty)
        {
            var sum = 0.0;
            for (var place = -900; place <= 900; place++)
            {
                var ability = place / 100.0;
                sum += Math.Exp(-ability * ability / 2) / (1 + Math.Exp(-slope * (ability - difficulty)));
            }

            return sum / 100 / Math.Sqrt(2 * Math.PI);
        }
    }

    private static (ObservedInformation, ItemSums[], double) GetInformation(FitData data, ItemValues values, bool isShared)
    {
        var likelihood = new MarginalLikelihood(data, 120, 1);
        var logLikelihood = likelihood.Evaluate(values, Token);
        likelihood.CountAnswers(Token);
        var sums = ItemUpdate.AddAll(data, likelihood, values, 1, Token);
        return (ObservedInformation.Create(data, likelihood, values, sums, isShared, 1, Token), sums, logLikelihood);
    }
}
