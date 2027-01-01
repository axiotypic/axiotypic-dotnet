// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.GaussianProcesses;
using static Axiotypic.MachineLearning.GaussianProcesses.DenseSystem;

namespace Axiotypic.MachineLearning.GaussianProcesses;

// ScikitLearnReferenceTests covers ordinary predictions. Here two terms of about 1 cancel and leave a variance of about
// 1e-19, so a prediction needs the covariance to more digits than a double has.
public sealed class MaternPredictionTests
{
    // mpmath 1.4 solved each system with 100 digits. The covariances are the lower triangle of the joint matrix, by rows.
    private static readonly double[] s_mean32 = [0.99999999876495587804, 0.99999999752991175319, -0.50000000055686779866];
    private static readonly double[] s_mean52 = [0.9999999984407853879, 0.99999999688157077445, -0.50000000061396198437];
    private static readonly double[] s_covariance32 =
    [
        7.2462484863587580979e-19,
        1.449249695279243414e-18, 2.8984993891715466236e-18,
        -1.9230812700188182974e-19, -3.8461625433685110374e-19, 5.4539449467500672617e-19,
    ];
    private static readonly double[] s_covariance52 =
    [
        2.0414566416864600988e-19,
        4.082913280265862185e-19, 8.1658265543176083629e-19,
        -1.0244277940334200543e-19, -2.048855587740415542e-19, 1.2532936191313668832e-19,
    ];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PredictionsBesideATrainingRowMatchAHundredDigits(bool smoother)
    {
        var (mean, covariance) = smoother ? (s_mean52, s_covariance52) : (s_mean32, s_covariance32);
        var token = TestContext.Current.CancellationToken;
        var kernel = smoother ? Kernels.Matern52(1.5, 2) : Kernels.Matern32(1.5, 2);
        var model = GaussianProcessRegressors.Exact(kernel, 0)
            .Fit(Rows(1, 0, 1, 2.5), [1, -0.5, 0.75], cancellationToken: token);
        var queries = Rows(1, 1e-9, 2e-9, 1 + Math.ScaleB(1, -30));
        var latent = model.PredictLatent(queries, token);
        var joint = model.PredictJointLatent(queries, token);
        for (var (i, k) = (0, 0); i < mean.Length; i++)
        {
            Assert.Equal(mean[i], latent.Mean[i], 1e-14);
            Assert.Equal(mean[i], joint.Mean[i], 1e-14);
            for (var j = 0; j <= i; j++, k++)
            {
                Assert.Equal(1, joint.Covariance[i, j] / covariance[k], 1e-12);
                Assert.Equal(joint.Covariance[i, j], joint.Covariance[j, i]);
            }

            Assert.Equal(1, latent.Variance[i] / covariance[k - 1], 1e-12);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TrainingRowsAreKnownExactlyWithoutNoise(bool smoother)
    {
        var token = TestContext.Current.CancellationToken;
        var kernel = smoother ? Kernels.Matern52(1.5, 2) : Kernels.Matern32(1.5, 2);
        double[] responses = [1, -0.5, 0.75];
        var rows = Rows(2, 0, 0, 1, 0.5, 2.5, -1);
        var model = GaussianProcessRegressors.Exact(kernel, 0).Fit(rows, responses, cancellationToken: token);
        var latent = model.PredictLatent(rows, token);
        for (var i = 0; i < responses.Length; i++)
        {
            Assert.Equal(responses[i], latent.Mean[i], 1e-14);
            Assert.Equal(0, latent.Variance[i]);
        }
    }
}
