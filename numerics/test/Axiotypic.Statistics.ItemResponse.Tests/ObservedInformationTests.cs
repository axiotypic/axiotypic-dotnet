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
            var (information, sums, curveSums, logLikelihood) = GetInformation(data, items, isShared);
            return (logLikelihood, ObservedInformation.GetGradient(sums, curveSums, isShared), information.Matrix.ToArray());
        }
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TheDerivativesForAGroupMatchDifferences(ItemModel model)
    {
        const int Items = 6;
        const double Step = 1e-3;
        const double Mean = 0.8;
        const double Deviation = 0.7;
        var isShared = model == ItemModel.Rasch;
        var responses = new AnswerRows().Add(ItemFitTests.MakeBank(Items).Simulate(300, seed: 8, cancellationToken: Token),
            (person, item) => person % 2 == 0 ? item < 4 : item >= 2).ToResponses();
        int[] groups = [.. Enumerable.Range(0, 300).Select(person => person % 2)];
        var data = FitData.Create(responses, [.. Enumerable.Range(0, Items)], groups, groupCount: 2, TestContext.Current.CancellationToken);
        double[] values = isShared
            ? [.. Enumerable.Range(0, Items).Select(i => 2.0 - 0.5 * i), 1.3, 0, 0]
            : [.. Enumerable.Range(0, 2 * Items).Select(i => i % 2 == 0 ? 0.8 + 0.1 * i : 2.0 - 0.25 * i), 0, 0];

        var (_, gradient, matrix) = Evaluate(values);

        for (var row = 0; row < values.Length; row++)
        {
            Assert.Equal((GetValue((row, 1)) - GetValue((row, -1))) / (2 * Step), gradient[row], 1e-3);
            for (var column = values.Length - 2; column < values.Length; column++)
            {
                var difference = GetValue((row, 1), (column, 1)) - GetValue((row, 1), (column, -1)) -
                    GetValue((row, -1), (column, 1)) + GetValue((row, -1), (column, -1));
                Assert.Equal(-difference / (4 * Step * Step), matrix[row * values.Length + column], 1e-2);
                Assert.Equal(matrix[row * values.Length + column], matrix[column * values.Length + row]);
            }
        }

        double GetValue(params ReadOnlySpan<(int Place, int Sign)> moves)
        {
            double[] moved = [.. values];
            foreach (var (place, sign) in moves)
            {
                moved[place] += sign * Step;
            }

            return Evaluate(moved).LogLikelihood;
        }

        (double LogLikelihood, double[] Gradient, double[] Matrix) Evaluate(double[] at)
        {
            var items = isShared
                ? new ItemValues([.. Enumerable.Repeat(at[Items], Items)], at[..Items])
                : new ItemValues([.. at[..^2].Where((_, i) => i % 2 == 0)], [.. at[..^2].Where((_, i) => i % 2 == 1)]);

            // The logarithm of the density changes by x · z + y · (z² − 1) / √2. That gives another normal curve.
            var precision = 1 - Math.Sqrt(2) * at[^1];
            var curves = new NormalCurves([-0.3, Mean + Deviation * at[^2] / precision],
                [1.1, Deviation / Math.Sqrt(precision)], fixedCurve: 0);
            var (information, sums, curveSums, logLikelihood) = GetInformation(data, items, isShared, curves);
            return (logLikelihood, ObservedInformation.GetGradient(sums, curveSums, isShared), information.Matrix.ToArray());
        }
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TheDerivativesForAShapeMatchDifferences(ItemModel model)
    {
        const int Items = 6;
        const double Step = 1e-3;
        var isShared = model == ItemModel.Rasch;
        var responses = ItemFitTests.MakeBank(Items).Simulate(300, seed: 9, cancellationToken: Token);
        var data = FitData.Create(responses, [.. Enumerable.Range(0, Items)], TestContext.Current.CancellationToken);
        double[] values = isShared
            ? [.. Enumerable.Range(0, Items).Select(i => 2.0 - 0.5 * i), 1.3, -0.9, 1.6]
            : [.. Enumerable.Range(0, 2 * Items).Select(i => i % 2 == 0 ? 0.8 + 0.1 * i : 2.0 - 0.25 * i), -0.9, 1.6];

        var (_, gradient, matrix) = Evaluate(values);

        for (var row = 0; row < values.Length; row++)
        {
            Assert.Equal((GetValue((row, 1)) - GetValue((row, -1))) / (2 * Step), gradient[row], 1e-3);
            for (var column = values.Length - 2; column < values.Length; column++)
            {
                var difference = GetValue((row, 1), (column, 1)) - GetValue((row, 1), (column, -1)) -
                    GetValue((row, -1), (column, 1)) + GetValue((row, -1), (column, -1));
                Assert.Equal(-difference / (4 * Step * Step), matrix[row * values.Length + column], 1e-2);
            }
        }

        double GetValue(params ReadOnlySpan<(int Place, int Sign)> moves)
        {
            double[] moved = [.. values];
            foreach (var (place, sign) in moves)
            {
                moved[place] += sign * Step;
            }

            return Evaluate(moved).LogLikelihood;
        }

        (double LogLikelihood, double[] Gradient, double[] Matrix) Evaluate(double[] at)
        {
            var items = isShared
                ? new ItemValues([.. Enumerable.Repeat(at[Items], Items)], at[..Items])
                : new ItemValues([.. at[..^2].Where((_, i) => i % 2 == 0)], [.. at[..^2].Where((_, i) => i % 2 == 1)]);
            var (information, sums, curveSums, logLikelihood) = GetInformation(data, items, isShared,
                new BentCurve(new BentNormal(at[^2], at[^1])));
            return (logLikelihood, ObservedInformation.GetGradient(sums, curveSums, isShared), information.Matrix.ToArray());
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
        var (information, _, _, _) = GetInformation(data, values, isShared: false);

        var (share, parts, _, _) = information.GetFlattestDirection();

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

    private static (ObservedInformation, ItemSums[], CurveSums[], double) GetInformation(FitData data, ItemValues values,
        bool isShared, AbilityCurves? given = null)
    {
        var curves = given ?? NormalCurves.Create(data);
        var likelihood = new MarginalLikelihood(data, 120, curves.Range, 1);
        var logLikelihood = likelihood.Evaluate(values, curves, Token);
        likelihood.CountAnswers(Token);
        var items = ItemUpdate.AddAll(data, likelihood, values, 1, Token);
        var curveSums = curves.AddAll(data, likelihood);
        return (ObservedInformation.Create(data, likelihood, values, curves, items, curveSums, isShared, 1, Token), items,
            curveSums, logLikelihood);
    }
}
