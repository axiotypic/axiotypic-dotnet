// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Conditioning;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// A constant plus a linear kernel is a line whose intercept and slope have independent normal priors. The process
// predicts the line itself, and conditioning updates the two coefficients.
public sealed class CoefficientConditioningTests
{
    private const double PriorVariance = 10_000;
    private const double ErrorVariance = 3;

    // The process solves a system with a condition number of about 5e6 and starts from variances of 10,000.
    private const double Tolerance = 1e-8;

    private static readonly double[] s_x = [10, 20, 30];
    private static readonly double[] s_y = [6.09, 8.81, 10.66];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ReadOnlyTensorSpan<double> View(double[] values, int rows) => new(values, [rows, values.Length / rows]);

    [Fact]
    public void TheAffineProcessAgreesWithConditioningOnTheCoefficients()
    {
        var kernel = Kernels.Constant(PriorVariance) + Kernels.Linear(PriorVariance);
        var model = GaussianProcessRegressors.Exact(kernel, ErrorVariance).Fit(Tensor.Create(s_x, [3, 1]), s_y,
            cancellationToken: Token);
        // The line at 0 is the intercept a. At 1 it is a + b.
        var process = model.PredictJointLatent(Tensor.Create([0.0, 1], [2, 1]), Token);

        var line = GaussianConditioning.Linear([0, 0], View([PriorVariance, 0, 0, PriorVariance], 2),
            View([1, 10, 1, 20, 1, 30], 3), [0, 0, 0],
            View([ErrorVariance, 0, 0, 0, ErrorVariance, 0, 0, 0, ErrorVariance], 3), s_y);
        Assert.Equal(line.Mean[0], process.Mean[0], Tolerance);
        Assert.Equal(line.Mean[1], process.Mean[1] - process.Mean[0], Tolerance);
        var intercept = process.Covariance[0, 0];
        var shared = process.Covariance[0, 1] - intercept;
        Assert.Equal(line.Covariance[0, 0], intercept, Tolerance);
        Assert.Equal(line.Covariance[0, 1], shared, Tolerance);
        Assert.Equal(line.Covariance[1, 1], process.Covariance[1, 1] - intercept - 2 * shared, Tolerance);
        Assert.Equal(line.LogDensity, model.LogMarginalLikelihood, Tolerance);
    }

    [Fact]
    public void ConditioningOnTheKernelBlocksGivesThePredictionsOfTheProcess()
    {
        double[] query = [0, 15, 40];
        var kernel = Kernels.Constant(PriorVariance) + Kernels.Linear(PriorVariance);
        var model = GaussianProcessRegressors.Exact(kernel, ErrorVariance).Fit(Tensor.Create(s_x, [3, 1]), s_y,
            cancellationToken: Token);
        var process = model.PredictJointLatent(Tensor.Create(query, [3, 1]), Token);

        var prior = new double[9];
        var cross = new double[9];
        var observed = new double[9];
        kernel.Symmetric(View(query, 3), prior);
        kernel.Cross(View(query, 3), View(s_x, 3), cross);
        kernel.Symmetric(View(s_x, 3), observed);
        for (var i = 0; i < 3; i++)
        {
            observed[i * 4] += ErrorVariance;
        }

        var joint = GaussianConditioning.Joint([0, 0, 0], View(prior, 3), View(cross, 3), [0, 0, 0], View(observed, 3), s_y);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(joint.Mean[i], process.Mean[i], Tolerance);
            for (var j = 0; j < 3; j++)
            {
                Assert.Equal(joint.Covariance[i, j], process.Covariance[i, j], Tolerance);
            }
        }

        Assert.Equal(joint.LogDensity, model.LogMarginalLikelihood, Tolerance);
    }
}
