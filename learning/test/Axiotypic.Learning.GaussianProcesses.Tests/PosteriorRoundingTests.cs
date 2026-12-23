// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

public sealed class PosteriorRoundingTests
{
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
        var joint = model.PredictJointLatent(Rows(2, 0, 1, 0, -0.5));
        Assert.Equal(expected, joint.Covariance[0, 1]);
        Assert.Equal(expected, joint.Covariance[1, 0]);
    }

    private static ExactGaussianProcessModel Fit(Kernel kernel, params double[] row) =>
        GaussianProcess.Exact(kernel, 0).Fit(Rows(1, row), [0], cancellationToken: TestContext.Current.CancellationToken);

    private static Tensor<double> Rows(int count, params double[] values) =>
        Tensor.Create(values, [count, values.Length / count]);
}
