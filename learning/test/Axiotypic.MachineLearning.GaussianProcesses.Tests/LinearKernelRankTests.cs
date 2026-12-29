// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

public sealed class LinearKernelRankTests
{
    [Theory]
    [InlineData(436, 1, 1, 0.9, 1)]
    [InlineData(512, 1, 1, 0.9, 1)]
    [InlineData(436, 1, 1.005e-155, 0.9 * 1.005e-155, 1.005e-155)]
    [InlineData(512, 1, 1.005e-155, 0.9 * 1.005e-155, 1.005e-155)]
    [InlineData(436, double.Epsilon, 4_000_003.25, 4_000_000.75, 1e-155)]
    [InlineData(512, double.Epsilon, 4_000_003.25, 4_000_000.75, 1e-155)]
    public void SumOfLinearKernelsRejectsProportionalRowsRegardlessOfGrouping(
        int count, double variance, double a, double b, double target)
    {
        var term = Kernels.Linear(variance);
        var left = term;
        var right = term;
        for (var i = 1; i < count; i++)
        {
            left += term;
            right = term + right;
        }

        foreach (var kernel in new[] { left, right, Kernels.Linear(count * variance) })
        {
            CheckProportionalRows(kernel, a, b, target);
        }
    }

    [Fact]
    public void SubnormalVariancePreservesTheRankOfScalarAndIndependentRows()
    {
        const double a = 100_000_000.25;
        const double b = 90_000_000;
        var kernel = Kernels.Linear(double.Epsilon);
        CheckProportionalRows(kernel, a, b, 1e-155);

        var independent = Tensor.Create(new double[] { a, 0, 0, b }, [2, 2]);
        var fit = GaussianProcessRegressors.Exact(kernel, 0).Fit(independent, [1e-155, -1e-155],
            cancellationToken: TestContext.Current.CancellationToken);
        var predictions = fit.Predict(independent);
        Assert.Equal(1, predictions[0] / 1e-155, 1e-14);
        Assert.Equal(-1, predictions[1] / 1e-155, 1e-14);
    }

    private static void CheckProportionalRows(Kernel kernel, double a, double b, double target)
    {
        var estimator = GaussianProcessRegressors.Exact(kernel, noiseVariance: 0);
        var forward = Tensor.Create(new double[] { a, b }, [2, 1]);
        var reverse = Tensor.Create(new double[] { b, a }, [2, 1]);
        var error = Assert.Throws<InvalidOperationException>(() =>
            estimator.Fit(forward, [target, 0], cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("positive definite", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<InvalidOperationException>(() =>
            estimator.Fit(reverse, [0, target], cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("positive definite", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(436, 1, 1)]
    [InlineData(512, 1, 1)]
    [InlineData(16_384, 1, 1)]
    [InlineData(436, 0.3, 1)]
    [InlineData(436, 1, 1.005e-155)]
    public void NoiselessFitRejectsProportionalRowsInEitherOrder(int width, double variance, double scale)
    {
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(variance), noiseVariance: 0);
        foreach (var reversed in new[] { false, true })
        {
            double[] targets = reversed ? [0, scale] : [scale, 0];
            foreach (var stride in new[] { 1, 2 })
            {
                var rows = WideRows(width, stride, reversed, orthogonal: false, scale);
                var error = Assert.Throws<InvalidOperationException>(() =>
                    estimator.Fit(rows, targets, cancellationToken: TestContext.Current.CancellationToken));
                Assert.Contains("positive definite", error.Message, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(436)]
    [InlineData(512)]
    public void NoiselessFitInterpolatesIndependentWideRowsInEitherOrder(int width)
    {
        var estimator = GaussianProcessRegressors.Exact(Kernels.Linear(1), noiseVariance: 0);
        var query = WideRows(width, 1, reversed: false, orthogonal: true);
        foreach (var reversed in new[] { false, true })
        {
            double[] targets = reversed ? [-2, 1] : [1, -2];
            foreach (var stride in new[] { 1, 2 })
            {
                var rows = WideRows(width, stride, reversed, orthogonal: true);
                var model = estimator.Fit(rows, targets, cancellationToken: TestContext.Current.CancellationToken);
                var posterior = model.PredictLatent(query, TestContext.Current.CancellationToken);
                Assert.Equal(1, posterior.Mean[0], 1e-14);
                Assert.Equal(-2, posterior.Mean[1], 1e-14);
                Assert.InRange(posterior.Variance[0], 0, 1e-12);
                Assert.InRange(posterior.Variance[1], 0, 1e-12);
            }
        }
    }

    private static Tensor<double> WideRows(int width, int stride, bool reversed, bool orthogonal, double scale = 1)
    {
        var pitch = width * stride;
        var data = new double[2 * pitch];
        Array.Fill(data, double.NaN);
        var first = reversed ? pitch : 0;
        var second = reversed ? 0 : pitch;
        for (var j = 0; j < width; j++)
        {
            data[first + j * stride] = scale;
            data[second + j * stride] = scale * (orthogonal && j % 2 == 1 ? -0.9 : 0.9);
        }

        return Tensor.Create(data, [2, width], [pitch, stride]);
    }
}
