// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.MachineLearning.Trees;

namespace Axiotypic.MachineLearning.Explainability;

public sealed class PermutationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PairAveragesKeepDifferencesSmallerThanOneUnitInTheLastPlace(bool cancel)
    {
        // Seed 4 puts input zero at an end twice and in the middle once. The end pairs give (a + 1) / 2.
        // The middle pair gives either -a, leaving a mean of 1/3, or a/2, giving a standard error of 1/6.
        var a = Math.ScaleB(1, 53);
        var model = new TestRegressor(3, x => x[0] == 0 ? 0 : (x[1] + x[2]) switch
        {
            0 => a,
            1 => cancel ? -a : a / 2,
            _ => 1,
        });
        var reference = Tensor.Create<double>([0, 0, 0], [1, 3]);
        var rows = Tensor.Create<double>([1, 1, 1], [1, 3]);
        var result = Shap.Permutation(model, reference, rows, 3, 4, maxDegreeOfParallelism: 2, cancellationToken: Token);
        if (cancel)
        {
            Assert.Equal(1.0 / 3, result.Values[0, 0], 1e-12);
        }
        else
        {
            Assert.Equal(1.0 / 6, result.StandardErrors[0, 0], 1e-12);
        }
    }

    [Fact]
    public void ATreeKeepsMissingValuesWhenTheOtherInputEnters()
    {
        var training = Tensor.Create<double>([1, 0, 2, 1, 3, 0, 4, 1, double.NaN, 0, double.NaN, 1], [6, 2]);
        var tree = TreeRegressors.RegressionTree(maxLeaves: 2)
            .Fit(training, [0, 0, 10, 10, 10, 10], cancellationToken: Token);
        var reference = Tensor.Create<double>([1, 1, double.NaN, 0], [2, 2]);
        var rows = Tensor.Create<double>([double.NaN, 0, 1, 1], [2, 2]);
        var result = Shap.Permutation(tree, reference, rows, 2, 42, cancellationToken: Token);
        Assert.Equal(5, result.BaseValue);
        Assert.Equal<double>([5, 0], result.GetValues(0));
        Assert.Equal<double>([-5, 0], result.GetValues(1));
        var rejectsMissing = new TestRegressor(2, x => x[0]);
        Assert.Throws<ArgumentException>("reference", () =>
            Shap.Permutation(rejectsMissing, reference, rows, 2, 42, cancellationToken: Token));
        Assert.Empty(rejectsMissing.Batches);
    }

    [Fact]
    public void OpposingChangesCanHaveAFinitePairMeanEvenIfEachWouldOverflow()
    {
        var model = new TestRegressor(2, x => x[0] == x[1] ? -double.MaxValue : double.MaxValue);
        var reference = Tensor.Create<double>([0, 0], [1, 2]);
        var rows = Tensor.Create<double>([1, 1], [1, 2]);
        var result = Shap.Permutation(model, reference, rows, 2, 42, cancellationToken: Token);
        Assert.Equal<double>([0, 0], result.GetValues(0));
        Assert.Equal<double>([0, 0], result.GetStandardErrors(0));
    }

    [Fact]
    public void OnePairSplitsEveryPairwiseProductEqually()
    {
        var model = new TestRegressor(4, x =>
            7 + 2 * x[0] - 4 * x[2] + 3 * x[0] * x[1] - 5 * x[2] * x[3] + x[1] * x[2]);
        var reference = Tensor.Create<double>([1, 2, -1, 3, 0, 1, 2, 4, -1, 5, 6, 2], [3, 4]);
        var rows = Tensor.Create<double>([3, 2, -1, 1, 5, 1, 2, 3], [2, 4]);
        var exact = Shap.Exact(model, reference, rows, cancellationToken: Token);
        Assert.Null(exact.Seed);
        Assert.Equal(0, exact.PairCount);
        Assert.True(exact.GetStandardErrors(0).IsEmpty);
        foreach (var seed in new ulong[] { 0, 42, ulong.MaxValue })
        {
            var result = Shap.Permutation(model, reference, rows, 1, seed, cancellationToken: Token);
            Assert.Equal(ShapMethod.Permutation, result.Method);
            Assert.Equal(ShapOutput.Prediction, result.Output);
            Assert.Equal(seed, result.Seed);
            Assert.Equal(1, result.PairCount);
            Assert.Equal(exact.BaseValue, result.BaseValue);
            Assert.Equal<double>(exact.Predictions, result.Predictions);
            Assert.True(result.GetStandardErrors(1).IsEmpty);
            Assert.Equal(0, result.StandardErrors.FlattenedLength);
            Assert.Throws<ArgumentOutOfRangeException>("row", () => result.GetStandardErrors(2));
            for (var row = 0; row < 2; row++)
            {
                for (var input = 0; input < 4; input++)
                {
                    Assert.Equal(exact.Values[row, input], result.Values[row, input], 1e-12);
                }
            }
        }
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1e250)]
    [InlineData(1e-250)]
    public void TheThreeReversePairsGiveAThirdWithStandardErrorOneSixth(double scale)
    {
        var model = new TestRegressor(3, x => scale * x[0] * x[1] * x[2]);
        var reference = Tensor.Create<double>([0, 0, 0], [1, 3]);
        var rows = Tensor.Create<double>([1, 1, 1], [1, 3]);
        // Seed 4 gives 210, 102 and 120. The middle input changes each time.
        var one = Shap.Permutation(model, reference, rows, 1, 4, cancellationToken: Token);
        Assert.Equal<double>([scale / 2, 0, scale / 2], one.GetValues(0));
        Assert.Equal(6, one.EvaluationCount);
        Assert.True(one.GetStandardErrors(0).IsEmpty);

        var three = Shap.Permutation(model, reference, rows, 3, 4, maxDegreeOfParallelism: 2, cancellationToken: Token);
        Assert.Equal(3, three.PairCount);
        Assert.Equal(14, three.EvaluationCount);
        Assert.Equal(14, three.BatchCount);
        Assert.Equal(3, three.GetStandardErrors(0).Length);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(1.0 / 3, three.Values[0, i] / scale, 1e-12);
            Assert.Equal(1.0 / 6, three.StandardErrors[0, i] / scale, 1e-12);
        }
    }

    [Fact]
    public void KnownOrdersGiveTheSameGroupsAndErrorsWithOneOrSeveralWorkers()
    {
        // Freeze the orders independently of the implementation. The last two repeat earlier reverse pairs.
        int[][] orders = [[2, 1, 0], [1, 0, 2], [1, 2, 0], [1, 0, 2], [0, 1, 2]];
        int[][] groups = [[2, 0], [3], [1]];
        double[][] background = [[1, 2, 3, 4], [5, -2, 1, 0], [4, 0, 1, 1]];
        double[][] queries = [[0, 1, 3, 5], [6, -3, 4, 2]];
        // Neither matrix is contiguous. The extra elements are outside the tensor.
        var reference = Tensor.Create<double>([1, 5, 4, 2, -2, 0, 3, 1, 1, 4, 0, 1], [3, 4], [1, 3]);
        var rows = Tensor.Create<double>([0, 1, 3, 5, double.NaN, 6, -3, 4, 2], [2, 4], [5, 1]);
        var limits = new ShapLimits { MaxEvaluations = 125, MaxBatchRows = 2 };
        var model = new TestRegressor(4, Score);
        var serial = Shap.Permutation(model, reference, rows, orders.Length, 4, groups, limits, cancellationToken: Token);
        Assert.Equal(125, serial.EvaluationCount);
        Assert.Equal(84, serial.BatchCount);
        Assert.Equal(125, model.Batches.Sum());
        Assert.All(model.Batches, size => Assert.InRange(size, 1, 2));
        var parallel = Shap.Permutation(model, reference, rows, orders.Length, 4, groups, limits, 3, Token);
        Assert.Equal(serial.EvaluationCount, parallel.EvaluationCount);
        Assert.Equal(serial.BatchCount, parallel.BatchCount);
        Assert.Equal<double>(serial.Predictions, parallel.Predictions);
        Assert.Equal(background.Average(Score), parallel.BaseValue, 1e-12);
        Assert.Equal(3, parallel.ReferenceCount);

        for (var row = 0; row < queries.Length; row++)
        {
            Assert.Equal<double>(serial.GetValues(row), parallel.GetValues(row));
            Assert.Equal<double>(serial.GetStandardErrors(row), parallel.GetStandardErrors(row));
            Assert.Equal(Score(queries[row]), parallel.Predictions[row]);
            var changes = orders.Select(order =>
            {
                var forward = Changes(order, queries[row]);
                var reverse = Changes(order.Reverse(), queries[row]);
                return forward.Zip(reverse, (a, b) => (a + b) / 2).ToArray();
            }).ToArray();
            for (var i = 0; i < groups.Length; i++)
            {
                var mean = changes.Average(pair => pair[i]);
                var variance = changes.Sum(pair => Math.Pow(pair[i] - mean, 2)) / (orders.Length - 1);
                Assert.Equal<int>(groups[i], parallel.GetColumns(i));
                Assert.Equal(mean, parallel.Values[row, i], 1e-12);
                Assert.Equal(Math.Sqrt(variance / orders.Length), parallel.StandardErrors[row, i], 1e-12);
            }
        }

        static double Score(double[] x) => 2 + x[0] * x[1] * x[3] + x[2] * x[3] - x[1];

        double[] Changes(IEnumerable<int> order, double[] query)
        {
            var mixed = background.Select(x => x.ToArray()).ToArray();
            var effects = new double[groups.Length];
            foreach (var input in order)
            {
                var before = mixed.Average(Score);
                foreach (var x in mixed)
                {
                    foreach (var column in groups[input])
                    {
                        x[column] = query[column];
                    }
                }

                effects[input] = mixed.Average(Score) - before;
            }

            return effects;
        }
    }

    [Theory]
    [InlineData(ShapOutput.Probability)]
    [InlineData(ShapOutput.LogOdds)]
    public void AClassifierUsesTheSelectedScaleAndLabel(ShapOutput output)
    {
        var x = Tensor.Create<double>([1, 1, 2, 0, 3, 2, 4, 1], [4, 2]);
        var rule = new LabelRule(positiveLabel: 2, negativeLabel: 7, threshold: 0.9);
        var model = Classifiers.Logistic(1, rule).Fit(x, [2, 7, 7, 7], cancellationToken: Token);
        var rows = Tensor.Create<double>([0, 2, 4, 0], [2, 2]);
        var exact = Shap.ExactBinary(model, x, rows, output, cancellationToken: Token);
        var result = Shap.PermutationBinary(model, x, rows, output, 4, 7, maxDegreeOfParallelism: 2,
            cancellationToken: Token);
        Assert.Equal(output, result.Output);
        Assert.Equal(2, result.PositiveLabel);
        Assert.Equal(exact.BaseValue, result.BaseValue);
        Assert.Equal<double>(exact.Predictions, result.Predictions);
        for (var row = 0; row < 2; row++)
        {
            for (var i = 0; i < 2; i++)
            {
                Assert.Equal(exact.Values[row, i], result.Values[row, i], 1e-12);
                Assert.Equal(0, result.StandardErrors[row, i], 1e-12);
            }
        }

        Assert.Throws<ArgumentOutOfRangeException>(nameof(output), () =>
            Shap.PermutationBinary(model, x, rows, ShapOutput.Prediction, 1, 7, cancellationToken: Token));
    }
}
