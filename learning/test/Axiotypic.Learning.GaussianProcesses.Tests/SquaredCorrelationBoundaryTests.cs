// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

public sealed class SquaredCorrelationBoundaryTests
{
    private static readonly double Scale = Math.ScaleB(1, 1023);
    private static readonly double X = Math.ScaleB(1, -27);

    // 3qy/4 is exactly the overflow midpoint, 2^1024 − 2^970.
    private static readonly double Response = Scale - Math.ScaleB(1, 996);
    private static readonly double Query = (8 + Math.ScaleB(1, -24)) / 3;

    [Theory]
    [InlineData(-8, 0.75, false)]
    [InlineData(-9, 0.75, false)]
    [InlineData(-9, 0.75, true)]
    [InlineData(-9, 0.875, false)]
    [InlineData(-9, 0.875, true)]
    [InlineData(-10, 0.75, false)]
    public void QueryCorrelationOutweighsSquaredTrainingCorrelationInVariance(int power, double r, bool reverse)
    {
        // Without correlations the reduction is Sx², leaving an exact tie.
        // The query correlation at (−x, 0) decreases the reduction. It dominates
        // the squared training correlation since (1 + x)² < 2(x² + r²).
        double[] values = reverse ? [0, r, -X, 0] : [-X, 0, 0, r];
        var model = FitVariance(Tensor.Create(values, [2, 2]), Math.ScaleB(3, power));
        Assert.Throws<OverflowException>(() => model.PredictObservations(Row(1, 0)));
    }

    [Theory]
    [InlineData(-5, false)]
    [InlineData(-6, false)]
    [InlineData(-6, true)]
    [InlineData(-7, false)]
    public void QueryCorrelationOutweighsSquaredTrainingCorrelationInMean(int power, bool reverse)
    {
        // The query term brings the mean inward. Its squared distance (1 + q)²
        // is smaller than the effective distance 2(1 + 2.5²) of the opposing term.
        double[] values = reverse ? [0, 2.5, -1, 0] : [-1, 0, 0, 2.5];
        var model = FitMean(Tensor.Create(values, [2, 2]), reverse ? [0, Response] : [Response, 0], power);
        var query = Row(Query, 0);
        Assert.Equal(-double.MaxValue, model.Predict(query)[0]);
        Assert.Equal(-double.MaxValue, model.PredictLatent(query).Mean[0]);
    }

    [Theory]
    [InlineData(-34, false)]
    [InlineData(-35, false)]
    [InlineData(-35, true)]
    [InlineData(-1074, false)]
    public void SquaredTrainingCorrelationIncreasesTheVarianceReduction(int power, bool reverse)
    {
        // The zero row contributes only at second order. At ℓ = 2^−35 the
        // squared training correlation is exp(−65536), while the opposing
        // query correlation at −x is smaller than exp(−2^69).
        double[] values = reverse ? [0, -X] : [-X, 0];
        var model = FitVariance(Tensor.Create(values, [2, 1]), Math.ScaleB(1, power));
        Assert.Equal(double.MaxValue, model.PredictObservations(Row(1)).Variance[0]);
    }

    [Theory]
    [InlineData(-7, false)]
    [InlineData(-8, false)]
    [InlineData(-8, true)]
    [InlineData(-1074, false)]
    public void SquaredTrainingCorrelationMovesTheNegativeMeanInsideTheMidpoint(int power, bool reverse)
    {
        // With t = exp(−1/(2ℓ²)), conditioning on the zero row leaves a
        // diagonal system with entries s(4 − t²) and s(13 − t⁸). At t = 0,
        // the contributions sum to (3 − 51)qy/64 = −3qy/4. The positive
        // contribution grows at order t². All query correlations are smaller.
        double[] values = reverse ? [0, 2, 0, 0, 1, 0] : [1, 0, 0, 0, 0, 2];
        var first = Response / 8;
        var last = -221 * (Response / 128);
        var model = FitMean(Tensor.Create(values, [3, 2]), reverse ? [last, 0, first] : [first, 0, last], power);
        var query = Row(Query / 2, Query);
        Assert.Equal(-double.MaxValue, model.Predict(query)[0]);
        Assert.Equal(-double.MaxValue, model.PredictLatent(query).Mean[0]);
    }

    private static ExactGaussianProcessModel FitVariance(Tensor<double> train, double length)
    {
        var kernel = Kernels.Linear(Scale) + Kernels.SquaredExponential(Math.ScaleB(1, 969), length);
        return GaussianProcess.Exact(kernel, Math.BitDecrement(Scale))
            .Fit(train, [0, 0], cancellationToken: TestContext.Current.CancellationToken);
    }

    private static ExactGaussianProcessModel FitMean(Tensor<double> train, double[] targets, int power)
    {
        var s = Math.ScaleB(1, 1019);
        var kernel = Kernels.Linear(3 * s) + Kernels.SquaredExponential(s, Math.ScaleB(1, power));
        return GaussianProcess.Exact(kernel, 0)
            .Fit(train, targets, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static Tensor<double> Row(params double[] values) => Tensor.Create(values, [1, values.Length]);
}
