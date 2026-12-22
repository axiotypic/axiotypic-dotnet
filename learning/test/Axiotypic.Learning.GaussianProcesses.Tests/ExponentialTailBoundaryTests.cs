// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Learning.GaussianProcesses;

public sealed class ExponentialTailBoundaryTests
{
    // 3qy/4 = 2^1024 − 2^970, exactly the overflow midpoint.
    private static readonly double Response = Math.ScaleB(1, 1023) - Math.ScaleB(1, 996);
    private static readonly double Query = (8 + Math.ScaleB(1, -24)) / 3;

    [Theory]
    [InlineData(-8)]
    [InlineData(-1074)]
    public void RelativeDistancesDecideTheObservationOverflowTie(int lengthPower)
    {
        // For training rows (0, ±x) and query (1, 0), the prior plus noise
        // exceeds the midpoint by s/2. The reduction is 2s(1 + c)²/(4 + t),
        // with c = exp(−(1 + x²)/(2ℓ²)) and t = exp(−2x²/ℓ²).
        var s = Math.ScaleB(1, 1020);
        var slope = Math.BitDecrement(Math.ScaleB(1, 1023));
        var extra = 5.5 * s;
        var query = Row(1, 0);
        double Variance(double x, double linear)
        {
            var kernel = Kernels.Linear(slope) + Kernels.Linear(linear) + Kernels.Constant(s)
                + Kernels.SquaredExponential(s, Math.ScaleB(1, lengthPower));
            var train = Tensor.Create(new double[] { 0, x, 0, -x }, [2, 2]);
            return GaussianProcess.Exact(kernel, s)
                .Fit(train, [0, 0], cancellationToken: TestContext.Current.CancellationToken)
                .PredictObservations(query).Variance[0];
        }

        // At x = 3/4 the query is closer to each row than they are to each
        // other, so c > t. At x = 1/2 the training term dominates instead.
        Assert.Equal(double.MaxValue, Variance(0.75, Math.BitDecrement(extra)));
        Assert.Throws<OverflowException>(() => Variance(0.75, Math.BitIncrement(extra)));
        Assert.Throws<OverflowException>(() => Variance(0.5, extra));
        Assert.Equal(double.MaxValue, Variance(0.75, extra));
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void TheLargerTrainingTailCanBeOutweighedByTheQueryTerms(int gap, bool finite)
    {
        // In the symmetric example above, choose x so t/c ≈ exp(gap).
        // Both t and c are omitted. The reduction exceeds s/2 iff 8c + 4c² > t.
        var s = Math.ScaleB(1, 1020);
        var x = Math.Sqrt((1 - Math.ScaleB(gap, -15)) / 3);
        var kernel = Kernels.Linear(Math.BitDecrement(Math.ScaleB(1, 1023))) + Kernels.Linear(5.5 * s)
            + Kernels.Constant(s) + Kernels.SquaredExponential(s, Math.ScaleB(1, -8));
        var train = Tensor.Create(new double[] { 0, x, 0, -x }, [2, 2]);
        var model = GaussianProcess.Exact(kernel, s)
            .Fit(train, [0, 0], cancellationToken: TestContext.Current.CancellationToken);
        if (finite)
        {
            Assert.Equal(double.MaxValue, model.PredictObservations(Row(1, 0)).Variance[0]);
        }
        else
        {
            Assert.Throws<OverflowException>(() => model.PredictObservations(Row(1, 0)));
        }
    }

    [Theory]
    [InlineData(-8, 1)]
    [InlineData(-8, -1)]
    [InlineData(-1074, 1)]
    [InlineData(-1074, -1)]
    public void ExponentialTailMovesTheSignedMeanInsideTheOverflowMidpoint(int lengthPower, int sign)
    {
        // At q the exponential term opposes the linear term. At −q it
        // increases the magnitude of the mean.
        var s = Math.ScaleB(1, 1019);
        var kernel = Kernels.Linear(3 * s) + Kernels.SquaredExponential(s, Math.ScaleB(1, lengthPower));
        var model = GaussianProcess.Exact(kernel, 0)
            .Fit(Row(-1), [sign * Response], cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(-sign * Math.BitDecrement(double.MaxValue), model.Predict(Row(Math.BitDecrement(Query)))[0]);
        Assert.Throws<OverflowException>(() => model.Predict(Row(Math.BitIncrement(Query))));
        Assert.Throws<OverflowException>(() => model.Predict(Row(-Query)));

        var query = Row(Query);
        var expected = -sign * double.MaxValue;
        Assert.Equal(expected, model.Predict(query)[0]);
        Assert.Equal(expected, model.PredictLatent(query).Mean[0]);
        Assert.Equal(expected, model.PredictObservations(query).Mean[0]);
        Assert.Equal(expected, model.PredictJointLatent(query).Mean[0]);
    }

    [Theory]
    [InlineData(-8)]
    [InlineData(-1074)]
    public void AZeroWeightOnTheClosestPairDoesNotDiscardTheLeadingMeanCorrection(int lengthPower)
    {
        // Only row one has a nonzero retained weight. The leading query correction
        // has squared distance (1 + q)² ≈ 13.44. The training correlation enters
        // through its square, with effective distance 2(1 + x²), either 10 or 20.
        var s = Math.ScaleB(1, 1019);
        var kernel = Kernels.Linear(3 * s) + Kernels.SquaredExponential(s, Math.ScaleB(1, lengthPower));
        var estimator = GaussianProcess.Exact(kernel, 0);
        double Mean(double x)
        {
            var train = Tensor.Create(new double[] { -1, 0, 0, x }, [2, 2]);
            return estimator.Fit(train, [Response, 0], cancellationToken: TestContext.Current.CancellationToken)
                .Predict(Row(Query, 0))[0];
        }

        Assert.Throws<OverflowException>(() => Mean(2));
        Assert.Equal(-double.MaxValue, Mean(3));
    }

    [Theory]
    [InlineData(-8)]
    [InlineData(-1074)]
    public void TrainingCovarianceCanMoveTheMeanInsideTheOverflowMidpoint(int lengthPower)
    {
        // For rows (−1, ±x) and query (−q, 0) the mean is y(3q + 2c)/(4 + t).
        // The query term c dominates at x = 1. The training term t dominates
        // at x = 1/2 because the two training rows are then closer together.
        var s = Math.ScaleB(1, 1019);
        var kernel = Kernels.Linear(3 * s) + Kernels.SquaredExponential(2 * s, Math.ScaleB(1, lengthPower));
        var estimator = GaussianProcess.Exact(kernel, 0);
        double Mean(double x)
        {
            var train = Tensor.Create(new double[] { -1, x, -1, -x }, [2, 2]);
            return estimator.Fit(train, [Response, Response], cancellationToken: TestContext.Current.CancellationToken)
                .Predict(Row(-Query, 0))[0];
        }

        Assert.Throws<OverflowException>(() => Mean(1));
        Assert.Equal(double.MaxValue, Mean(0.5));
    }

    private static Tensor<double> Row(params double[] values) => Tensor.Create(values, [1, values.Length]);
}
