// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

public sealed class ExactTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ACommonLargeScoreCancelsBeforeDividingByTheNumberOfSubsets()
    {
        // Input zero adds one precisely when it enters before input one, in half of all orders.
        var model = new TestRegressor(4, x => x[1] == 0 ? x[0] : Math.ScaleB(1, 120));
        var reference = Tensor.Create<double>([0, 0, 0, 0], [1, 4]);
        var rows = Tensor.Create<double>([1, 1, 1, 1], [1, 4]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal(0.5, result.Values[0, 0]);
        Assert.Equal<double>([0, 0], result.GetValues(0)[2..]);
    }

    [Fact]
    public void AnUnusedInputHasZeroEffectEvenWhenSubsetMeansDifferByManyOrdersOfMagnitude()
    {
        var model = new TestRegressor(3, x => x[1] == 0 ? 1 : Math.ScaleB(1, x[0] == 0 ? 60 : 120));
        var reference = Tensor.Create<double>([0, 0, 0], [1, 3]);
        var rows = Tensor.Create<double>([1, 1, 1], [1, 3]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal(0, result.Values[0, 2]);
    }

    [Fact]
    public void LargeOpposingChangesKeepTheNetEffect()
    {
        // Both orders start at zero, pass through 1e20 and end at two. Symmetry gives one each.
        var model = new TestRegressor(2, x => x[0] == x[1] ? 2 * x[0] : 1e20);
        var reference = Tensor.Create<double>([0, 0], [1, 2]);
        var rows = Tensor.Create<double>([1, 1], [1, 2]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal<double>([1, 1], result.GetValues(0));
    }

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(double.MaxValue)]
    public void AnAdditiveEffectSurvivesAveragingOverSubsetSizes(double change)
    {
        var model = new TestRegressor(4, x => x[0]);
        var reference = Tensor.Create<double>([0, 0, 0, 0], [1, 4]);
        var rows = Tensor.Create<double>([change, 1, 1, 1], [1, 4]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal<double>([change, 0, 0, 0], result.GetValues(0));
    }

    [Fact]
    public void AProductSharesTheChangeEquallyAmongInputsThatEnterTogether()
    {
        var model = new TestRegressor(3, x => x[0] * x[1] * x[2]);
        var reference = Tensor.Create<double>([0, 0, 0], [1, 3]);
        var rows = Tensor.Create<double>([1, 1, 1], [1, 3]);
        var separate = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal(3, separate.InputCount);
        for (var input = 0; input < 3; input++)
        {
            Assert.Equal(1.0 / 3, separate.Values[0, input], 1e-12);
            Assert.Equal(input, Assert.Single(separate.GetColumns(input).ToArray()));
        }

        int[][] groups = [[1, 0], [2]];
        var together = Shap.Exact(model, reference, rows, groups, cancellationToken: Token);
        groups[0][0] = 2;
        Assert.Equal(2, together.InputCount);
        Assert.Equal([1, 0], together.GetColumns(0).ToArray());
        Assert.Equal([2], together.GetColumns(1).ToArray());
        Assert.Equal(0.5, together.Values[0, 0]);
        Assert.Equal(0.5, together.Values[0, 1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => together.GetColumns(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => together.GetColumns(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachContributionMatchesTheAverageOverAllOrders(bool grouped)
    {
        static double Score(double[] x) => x[0] * x[1] * x[2] + x[3] * x[0] - 2 * x[1] + 7;
        var model = new TestRegressor(4, Score);
        double[][] background = [[-2, 1, 1, 3], [4, 0, 2, -1], [3, 2, -2, 1]];
        double[][] queries = [[0, 3, 1, -2], [1, 1, 2, 4]];
        int[][] groups = grouped ? [[3], [2, 0], [1]] : [[0], [1], [2], [3]];
        var reference = Tensor.Create<double>([.. background.SelectMany(x => x)], [3, 4]);
        var rows = Tensor.Create<double>([.. queries.SelectMany(x => x)], [2, 4]);
        var result = Shap.Exact(model, reference, rows, grouped ? groups : null, cancellationToken: Token);

        Assert.Equal(background.Average(Score), result.BaseValue, 1e-12);
        for (var row = 0; row < queries.Length; row++)
        {
            var expected = AverageOverOrders(Score, background, queries[row], groups);
            var sum = result.BaseValue;
            for (var input = 0; input < groups.Length; input++)
            {
                Assert.Equal(expected[input], result.Values[row, input], 1e-12);
                sum += result.Values[row, input];
            }

            Assert.Equal(Score(queries[row]), result.Predictions[row]);
            Assert.Equal(result.Predictions[row], sum, 1e-12);
        }
    }

    [Fact]
    public void RepeatingWholeRowsPreservesTheReferenceAndSwappingColumnsSwapsContributions()
    {
        var model = new TestRegressor(2, x => x[0] * x[1] + x[0]);
        var swapped = new TestRegressor(2, x => x[1] * x[0] + x[1]);
        var reference = Tensor.Create<double>([0, 0, 2, 2], [2, 2]);
        var repeated = Tensor.Create<double>([0, 0, 0, 0, 2, 2, 2, 2], [4, 2]);
        var rows = Tensor.Create<double>([1, 3], [1, 2]);
        var a = Shap.Exact(model, reference, rows, cancellationToken: Token);
        var b = Shap.Exact(model, repeated, rows, cancellationToken: Token);
        var c = Shap.Exact(swapped, reference, Tensor.Create<double>([3, 1], [1, 2]), cancellationToken: Token);

        // Keeping the two omitted columns together gives (0 + 6) / 2. Independent draws would give 2.
        Assert.Equal(3, a.BaseValue);
        Assert.Equal(-0.5, a.Values[0, 0]);
        Assert.Equal(1.5, a.Values[0, 1]);
        Assert.Equal(a.BaseValue, b.BaseValue);
        Assert.Equal(a.BaseValue, c.BaseValue);
        for (var input = 0; input < 2; input++)
        {
            Assert.Equal(a.Values[0, input], b.Values[0, input]);
            Assert.Equal(a.Values[0, input], c.Values[0, 1 - input]);
        }
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(double.MaxValue)]
    public void AConstantHasZeroContributionsEvenWhenTheSumWouldOverflow(double constant)
    {
        var model = new TestRegressor(2, _ => constant);
        var reference = Tensor.Create<double>([1, 2, 3, 4, 5, 6], [3, 2]);
        var rows = Tensor.Create<double>([-1, -2], [1, 2]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal(constant, result.BaseValue);
        Assert.Equal(constant, result.Predictions[0]);
        Assert.Equal(0, result.Values[0, 0]);
        Assert.Equal(0, result.Values[0, 1]);
    }

    [Fact]
    public void AveragingPreservesSmallTermsAcrossBatchBoundaries()
    {
        var model = new TestRegressor(1, x => x[0]);
        var reference = Tensor.Create<double>([1e20, 3, -1e20], [3, 1]);
        var rows = Tensor.Create<double>([0], [1, 1]);
        var limits = new ShapLimits { MaxBatchRows = 2 };
        var result = Shap.Exact(model, reference, rows, limits: limits, cancellationToken: Token);
        Assert.Equal(1, result.BaseValue);
        Assert.Equal(-1, result.Values[0, 0]);
    }

    [Fact]
    public void OpposingChangesKeepTheDifferenceBetweenTheEndpoints()
    {
        // Both mixed rows have the same score. In either order the total change is 3 - 1,
        // shared equally, even though neither endpoint survives subtraction from 1e20.
        var model = new TestRegressor(2, x => x[0] == x[1] ? 1 + 2 * x[0] : 1e20);
        var reference = Tensor.Create<double>([0, 0], [1, 2]);
        var rows = Tensor.Create<double>([1, 1], [1, 2]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal<double>([1, 1], result.GetValues(0));
    }

    [Fact]
    public void RecoveringTheRoundingErrorCanOverflowEvenWhenTheChangeFits()
    {
        var model = new TestRegressor(1, x => x[0]);
        var reference = Tensor.Create<double>([double.MaxValue], [1, 1]);
        // The change rounds to the even neighbor of -MaxValue. Subtracting the query from
        // that rounded change would overshoot -MaxValue by half a unit in the last place.
        var rows = Tensor.Create<double>([Math.ScaleB(3, 970)], [1, 1]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal(Math.BitIncrement(-double.MaxValue), result.Values[0, 0]);
    }

    [Fact]
    public void TheAverageCanFitEvenIfASingleChangeOverflows()
    {
        var model = new TestRegressor(2, x => x[0] * x[1] == 1 ? double.MaxValue : -double.MaxValue);
        var reference = Tensor.Create<double>([0, 0], [1, 2]);
        var rows = Tensor.Create<double>([1, 1], [1, 2]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Equal(double.MaxValue, result.Values[0, 0]);
        Assert.Equal(double.MaxValue, result.Values[0, 1]);
        Assert.Throws<OverflowException>(() => Shap.Exact(model, reference, rows, [[0, 1]], cancellationToken: Token));
    }

    // For each permutation, start again at each reference row and replace columns one group at a time.
    // This uses no subset masks, cached means or combinatorial weights.
    private static double[] AverageOverOrders(Func<double[], double> score, double[][] background, double[] query,
        int[][] groups)
    {
        var order = Enumerable.Range(0, groups.Length).ToArray();
        var totals = new double[groups.Length];
        var count = 0;
        Visit(0);
        return [.. totals.Select(value => value / count)];

        void Visit(int next)
        {
            if (next == order.Length)
            {
                foreach (var row in background)
                {
                    double[] mixed = [.. row];
                    var previous = score(mixed);
                    foreach (var input in order)
                    {
                        foreach (var column in groups[input])
                        {
                            mixed[column] = query[column];
                        }

                        var current = score(mixed);
                        totals[input] += current - previous;
                        previous = current;
                    }

                    count++;
                }

                return;
            }

            for (var i = next; i < order.Length; i++)
            {
                (order[next], order[i]) = (order[i], order[next]);
                Visit(next + 1);
                (order[next], order[i]) = (order[i], order[next]);
            }
        }
    }
}
