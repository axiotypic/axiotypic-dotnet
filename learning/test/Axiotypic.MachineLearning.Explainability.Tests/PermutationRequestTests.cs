// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Explainability;

public sealed class PermutationRequestTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void WideInputsHaveNoSubsetMaskAndWorkGrowsLinearly()
    {
        var model = new TestRegressor(65, x => x[0] - 3 * x[64]);
        var reference = Tensor.Create(new double[65], [2, 65], [0, 1]);
        var rows = Tensor.Create(new double[65], [1, 65]);
        rows[0, 0] = 1;
        rows[0, 64] = 2;
        foreach (var pairs in new[] { 1, 3 })
        {
            var expected = 2 + 1 + 2 * pairs * 64 * 2;
            model.Batches.Clear();
            var result = Shap.Permutation(model, reference, rows, pairs, 42,
                limits: new ShapLimits { MaxEvaluations = expected }, cancellationToken: Token);
            Assert.Equal(expected, result.EvaluationCount);
            Assert.Equal(expected, model.Batches.Sum());
            Assert.Equal(1, result.Values[0, 0]);
            Assert.Equal(0, result.Values[0, 32]);
            Assert.Equal(-6, result.Values[0, 64]);
        }
    }

    [Fact]
    public void AGroupContainingEveryColumnNeedsOnlyTheReferenceAndQuery()
    {
        var model = new TestRegressor(2, x => x[0] * x[1]);
        var reference = Tensor.Create<double>([1, 2, 3, 4], [2, 2]);
        var rows = Tensor.Create<double>([2, 5], [1, 2]);
        var result = Shap.Permutation(model, reference, rows, int.MaxValue, 0, [[1, 0]],
            new ShapLimits { MaxEvaluations = 3 }, maxDegreeOfParallelism: 8, cancellationToken: Token);
        Assert.Equal(3, result.EvaluationCount);
        Assert.Equal(3, result.Values[0, 0]);
        Assert.Equal(0, result.StandardErrors[0, 0]);
        Assert.Equal([2, 1], model.Batches);
    }

    [Fact]
    public void PairCountsWorkersLimitsAndGroupsFailBeforeScoring()
    {
        var model = new TestRegressor(3, x => x[1]);
        var x = Tensor.Create<double>([1, 2, 3], [1, 3]);
        foreach (var invalid in new[] { -1, 0 })
        {
            Assert.Throws<ArgumentOutOfRangeException>("pairs", () =>
                Shap.Permutation(model, x, x, invalid, 42, cancellationToken: Token));
            Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () =>
                Shap.Permutation(model, x, x, 1, 42, maxDegreeOfParallelism: invalid, cancellationToken: Token));
        }

        Assert.Throws<ArgumentException>("groups", () =>
            Shap.Permutation(model, x, x, 2, 42, [[0, 1], [1]], cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() => Shap.Permutation(model, x, x, 3, 42,
            limits: new ShapLimits { MaxEvaluations = 13 }, cancellationToken: Token));
        var wide = Tensor.Create<double>([1, 2, 3], [100_000, 3], [0, 1]);
        Assert.Throws<NotSupportedException>(() => Shap.Permutation(model, wide, wide, int.MaxValue, 42,
            limits: new ShapLimits { MaxEvaluations = long.MaxValue }, cancellationToken: Token));

        var limits = new ShapLimits { MaxBytes = 450 };
        Assert.Throws<NotSupportedException>(() =>
            Shap.Permutation(model, x, x, 3, 42, limits: limits, maxDegreeOfParallelism: 3, cancellationToken: Token));
        Assert.Empty(model.Batches);
        // Raising the pair count does not retain more arrays when the number of workers stays the same.
        var result = Shap.Permutation(model, x, x, 100, 42, limits: limits, cancellationToken: Token);
        Assert.Equal(402, result.EvaluationCount);
    }

    [Fact]
    public void CancellationDuringTheFirstOrderStopsBeforeTheNextBatch()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var calls = 0;
        var model = new TestRegressor(3, x =>
        {
            if (++calls == 3)
            {
                source.Cancel();
            }

            return x[0];
        });
        var x = Tensor.Create<double>([1, 2, 3], [1, 3]);
        Assert.Throws<OperationCanceledException>(() =>
            Shap.Permutation(model, x, x, 10, 1, cancellationToken: source.Token));
        Assert.Equal(3, calls);
        Assert.Throws<OperationCanceledException>(() =>
            Shap.Permutation(model, x, x, 10, 1, maxDegreeOfParallelism: 2, cancellationToken: source.Token));
        Assert.Equal(3, calls);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void NonfiniteMixedScoresIdentifyTheQueryReferenceAndPair(int workers)
    {
        // The second reference and the query are both finite under this model. Only a mixture can fail.
        var model = new TestRegressor(3, x => x[0] == 0 && x[2] == 1 ? double.NaN : x[1]);
        var reference = Tensor.Create<double>([1, 1, 1, 0, 0, 0], [2, 3]);
        var rows = Tensor.Create<double>([1, 0, 0, 1, 1, 1], [2, 3]);
        var error = Assert.Throws<ArithmeticException>(() => Shap.Permutation(model, reference, rows, 2, 4,
            limits: new ShapLimits { MaxBatchRows = 1 }, maxDegreeOfParallelism: workers, cancellationToken: Token));
        Assert.Contains("query row 1, reference row 1, pair", error.Message, StringComparison.Ordinal);
    }
}
