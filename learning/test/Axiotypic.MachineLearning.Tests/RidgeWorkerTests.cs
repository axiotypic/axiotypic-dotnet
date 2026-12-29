// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

public sealed class RidgeWorkerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1024, 11)]
    [InlineData(1024, 12)]
    [InlineData(700, 31)]
    public void AFitHasTheSameBitsWithAnyNumberOfWorkers(int rows, int columns)
    {
        // The first case has too few products to share, and the other two have an even and an odd number of columns.
        var data = Enumerable.Range(0, rows * columns).Select(i => Math.Sin((double)i * i)).ToArray();
        var targets = Enumerable.Range(0, rows).Select(i => data[i * columns] + Math.Cos((double)i * i)).ToArray();
        var features = Tensor.Create(data, [rows, columns]);
        var plan = Regressors.Ridge(0.75);
        var serial = plan.Fit(features, targets, cancellationToken: Token);
        var expected = serial.Predict(features);
        foreach (var workers in (int[])[2, 3, 8, int.MaxValue])
        {
            var model = plan.Fit(features, targets, new FitOptions { MaxDegreeOfParallelism = workers }, Token);
            Assert.Equal(serial.Intercept, model.Intercept);
            Assert.Equal(serial.Slopes, model.Slopes);
            Assert.Equal(expected, model.Predict(features));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(7)]
    public void EveryProductIsExactWithAnyNumberOfWorkers(int count)
    {
        // Column j holds j + 1 and 1, so two columns have the product (i + 1)(j + 1) + 1.
        using var columns = new ExactColumns(2, count);
        for (var j = 0; j < count; j++)
        {
            columns.Set(j, [j + 1, 1]);
        }

        foreach (var workers in (int[])[1, 2, 8])
        {
            var matrix = RidgeStatistics.Multiply(columns, count, workers, Token);
            Assert.Equal(count, matrix.Length);
            for (var i = 0; i < count; i++)
            {
                Assert.Equal(Enumerable.Range(i, count - i).Select(j => (i + 1.0) * (j + 1) + 1),
                    matrix[i].Select(product => product.GetSum()));
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void CancelingTheProductsGivesTheCallersToken(int workers)
    {
        const int rows = 512;
        const int count = 64;
        using var columns = new ExactColumns(rows, count);
        for (var j = 0; j < count; j++)
        {
            columns.Set(j, Enumerable.Repeat(j + 1.0, rows).ToArray());
        }

        // Repeat until the cancellation arrives, usually while the workers run.
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cancellation.CancelAfter(20);
        var error = Assert.ThrowsAny<OperationCanceledException>(Repeat);
        Assert.Equal(cancellation.Token, error.CancellationToken);

        void Repeat()
        {
            while (!cancellation.IsCancellationRequested)
            {
                _ = RidgeStatistics.Multiply(columns, count, workers, cancellation.Token);
            }

            _ = RidgeStatistics.Multiply(columns, count, workers, cancellation.Token);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void AFailureInAWorkerIsReportedAsItself(int workers)
    {
        // Only two columns exist, so a product with any later one is out of range.
        using var columns = new ExactColumns(1024, 2);
        columns.Set(0, new double[1024]);
        columns.Set(1, new double[1024]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => RidgeStatistics.Multiply(columns, 64, workers, Token));
    }
}
