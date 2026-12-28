// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

public sealed class PosteriorRoundingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, -1)]
    [InlineData(true, 1)]
    public void ASmallTermOfAnAffineSumSurvivesTheProjection(bool constant, double expected)
    {
        // Adding 4 to c rounds back to c. For the linear variance L and the constant variance C the
        // covariance is LC / (L + C) - L / 2, which is zero when both variances are c.
        var c = Math.ScaleB(1, 56);
        var small = constant ? Kernels.Constant(4) : Kernels.Linear(4);
        var model = Fit(Kernels.Linear(c) + small + Kernels.Constant(c), 1, 0);
        var joint = model.PredictJointLatent(Rows(2, 0, 1, 0, -0.5), Token);
        Assert.Equal(expected, joint.Covariance[0, 1]);
        Assert.Equal(expected, joint.Covariance[1, 0]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void AVarianceOfHalfTheSmallestDoubleRoundsToZero(double scale)
    {
        // The last two coordinates leave exactly 2^-1075. With a scale of 3 the weight of the
        // training row is not a binary fraction, so the first coordinate never cancels exactly.
        var model = Fit(Kernels.Linear(1), Math.ScaleB(scale, -520), 0, 0);
        double[] query = [Math.ScaleB(1, -577), Math.ScaleB(1, -538), Math.ScaleB(1, -538)];
        Assert.Equal(0, model.PredictLatent(Rows(1, query), Token).Variance[0]);

        // A value without variance has no covariance either, although 2^-38 is far from zero.
        var joint = model.PredictJointLatent(Rows(2, [.. query, 0, Math.ScaleB(1, 500), 0]), Token);
        Assert.Equal(0, joint.Covariance[0, 0]);
        Assert.Equal(0, joint.Covariance[0, 1]);
        Assert.Equal(0, joint.Covariance[1, 0]);
        Assert.Equal(Math.ScaleB(1, 1000), joint.Covariance[1, 1]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(0.1)]
    public void ACovarianceHalfwayBetweenTwoDoublesRoundsToTheEvenOne(double scale)
    {
        // t² needs 54 bits, so it lies halfway between two doubles. So does t² + 2, but it rounds up.
        const double t = 134217727;
        var model = Fit(Kernels.Linear(1), scale, 0, 0, 0);
        var query = Rows(3,
            1e20, t, 0, 0,
            1e20, -t, 0, 0,
            1e20, t, 1, 1);
        var joint = model.PredictJointLatent(query, Token);
        var down = t * t;
        var up = down + 4;
        Assert.Equal<double>([down, down, up], model.PredictLatent(query, Token).Variance);
        Assert.Equal(down, joint.Covariance[0, 0]);
        Assert.Equal(-down, joint.Covariance[0, 1]);
        Assert.Equal(down, joint.Covariance[0, 2]);
        Assert.Equal(up, joint.Covariance[2, 2]);
    }

    [Fact]
    public void ATieIsSettledWhenEachCorrectionGainsFewBits()
    {
        // The training variance of about 33.5 × double.Epsilon is stored as 33 of them, so each correction
        // removes all but 1/67 of the error. All the corrections together leave some of it.
        const double t = 134217727;
        var model = Fit(Kernels.Linear(double.Epsilon), 5.7875, 0);
        var latent = model.PredictLatent(Rows(1, Math.ScaleB(1, 1000), Math.ScaleB(t, 510)), Token);
        Assert.Equal(Math.ScaleB(t * t, 1020 - 1074), latent.Variance[0]);
    }

    private static ExactGaussianProcessModel Fit(Kernel kernel, params double[] row) =>
        GaussianProcessRegressors.Exact(kernel, 0).Fit(Rows(1, row), [0], cancellationToken: Token);

    private static Tensor<double> Rows(int count, params double[] values) =>
        Tensor.Create(values, [count, values.Length / count]);
}
