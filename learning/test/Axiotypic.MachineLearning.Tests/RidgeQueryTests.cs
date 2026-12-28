// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class RidgeQueryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FirstZeroQuerySkipsTheDeferredSolveForDenseCenteredFeatures(bool penalizeIntercept)
    {
        const int width = 63;
        const int rows = 130;
        var random = new Philox(12345);
        var data = new double[rows * width];
        var targets = new double[rows];
        for (var i = 0; i < rows; i += 2)
        {
            targets[i] = random.NextDouble();
            targets[i + 1] = -targets[i];
            for (var j = 0; j < width; j++)
            {
                data[i * width + j] = random.NextDouble();
                data[(i + 1) * width + j] = -data[i * width + j];
            }
        }

        // Opposite row pairs make the intercept exactly zero, independently
        // of every slope. The slopes form one dense connected block.
        CheckFirstZeroQuery(() => Regressors.Ridge(1, penalizeIntercept).Fit(Tensor.Create(data, [rows, width]),
            targets, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FirstZeroQuerySkipsUnrelatedSlopesAfterRefiningTheIntercept(bool penalizeIntercept)
    {
        // The first slope is 2, so the intercept numerator is 6 − 3 × 2.
        // The second column has zero sum and is orthogonal to the first.
        var features = Tensor.Create(new double[] { 1, 0, 2, 0, 0, -1, 0, 1 }, [4, 2]);
        CheckFirstZeroQuery(() => Regressors.Ridge(1, penalizeIntercept).Fit(features, [0, 6, -3, 3],
            cancellationToken: TestContext.Current.CancellationToken));
    }

    // Each count needs a new model. A model keeps the result of a solve, so only its first query can show one.
    private static void CheckFirstZeroQuery(Func<RidgeRegressionModel> fit)
    {
        var result = new double[1];
        var allocated = AllocationCounter.Allocated(
            () =>
            {
                var model = fit();
                Assert.Equal(0, model.Intercept);
                var data = new double[model.FeatureCount];

                // Warm the row buffer with a nonzero prediction. Warming with a zero
                // row would also populate the lazy cache and hide the first solve.
                data[0] = 1;
                Predict(model, data);
                Assert.NotEqual(0, result[0]);
                data[0] = -0.0;
                return (Model: model, Data: data);
            },
            query =>
            {
                Predict(query.Model, query.Data);
                return result;
            });
        Assert.Equal(0, result[0]);
        Assert.Equal(0, allocated);

        void Predict(RidgeRegressionModel model, double[] data) =>
            model.PredictInto(new ReadOnlyTensorSpan<double>(data, [1, data.Length]), result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpposingSlopesFirstMeetOnAnInterpolatedQuery(bool penalizeIntercept)
    {
        var a = Math.ScaleB(1, 100);
        double[] data = [-1, 0, 1, 0, 0, -1, 0, 1, 0, 0, 0, 0];
        double[] targets = [-3 * a, 3 * a, -a, a, 1, 1];
        var model = Regressors.Ridge(4, penalizeIntercept).Fit(Tensor.Create(data, [6, 2]), targets,
            cancellationToken: TestContext.Current.CancellationToken);

        // XᵀX + 4I = 6I. The slopes a and a/3 cancel on the new row.
        // No caller-owned training data may be read during prediction.
        Array.Clear(data);
        Array.Clear(targets);
        var queries = Tensor.Create(new double[] { 0.25, -0.75, 0, 0, -0.25, 0.75 }, [3, 2]);
        var b = penalizeIntercept ? 1.0 / 5 : 1.0 / 3;
        Assert.Equal<double[]>([b, b, b], model.Predict(queries));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdinarySizedTargetsCanCancelOnLargeStridedQueries(bool penalizeIntercept)
    {
        // For slopes 1 and 1/3 the last nonzero pair has equal residuals
        // and no net contribution to either slope equation.
        double[] data = [-1, 0, 1, 0, 0, -1, 0, 1, -1, -3, 1, 3, 0, 0, 0, 0];
        var model = Regressors.Ridge(4, penalizeIntercept).Fit(Tensor.Create(data, [8, 2]),
            [-3, 3, -1, 1, -2, 2, 9, 9], cancellationToken: TestContext.Current.CancellationToken);

        var a = Math.ScaleB(1, 1000);
        double[] queries = [a, -a, double.NaN, -3 * a, 3 * a];
        var output = new double[2];
        model.PredictInto(new ReadOnlyTensorSpan<double>(queries, [2, 2], [1, 3]), output);
        var b = penalizeIntercept ? 1.5 : 2.25;
        Assert.Equal<double[]>([b, b], output);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConcurrentQueriesCanSeparateProportionalColumnsOnTheFirstRetry(bool penalizeIntercept)
    {
        double[] data = [-1, -1, 0, 1, 1, 0, 0, 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 0];
        var token = TestContext.Current.CancellationToken;
        var model = Regressors.Ridge(4, penalizeIntercept).Fit(Tensor.Create(data, [6, 3]), [-2, 2, -1, 1, 4, 4],
            cancellationToken: token);

        // The duplicate columns split a total slope of 1. Each can cancel
        // the independent slope of 1/3 without the other being present.
        var options = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token };
        _ = Parallel.For(0, 32, options, i =>
        {
            var a = Math.ScaleB(1, 100 + i);
            var query = Tensor.Create(new double[] { 2 * a, 0, -3 * a, 0, -2 * a, 3 * a }, [2, 3]);
            var b = penalizeIntercept ? 0.8 : 4.0 / 3;
            Assert.Equal<double[]>([b, b], model.Predict(query));
        });
    }
}
