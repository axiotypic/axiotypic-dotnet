// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.GaussianProcesses;

/// <summary>Checks the products that a fitted model predicts from, and which of them it has to refine.</summary>
/// <remarks>The model replaces every flagged product, so its value is checked only where there is no flag.</remarks>
public sealed class CrossForPredictionTests
{
    // Weights of ordinary size cannot lift what a larger covariance loses into view.
    private static readonly double s_minimum = Math.ScaleB(1, -900);

    // The expected value is the sum of weight × (exp(-|x - y|² / 2) + linear × dot(x, y)) over both rows, from mpmath
    // with 80 digits and the stored values of the inputs.
    [Theory]
    [InlineData(23.1, 1, 1.8084240588695486e-117, 388, -20, 1.0872729680505103e-13)]
    [InlineData(0.3, 0.5, 2.3077991039663925, 0, -22, 8.198949947821768e-15)]
    public void AProductIsExactWhereTheTermsOfEachCovarianceCancel(double a, double t, double linear, int weightPower,
        int differencePower, double expected)
    {
        // The linear term cancels nearly all of the squared exponential. The weights then cancel all but a part that is
        // small beside those terms, but not beside the covariances.
        var kernel = Kernels.SquaredExponential(1, 1) + Kernels.Linear(linear);
        double[] rows = [a, 0.1, t, 0.1, a, t];
        var weight = Math.ScaleB(1, weightPower);

        var (product, flag) = Predict(
            kernel, [0, 0, -t], rows, [weight, -weight * (1 - Math.ScaleB(1, differencePower))]);

        Assert.Equal(CrossRefinement.None, flag);
        Assert.Equal(expected, product);
        Assert.Equal(CrossRefinement.Mean, Predict(kernel, [0, 0, -t], rows, [weight, -weight]).Flag);
    }

    [Theory]
    [InlineData(-20, false)]
    [InlineData(-30, true)] // More than half of the digits cancel.
    public void WeightsThatCancelMostDigitsNeedRefinement(int differencePower, bool refined)
    {
        var difference = Math.ScaleB(1, differencePower);

        var (product, flag) = Predict(Kernels.Linear(1), [1], [1, 1], [1, difference - 1]);

        Assert.Equal(refined ? CrossRefinement.Mean : CrossRefinement.None, flag);
        if (!refined)
        {
            Assert.Equal(difference, product);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACovarianceThatLosesRangeNeedsANewProjection(bool meanOnly)
    {
        // The first covariance, 1.25 × 2^-1074, rounds to 2^-1074. The large weights make the lost quarter visible.
        var weight = Math.ScaleB(1, 900);
        var subnormal = Predict(Kernels.Linear(1), [Math.ScaleB(1.25, -537)],
            [Math.ScaleB(1, -537), Math.ScaleB(1, -493)], [weight, weight], meanOnly);
        Assert.Equal(CrossRefinement.Projection, subnormal.Flag);

        // exp(-800) rounds to zero.
        var distant = Predict(Kernels.SquaredExponential(1, 1), [40], [0], [1], meanOnly);
        Assert.Equal(CrossRefinement.Projection, distant.Flag);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CovariancesThatAreExactlyZeroLoseNothing(bool meanOnly)
    {
        Assert.Equal((0, CrossRefinement.None), Predict(Kernels.Linear(1), [0], [1, 2], [3, 4], meanOnly));
        Assert.Equal((0, CrossRefinement.None), Predict(Kernels.Linear(1), [1, 0], [0, 1, 0, 2], [3, 4], meanOnly));
        Assert.Equal((0, CrossRefinement.None),
            Predict(Kernels.SquaredExponential(0, 1), [40], [0, 1], [3, 4], meanOnly));
    }

    [Fact]
    public void AProductBelowTheNormalRangeNeedsNoExactArithmetic()
    {
        // The covariances are 3 × 2^-1000 and 2^-1000, so the product is (3 + 5) × 2^-1060.
        var query = new ReadOnlyTensorSpan<double>([Math.ScaleB(1, -500)], [1, 1]);
        var rows = new ReadOnlyTensorSpan<double>([Math.ScaleB(3, -500), Math.ScaleB(1, -500)], [2, 1]);
        var weights = new ScaledLinearSolution([Math.ScaleB(1, -60), Math.ScaleB(5, -60)], null);
        var kernel = Kernels.Linear(1);
        var cross = new double[2];
        var product = new double[1];
        var flag = new CrossRefinement[1];
        kernel.CrossForPrediction(query, rows, weights, cross, product, flag, meanOnly: false, s_minimum);

        // Exact arithmetic allocates.
        var before = AllocationCounter.Start();
        kernel.CrossForPrediction(query, rows, weights, cross, product, flag, meanOnly: false, s_minimum);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(CrossRefinement.None, flag[0]);
        Assert.Equal(Math.ScaleB(1, -1057), product[0]);

        // The variance is computed from the same covariances.
        Assert.Equal<double[]>([Math.ScaleB(3, -1000), Math.ScaleB(1, -1000)], cross);
    }

    [Fact]
    public void ACovarianceTooLargeForADoubleStopsOnlyAPredictionThatNeedsIt()
    {
        // The covariances are 2e308 and 1e308 for the first query, and 2 and 1 for the second.
        var product = new double[2];
        var flags = new CrossRefinement[2];
        Run(meanOnly: true);

        Assert.Equal<CrossRefinement[]>([CrossRefinement.Mean, CrossRefinement.None], flags);
        Assert.Equal(2.5, product[1]);
        Assert.Throws<OverflowException>(() => Run(meanOnly: false));

        void Run(bool meanOnly) => Kernels.Linear(1).CrossForPrediction(
            new([1e308, 1], [2, 1]), new([2, 1], [2, 1]), new ScaledLinearSolution([1, 0.5], null), new double[4],
            product, flags, meanOnly, s_minimum);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AProductTooLargeForADoubleNeedsRefinement(bool meanOnly) =>
        Assert.Equal(CrossRefinement.Mean, Predict(Kernels.Linear(1), [1e200], [1], [1e200], meanOnly).Flag);

    /// <summary>Predicts for one query. There is one row for each weight.</summary>
    private static (double Product, CrossRefinement Flag) Predict(
        Kernel kernel, double[] query, double[] rows, double[] weights, bool meanOnly = true)
    {
        var product = new double[1];
        var flag = new CrossRefinement[1];
        kernel.CrossForPrediction(new(query, [1, query.Length]), new(rows, [weights.Length, query.Length]),
            new ScaledLinearSolution(weights, null), new double[weights.Length], product, flag, meanOnly, s_minimum);

        return (product[0], flag[0]);
    }
}
