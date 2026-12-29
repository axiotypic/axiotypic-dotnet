// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

public sealed class RequestTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void ASubsetMeanBetweenAdjacentDoublesCanChangeBothContributions(int pairs)
    {
        // Only the second column alone gives a mean above the baseline, by one at 2^53.
        var origin = Math.ScaleB(1, 53);
        var model = new TestRegressor(2, x => origin + 2 * x[0] * x[1]);
        var reference = Tensor.Create<double>([1, 0, 0, 0], [2, 2]);
        var rows = Tensor.Create<double>([0, 1], [1, 2]);
        var limits = new ShapLimits { MaxBatchRows = 1 };
        var result = pairs == 0
            ? Shap.Exact(model, reference, rows, limits: limits, cancellationToken: Token)
            : Shap.Permutation(model, reference, rows, pairs, 42, limits: limits,
                maxDegreeOfParallelism: 2, cancellationToken: Token);
        Assert.Equal(origin, result.BaseValue);
        Assert.Equal(origin, result.Predictions[0]);
        Assert.Equal<double>([-0.5, 0.5], result.GetValues(0));
        if (pairs > 0)
        {
            Assert.Equal<double>([0, 0], result.GetStandardErrors(0));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void OneGroupNeedsOnlyTheScoresAndKeepsTheReferenceRemainder(int pairs)
    {
        var origin = Math.ScaleB(1, 53);
        var model = new TestRegressor(2, x => x[0]);
        var reference = Tensor.Create<double>([origin, 0, origin + 2, 1], [2, 2]);
        var rows = Tensor.Create<double>([origin + 4, 1], [1, 2]);
        int[][] groups = [[1, 0]];
        // Six integers for the partition, two reference scores, a prediction, a value and possibly an error.
        var bytes = 56 + (pairs == 0 ? 0 : 8);
        var result = Run(bytes);
        Assert.Equal(3, result.Values[0, 0]);
        Assert.Equal([2, 1], model.Batches);
        Assert.Throws<NotSupportedException>(() => Run(bytes - 1));
        Assert.Equal([2, 1], model.Batches);

        ShapResult Run(int budget)
        {
            var limits = new ShapLimits { MaxBytes = budget };
            return pairs == 0
                ? Shap.Exact(model, reference, rows, groups, limits, Token)
                : Shap.Permutation(model, reference, rows, pairs, 42, groups, limits, 3, Token);
        }
    }

    [Fact]
    public void LimitsAreInclusiveAndCountTheSharedReferenceAndShortFinalBatches()
    {
        var model = new TestRegressor(2, x => x[0] - x[1]);
        var reference = Tensor.Create<double>([0, 0, 1, 2, 3, 4], [3, 2]);
        var rows = Tensor.Create<double>([1, 2, 3, 7], [2, 2]);
        // 3 reference scores + 2 queries * (1 full score + 2 partial subsets * 3 reference scores).
        // 7 integers for the partition, 12 doubles for batches and output, and 4 compensated totals.
        var limits = new ShapLimits { MaxBatchRows = 2, MaxEvaluations = 17, MaxBytes = 220 };
        var work = Assert.Throws<NotSupportedException>(() =>
            Shap.Exact(model, reference, rows, limits: limits with { MaxEvaluations = 16 }, cancellationToken: Token));
        Assert.Contains("17", work.Message, StringComparison.Ordinal);
        var memory = Assert.Throws<NotSupportedException>(() =>
            Shap.Exact(model, reference, rows, limits: limits with { MaxBytes = 219 }, cancellationToken: Token));
        Assert.Contains("220", memory.Message, StringComparison.Ordinal);
        Assert.Empty(model.Batches);

        var result = Shap.Exact(model, reference, rows, limits: limits, cancellationToken: Token);
        Assert.Equal(17, result.EvaluationCount);
        Assert.Equal(12, result.BatchCount);
        Assert.Equal([2, 1, 2, 1, 2, 1, 1, 2, 1, 2, 1, 1], model.Batches);
        Assert.Equal(-1, result.Predictions[0]);
        Assert.Equal(-4, result.Predictions[1]);
    }

    [Fact]
    public void ExactScoringDoesNotNeedToStoreEverySubset()
    {
        // A table of all 4,096 scores alone would need 32 KiB. Only input 11 changes the prediction.
        const int width = 12;
        var model = new TestRegressor(width, x => x[11]);
        var reference = Tensor.Create(new double[width], [1, width]);
        var rows = Tensor.Create(new double[width], [1, width]);
        rows[0, 11] = 3;
        var result = Shap.Exact(model, reference, rows, limits: new ShapLimits { MaxBytes = 7_000 },
            cancellationToken: Token);
        Assert.Equal(4096, result.EvaluationCount);
        Assert.Equal(3, result.Values[0, 11]);
        Assert.Equal<double>(new double[11], result.GetValues(0)[..11]);
    }

    [Fact]
    public void GroupingCanMakeAWideRequestFeasibleWithoutWrappingTheSubsetCount()
    {
        var model = new TestRegressor(64, x => x[63]);
        var reference = Tensor.Create(new double[64], [1, 64]);
        var rows = Tensor.Create(new double[64], [1, 64]);
        rows[0, 63] = 5;
        var limits = new ShapLimits { MaxEvaluations = long.MaxValue, MaxBytes = long.MaxValue };
        Assert.Throws<NotSupportedException>(() =>
            Shap.Exact(model, reference, rows, limits: limits, cancellationToken: Token));
        Assert.Empty(model.Batches);
        var result = Shap.Exact(model, reference, rows, [[.. Enumerable.Range(0, 64)]], cancellationToken: Token);
        Assert.Equal(5, result.Values[0, 0]);
        Assert.Equal(2, result.EvaluationCount);
    }

    [Fact]
    public void AnEvaluationCountLargerThanALongFailsBeforeScoring()
    {
        var model = new TestRegressor(30, x => x[0]);
        var matrix = Tensor.Create(new double[30], [100_000, 30], [0, 1]);
        var limits = new ShapLimits { MaxEvaluations = long.MaxValue };
        var error = Assert.Throws<NotSupportedException>(() =>
            Shap.Exact(model, matrix, matrix, limits: limits, cancellationToken: Token));
        Assert.Contains("10737418220000200000", error.Message, StringComparison.Ordinal);
        Assert.Empty(model.Batches);
    }

    [Fact]
    public void InvalidShapesFeaturesAndLimitsFailBeforeScoring()
    {
        var model = new TestRegressor(2, x => x[0]);
        var valid = Tensor.Create<double>([1, 2], [1, 2]);
        var invalid = new[]
        {
            Tensor.Create(Array.Empty<double>(), [0, 2]),
            Tensor.Create<double>([1, 2, 3], [1, 3]),
            Tensor.Create<double>([1, 2], [2]),
            Tensor.Create<double>([1, 2], [1, 2, 1]),
            Tensor.Create<double>([1, double.NaN], [1, 2]),
            Tensor.Create<double>([double.PositiveInfinity, 1], [1, 2]),
        };
        foreach (var matrix in invalid)
        {
            Assert.Throws<ArgumentException>("reference", () =>
                Shap.Exact(model, matrix, valid, cancellationToken: Token));
            Assert.Throws<ArgumentException>("rows", () => Shap.Exact(model, valid, matrix, cancellationToken: Token));
        }

        foreach (var limit in new[] { new ShapLimits { MaxBatchRows = 0 }, new ShapLimits { MaxBytes = -1 },
                     new ShapLimits { MaxEvaluations = 0 } })
        {
            Assert.Throws<ArgumentOutOfRangeException>("limits", () =>
                Shap.Exact(model, valid, valid, limits: limit, cancellationToken: Token));
        }

        Assert.Empty(model.Batches);
    }

    [Fact]
    public void GroupsMustPartitionAllColumnsBeforeScoring()
    {
        var model = new TestRegressor(3, x => x[0]);
        var matrix = Tensor.Create<double>([0, 0, 0], [1, 3]);
        int[][][] invalid =
        [
            [], [[0], [1], [2], [0]], [[], [0, 1, 2]], [null!, [1, 2]], [[1], [2]],
            [[0, 1], [1, 2]], [[0, 0, 1, 2]], [[0, 1, -1]], [[0, 1, 3]],
        ];
        foreach (var groups in invalid)
        {
            Assert.Throws<ArgumentException>("groups", () =>
                Shap.Exact(model, matrix, matrix, groups, cancellationToken: Token));
        }

        Assert.Empty(model.Batches);
    }

    [Fact]
    public void CancellationStopsBeforeTheFirstOrNextPredictionCall()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var model = new TestRegressor(1, x =>
        {
            source.Cancel();
            return x[0];
        });
        var matrix = Tensor.Create<double>([0, 0], [2, 1]);
        var limits = new ShapLimits { MaxBatchRows = 1 };
        Assert.Throws<OperationCanceledException>(() =>
            Shap.Exact(model, matrix, matrix, limits: limits, cancellationToken: source.Token));
        Assert.Single(model.Batches);
        Assert.Throws<OperationCanceledException>(() =>
            Shap.Exact(model, matrix, matrix, cancellationToken: source.Token));
        Assert.Single(model.Batches);
    }

    [Fact]
    public void NonfiniteScoresIdentifyTheOriginalRowsEvenInLaterBatches()
    {
        var model = new TestRegressor(2, x => x[0] == 2 && x[1] == 3 ? double.NaN : 0);
        var reference = Tensor.Create<double>([0, 0, 1, 3], [2, 2]);
        var rows = Tensor.Create<double>([1, 2, 2, 4], [2, 2]);
        var bad = Tensor.Create<double>([0, 0, 2, 3], [2, 2]);
        var limits = new ShapLimits { MaxBatchRows = 1 };
        var error = Assert.Throws<ArithmeticException>(() =>
            Shap.Exact(model, reference, rows, limits: limits, cancellationToken: Token));
        Assert.Contains("query row 1, reference row 1, subset 1", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArithmeticException>(() =>
            Shap.Exact(model, bad, rows, limits: limits, cancellationToken: Token));
        Assert.Contains("reference row 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOverflowDetectedByTheFittedModelKeepsTheFailingRow()
    {
        var model = new SquareModel();
        var reference = Tensor.Create<double>([1, 2, double.MaxValue], [3, 1]);
        var rows = Tensor.Create<double>([4], [1, 1]);
        var error = Assert.Throws<OverflowException>(() => Shap.Exact(model, reference, rows, cancellationToken: Token));
        Assert.Contains("reference row 2", error.Message, StringComparison.Ordinal);
        Assert.IsType<OverflowException>(error.InnerException);
    }

    [Fact]
    public void StridedInputsAreReadInLogicalOrderAndResultsOwnTheirValues()
    {
        var model = new TestRegressor(2, x => x[0] - x[1]);
        double[] data = [1, 3, double.NaN, 5, 7];
        var reference = Tensor.Create(data, [2, 2], [1, 3]);
        var rows = Tensor.Create<double>([5, 2, double.NaN, 3, 6], [2, 2], [3, 1]);
        var result = Shap.Exact(model, reference, rows, cancellationToken: Token);

        Assert.Equal(1, reference[0, 0]);
        Assert.Equal(5, rows[0, 0]);
        Array.Clear(data);
        rows[0, 0] = 0;
        Assert.Equal(-4, result.BaseValue);
        Assert.Equal(3, result.Predictions[0]);
        Assert.Equal<double>([3, 4], result.GetValues(0));
        Assert.Equal<double>([1, 0], result.GetValues(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.GetValues(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.GetValues(2));
    }

    [Fact]
    public void TheLayoutOfTheReferenceAndTheBatchSizeDoNotChangeAnExplanation()
    {
        // Three reference rows of two columns: by row, by row with a gap, by column, and one row that repeats.
        var model = new TestRegressor(2, x => (x[0] * x[1]) + x[0]);
        var rows = Tensor.Create<double>([7, 11], [1, 2]);
        var dense = Tensor.Create<double>([1, 2, 3, 4, 5, 6], [3, 2]);
        Tensor<double>[] same = [Tensor.Create<double>([1, 2, 0, 3, 4, 0, 5, 6], [3, 2], [3, 1]),
            Tensor.Create<double>([1, 3, 5, 2, 4, 6], [3, 2], [1, 3])];
        Check(dense, same);
        Check(Tensor.Create<double>([3, 4, 3, 4, 3, 4], [3, 2]), [Tensor.Create<double>([3, 4], [3, 2], [0, 1])]);

        void Check(Tensor<double> expected, Tensor<double>[] layouts)
        {
            var exact = Shap.Exact(model, expected, rows, cancellationToken: Token);
            var sampled = Shap.Permutation(model, expected, rows, 4, 1, cancellationToken: Token);
            foreach (var reference in layouts.Append(expected))
            {
                foreach (var batch in new[] { 1, 2, 3 })
                {
                    var limits = new ShapLimits { MaxBatchRows = batch };
                    Assert.Equal(exact.GetValues(0), Shap.Exact(model, reference, rows, limits: limits,
                        cancellationToken: Token).GetValues(0));
                    Assert.Equal(sampled.GetValues(0), Shap.Permutation(model, reference, rows, 4, 1, limits: limits,
                        cancellationToken: Token).GetValues(0));
                }
            }
        }
    }

    private sealed class SquareModel() : RegressionModel(1)
    {
        protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var row = 0; row < destination.Length; row++)
            {
                destination[row] = features[row, 0] * features[row, 0];
            }
        }
    }
}
