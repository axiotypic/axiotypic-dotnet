// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

public sealed class ObservationVarianceBoundaryTests
{
    private static readonly double Large = Math.BitDecrement(Math.ScaleB(1, 512));
    private static readonly double Small = Math.ScaleB(1, 485);
    private static readonly double HalfUlp = Math.ScaleB(1, 970);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TrainingVarianceJustBelowHalfAnUlpCanBeAddedToMaximalNoise()
    {
        // The squared norm is 2^970 − 3 × 2^864 + 2^812. Rounding it to
        // 2^970 before adding the noise would reject a finite training diagonal.
        var a = Math.BitDecrement(Small);
        var b = Math.ScaleB(1, 459);
        var train = Row(a, Math.BitDecrement(b));
        var model = Fit(Kernels.Linear(1), double.MaxValue, train);
        Assert.True(double.IsFinite(model.LogMarginalLikelihood));
        Assert.Equal(double.MaxValue, model.PredictObservations(train, Token).Variance[0]);
        Assert.Throws<OverflowException>(() => Fit(Kernels.Linear(1), double.MaxValue, Row(a, b)));
    }

    [Fact]
    public void TrainingNoiseAndSmallKernelTermTogetherReachTheOverflowMidpoint()
    {
        // The second kernel contributes half the gap from MaxValue to the
        // overflow midpoint. Rounding the prior alone would erase that term.
        var scale = Math.ScaleB(1, 980);
        var kernel = Kernels.Constant(double.MaxValue - scale) + Kernels.Constant(HalfUlp / 2);
        var noise = scale + HalfUlp / 2;
        var train = Row(0);
        var model = Fit(kernel, Math.BitDecrement(noise), train);
        Assert.True(double.IsFinite(model.LogMarginalLikelihood));
        Assert.Throws<OverflowException>(() => Fit(kernel, noise, train));
    }

    [Fact]
    public void RoundedLatentVarianceDoesNotCauseSpuriousObservationOverflow()
    {
        // The exact latent variance is MaxValue − 2^918 + 2^865. The new
        // observation is just below the overflow midpoint after adding 2^970.
        var model = Fit(Kernels.Linear(1), HalfUlp, Row(0, 0, 0));
        var b = Math.BitDecrement(Small);
        var query = Row(Large, b, b);
        Assert.Equal(double.MaxValue, model.PredictLatent(query, Token).Variance[0]);
        Assert.Equal(double.MaxValue, model.PredictObservations(query, Token).Variance[0]);
    }

    [Fact]
    public void RoundedLatentVarianceDoesNotConcealObservationOverflow()
    {
        // The exact latent variance is MaxValue + 2^918. Each decrement of
        // the noise below 2^970 moves the observation variance down by 2^917.
        var query = Row(Large, Small, Small, 0);
        var train = Row(0, 0, 0, 1);
        var noise = Math.BitDecrement(HalfUlp);
        var model = Fit(Kernels.Linear(1), noise, train);
        Assert.Equal(double.MaxValue, model.PredictLatent(query, Token).Variance[0]);
        Assert.Throws<OverflowException>(() => model.PredictObservations(query, Token));
        var tie = Fit(Kernels.Linear(1), Math.BitDecrement(noise), train);
        Assert.Throws<OverflowException>(() => tie.PredictObservations(query, Token));
        var finite = Fit(Kernels.Linear(1), Math.BitDecrement(tie.NoiseVariance), train);
        Assert.Equal(double.MaxValue, finite.PredictObservations(query, Token).Variance[0]);
    }

    [Fact]
    public void AVarianceJustBelowHalfAnUlpCanBeAddedToMaximalNoise()
    {
        var model = Fit(Kernels.Linear(1), double.MaxValue, Row(0, 0));
        var a = Math.BitDecrement(Small);
        var b = Math.ScaleB(1, 459);
        var query = Row(a, Math.BitDecrement(b));
        Assert.Equal(HalfUlp, model.PredictLatent(query, Token).Variance[0]);
        Assert.Equal(double.MaxValue, model.PredictObservations(query, Token).Variance[0]);
        Assert.Throws<OverflowException>(() => model.PredictObservations(Row(a, b), Token));
    }

    [Fact]
    public void JointMeasurementsCheckTheNoiseBeforeAveragingOverTheVarianceScale()
    {
        // With zero response and three prior degrees of freedom, scale 1/4 gives
        // an updated mean variance multiplier of 3/8. First the unit covariance must fit.
        var model = GaussianProcessRegressors.UnknownScale([Kernels.Linear(1)], [1], double.MaxValue,
            new VarianceScalePrior(3, 0.25)).Fit(Row(0, 0), [0], cancellationToken: Token);
        var a = Math.BitDecrement(Small);
        var b = Math.ScaleB(1, 459);
        var finite = Row(a, Math.BitDecrement(b));
        Assert.Equal(0.375 * double.MaxValue, model.PredictJointObservations(finite, Token).Covariance[0, 0]);
        Assert.Throws<OverflowException>(() => model.PredictJointObservations(Row(a, b), Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PosteriorReductionCanBringAnObservationBackIntoRange(bool mixed)
    {
        var kernel = Kernels.Linear(1);
        if (mixed)
        {
            kernel += Kernels.SquaredExponential(1, 1);
        }

        // In units of 2^1023, the noise is 1 and the prior is 1.2, so the prior alone
        // would overflow. Training at t leaves 1.2 / (1 + t²) of it, which is 0.8 at
        // t² = 1/2, but about 1.07 at t² = 1/8.
        var noise = Math.ScaleB(1, 1023);
        var query = Row(Math.Sqrt(1.2 * noise));
        var finite = Fit(kernel, noise, Row(Math.Sqrt(noise / 2)));
        Assert.Equal(1.8, finite.PredictObservations(query, Token).Variance[0] / noise, 1e-14);
        var overflow = Fit(kernel, noise, Row(Math.Sqrt(noise / 8)));
        Assert.Throws<OverflowException>(() => overflow.PredictObservations(query, Token));
    }

    [Theory]
    [InlineData(484)]
    [InlineData(0)]
    [InlineData(-400)]
    public void AnyPosteriorReductionBringsAnObservationBelowTheOverflowMidpoint(int exponent)
    {
        // The prior of 2^970 and the noise add up to the midpoint, which rounds to infinity.
        // Training at 2^exponent takes away about 2^(2 × exponent - 54).
        var model = Fit(Kernels.Linear(1), double.MaxValue, Row(Math.ScaleB(1, exponent)));
        Assert.Equal(double.MaxValue, model.PredictObservations(Row(Small), Token).Variance[0]);
    }

    private static ExactGaussianProcessModel Fit(Kernel kernel, double noise, Tensor<double> train) =>
        GaussianProcessRegressors.Exact(kernel, noise).Fit(train, [0], cancellationToken: Token);

    private static Tensor<double> Row(params double[] values) => Tensor.Create(values, [1, values.Length]);
}
