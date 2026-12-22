// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

public sealed class ObservationVarianceBoundaryTests
{
    private static readonly double Large = Math.BitDecrement(Math.ScaleB(1, 512));
    private static readonly double Small = Math.ScaleB(1, 485);
    private static readonly double HalfUlp = Math.ScaleB(1, 970);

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
        Assert.Equal(double.MaxValue, model.PredictObservations(train).Variance[0]);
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
        Assert.Equal(double.MaxValue, model.PredictLatent(query).Variance[0]);
        Assert.Equal(double.MaxValue, model.PredictObservations(query).Variance[0]);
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
        Assert.Equal(double.MaxValue, model.PredictLatent(query).Variance[0]);
        Assert.Throws<OverflowException>(() => model.PredictObservations(query));
        var tie = Fit(Kernels.Linear(1), Math.BitDecrement(noise), train);
        Assert.Throws<OverflowException>(() => tie.PredictObservations(query));
        var finite = Fit(Kernels.Linear(1), Math.BitDecrement(tie.NoiseVariance), train);
        Assert.Equal(double.MaxValue, finite.PredictObservations(query).Variance[0]);
    }

    [Fact]
    public void AVarianceJustBelowHalfAnUlpCanBeAddedToMaximalNoise()
    {
        var model = Fit(Kernels.Linear(1), double.MaxValue, Row(0, 0));
        var a = Math.BitDecrement(Small);
        var b = Math.ScaleB(1, 459);
        var query = Row(a, Math.BitDecrement(b));
        Assert.Equal(HalfUlp, model.PredictLatent(query).Variance[0]);
        Assert.Equal(double.MaxValue, model.PredictObservations(query).Variance[0]);
        Assert.Throws<OverflowException>(() => model.PredictObservations(Row(a, b)));
    }

    [Theory]
    [InlineData(-7)]
    [InlineData(-8)]
    [InlineData(-1074)]
    public void PositiveExponentialTailBreaksTheObservationOverflowTie(int lengthPower)
    {
        // The diagonal plus noise reaches the midpoint at 1. The only cross
        // term is s exp(−1/(2ℓ²)), so the variance reduction is strictly
        // positive even when the exponential is too small to materialize.
        var s = HalfUlp / 2;
        var kernel = Kernels.Linear(s) + Kernels.SquaredExponential(s, Math.ScaleB(1, lengthPower));
        var model = Fit(kernel, double.MaxValue, Row(0));
        Assert.Equal(double.MaxValue, model.PredictObservations(Row(Math.BitDecrement(1))).Variance[0]);
        Assert.Equal(double.MaxValue, model.PredictObservations(Row(1)).Variance[0]);
        Assert.Throws<OverflowException>(() => model.PredictObservations(Row(Math.BitIncrement(1))));
    }

    [Theory]
    [InlineData(-8)]
    [InlineData(-1074)]
    public void ExponentialTailIncreasesANonzeroReductionAtTheOverflowMidpoint(int lengthPower)
    {
        // A = 2^1023, and the constant term alone removes (2^1021)²/A = 2^1019.
        // This leaves the observation exactly at the overflow midpoint. The
        // exponential term adds to the cross-covariance and increases the reduction.
        var slope = Math.BitDecrement(Math.ScaleB(1, 1023));
        var extra = Math.ScaleB(1, 1019);
        var s = Math.ScaleB(1, 1021);
        var noise = Math.ScaleB(1, 1022);
        var query = Row(1);
        var kernel = Kernels.Linear(slope) + Kernels.Constant(s)
            + Kernels.SquaredExponential(s, Math.ScaleB(1, lengthPower));
        double Variance(double linear) =>
            Fit(kernel + Kernels.Linear(linear), noise, Row(0)).PredictObservations(query).Variance[0];

        Assert.Equal(double.MaxValue, Variance(Math.BitDecrement(extra)));
        Assert.Equal(double.MaxValue, Variance(extra));
        Assert.Throws<OverflowException>(() => Variance(Math.BitIncrement(extra)));
    }

    [Fact]
    public void ExponentialTailChangesTheReductionAccordingToTheSignOfTheLinearTerm()
    {
        // The diagonal A is 2^1023 and the linear cross term is ±2^996.
        // Its reduction leaves the observation exactly at the midpoint.
        // Adding a positive tail increases only the positive term's magnitude.
        var scale = Math.ScaleB(1, 1023);
        var noise = Math.BitDecrement(scale);
        var kernel = Kernels.Linear(scale) + Kernels.SquaredExponential(HalfUlp / 2, double.Epsilon);
        var x = Math.ScaleB(1, -27);
        var query = Row(1);
        Assert.Equal(double.MaxValue, Fit(kernel, noise, Row(x)).PredictObservations(query).Variance[0]);
        Assert.Throws<OverflowException>(() => Fit(kernel, noise, Row(-x)).PredictObservations(query));
    }

    [Fact]
    public void RepeatedObservationsRetainTheExponentialTailAtTheMidpoint()
    {
        // Averaging the two identical training rows halves the noise variance.
        // The constant term then removes (2^1020)² / 2^1022 = 2^1018.
        var noise = Math.ScaleB(1, 1022);
        var s = Math.ScaleB(1, 1020);
        var kernel = Kernels.Linear(Math.BitDecrement(Math.ScaleB(1, 1023))) + Kernels.Linear(2 * s)
            + Kernels.Constant(s) + Kernels.SquaredExponential(s, double.Epsilon);
        var train = Tensor.Create(new double[] { 0, 0 }, [2, 1]);
        var extra = Math.ScaleB(1, 1018);
        double Variance(double linear) => GaussianProcess.Exact(kernel + Kernels.Linear(linear), noise)
            .Fit(train, [0, 0], cancellationToken: TestContext.Current.CancellationToken)
            .PredictObservations(Row(1)).Variance[0];

        Assert.Equal(double.MaxValue, Variance(extra));
        Assert.Throws<OverflowException>(() => Variance(Math.BitIncrement(extra)));
    }

    [Fact]
    public void ExponentialTailSurvivesExactCancellationOfTheAffineTerms()
    {
        var s = HalfUlp / 2;
        var kernel = Kernels.Linear(s) + (Kernels.Constant(s / 2) + Kernels.SquaredExponential(s / 2, double.Epsilon));
        // The linear and constant terms cancel at (1, −1/2). Only the
        // exponential term keeps the projection nonzero.
        var model = Fit(kernel, double.MaxValue, Row(-0.5));
        Assert.Equal(double.MaxValue, model.PredictObservations(Row(1)).Variance[0]);
    }

    [Fact]
    public void ZeroExponentialVariancePreservesAnExactOverflowTie()
    {
        var kernel = Kernels.Linear(HalfUlp) + Kernels.SquaredExponential(0, double.Epsilon);
        var model = Fit(kernel, double.MaxValue, Row(0));
        Assert.Throws<OverflowException>(() => model.PredictObservations(Row(1)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PosteriorReductionDecidesWhetherTheObservationFits(bool mixed)
    {
        var kernel = Kernels.Linear(1);
        if (mixed)
        {
            kernel += Kernels.SquaredExponential(1, 1);
        }

        // The linear prior plus noise is 2^918 above the midpoint. Training
        // at (0, t, 0) removes t² / (1 + t² / 2^970). Increasing t by one
        // ulp moves this reduction from just below to just above 2^918.
        var t = Math.ScaleB(1, 459);
        var query = Row(Large, Small, Small);
        var overflow = Fit(kernel, HalfUlp, Row(0, t, 0));
        var finite = Fit(kernel, HalfUlp, Row(0, Math.BitIncrement(t), 0));
        Assert.Throws<OverflowException>(() => overflow.PredictObservations(query));
        Assert.Equal(double.MaxValue, finite.PredictObservations(query).Variance[0]);
    }

    private static ExactGaussianProcessModel Fit(Kernel kernel, double noise, Tensor<double> train) =>
        GaussianProcess.Exact(kernel, noise).Fit(train, [0], cancellationToken: TestContext.Current.CancellationToken);

    private static Tensor<double> Row(params double[] values) => Tensor.Create(values, [1, values.Length]);
}
