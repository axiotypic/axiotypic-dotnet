// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

public sealed class GaussianProcessConditionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(11, 10, 0)]
    [InlineData(11, 11, 0)]
    [InlineData(12, 11, -500)]
    [InlineData(13, 13, 500)]
    public void RejectsSingularGramMatrixEvenWhenAllPivotsPass(int rows, int columns, int exponent)
    {
        var estimator = GaussianProcess.Exact(Kernels.Linear(Math.ScaleB(1, exponent)), 0);
        foreach (var order in Orders(rows))
        {
            // The last column, when present, is zero. In the original 11-row order
            // rounding alone leaves a relative pivot above the pivot tolerance.
            var x = Design(order, columns, rows - 1);
            var spike = Array.ConvertAll(order, i => i == 0 ? 1.0 : 0.0);
            var error = Assert.Throws<InvalidOperationException>(() =>
                estimator.Fit(x, spike, cancellationToken: Token));
            Assert.Contains("positive definite", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DenseConditionCheckLeavesTheTrainingCovarianceUnshifted()
    {
        // K = I + 11ᵀ has determinant 4 and inverse I - 11ᵀ/4.
        var x = Tensor.Create(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, [3, 3]);
        var estimator = GaussianProcess.Exact(Kernels.Constant(1) + Kernels.Linear(1), 0);
        var model = estimator.Fit(x, [1, 0, 0], cancellationToken: Token);
        var expected = -0.5 * (0.75 + Math.Log(4) + 3 * Math.Log(2 * Math.PI));
        Assert.Equal(expected, model.LogMarginalLikelihood, 1e-14);
        var predicted = model.Predict(x);
        Assert.Equal(1, predicted[0], 1e-14);
        Assert.Equal(0, predicted[1], 1e-14);
        Assert.Equal(0, predicted[2], 1e-14);
    }

    [Theory]
    [InlineData(10, 1)]
    [InlineData(11, 0)]
    public void IndependentColumnOrNoiseResolvesTheSingularity(int columns, double noise)
    {
        var estimator = GaussianProcess.Exact(Kernels.Linear(1), noise);
        foreach (var order in Orders(11))
        {
            var x = Design(order, columns, columns);
            // The targets are one column of the training covariance. The posterior
            // mean at the training rows is the corresponding column without noise.
            var y = Array.ConvertAll(order, i => i == 0 ? 1 + noise : -0.8);
            var model = estimator.Fit(x, y, cancellationToken: Token);
            var predicted = model.Predict(x);
            for (var i = 0; i < order.Length; i++)
            {
                Assert.Equal(order[i] == 0 ? 1 : -0.8, predicted[i], 1e-13);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-500)]
    [InlineData(500)]
    public void SmallestCorrelationEigenvalueGovernsAcceptanceAcrossRowScales(int exponent)
    {
        var a = Math.ScaleB(1, exponent);
        var b = Math.ScaleB(1, -exponent);
        var estimator = GaussianProcess.Exact(Kernels.Linear(1), 0);
        // The correlation is 1/sqrt(1 + gap²). In units of 2^-52, gaps squared
        // of 96 and 160 give minimum eigenvalues near 48 and 80. Both relative
        // pivots exceed the two-row cutoff of 64. Only the second eigenvalue does.
        Tensor<double> Pair(double gap) => Tensor.Create(new double[] { a, 0, b, b * gap }, [2, 2]);

        var unresolved = Pair(Math.ScaleB(Math.Sqrt(96), -26));
        Assert.Throws<InvalidOperationException>(() =>
            estimator.Fit(unresolved, [a, b], cancellationToken: Token));

        var resolved = Pair(Math.ScaleB(Math.Sqrt(160), -26));
        var model = estimator.Fit(resolved, [a, b], cancellationToken: Token);
        var predicted = model.Predict(resolved);
        Assert.Equal(1, predicted[0] / a, 1e-14);
        Assert.Equal(1, predicted[1] / b, 1e-14);
    }

    private static IEnumerable<int[]> Orders(int rows)
    {
        var order = Enumerable.Range(0, rows).ToArray();
        yield return order;
        yield return order.Reverse().ToArray();
        yield return order.OrderBy(i => i % 2).ToArray();
    }

    private static Tensor<double> Design(int[] order, int columns, int activeColumns)
    {
        var data = new double[order.Length * columns];
        for (var i = 0; i < order.Length; i++)
        {
            for (var j = 0; j < activeColumns; j++)
            {
                var coefficient = order[i] == j ? 1 : order[i] > j ? -0.8 : 0;
                data[i * columns + j] = Math.ScaleB(coefficient, -j);
            }
        }

        return Tensor.Create(data, [order.Length, columns]);
    }
}
