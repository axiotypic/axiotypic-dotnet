// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class RidgeCancellationTests
{
    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 1)]
    [InlineData(false, false, -1)]
    [InlineData(true, true, -1)]
    public void OpposingLargeEffectsPreserveSmallTrainingPredictions(
        bool penalizeIntercept, bool reverse, double target)
    {
        var a = Math.ScaleB(1, 100);
        double[] data = [-1, 0, 1, 0, 0, -1, 0, 1, -1, 3, 1, -3];
        double[] targets = [-3 * a, 3 * a, -a, a, target, 1];
        if (reverse)
        {
            // Reversing the flat array reverses both rows and columns.
            Array.Reverse(data);
            Array.Reverse(targets);
        }

        var features = Tensor.Create(data, [6, 2]);
        var model = Regressors.Ridge(4, penalizeIntercept).Fit(features, targets,
            cancellationToken: TestContext.Current.CancellationToken);

        // For r = (1, −3), the slope matrix is 6I + 2rrᵀ. The first four
        // targets give slopes (a, a/3), orthogonal to r. The last pair adds
        // (1 − target)r/26, too small to change either rounded slope.
        var intercept = (target + 1) / (penalizeIntercept ? 10 : 6);
        var effect = (1 - target) * 10 / 26;
        Assert.Equal(intercept, model.Intercept);
        Assert.Equal(a, model.Slopes[reverse ? 1 : 0]);
        Assert.Equal(a / 3, model.Slopes[reverse ? 0 : 1]);
        var predictions = model.Predict(features);
        Assert.Equal(intercept - effect, predictions[reverse ? 1 : 4]);
        Assert.Equal(intercept + effect, predictions[reverse ? 0 : 5]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SubnormalSlopesPreserveCancellationOnLargeRows(bool penalizeIntercept)
    {
        var s = Math.ScaleB(1, 500);
        var a = Math.ScaleB(1, -560);
        var t = Math.ScaleB(a, -100);
        var features = Tensor.Create(new double[] { -s, 0, s, 0, 0, -s, 0, s, -s, 3 * s, s, -3 * s }, [6, 2]);
        var model = Regressors.Ridge(4 * s * s, penalizeIntercept).Fit(features, [-3 * a, 3 * a, -a, a, -t, t],
            cancellationToken: TestContext.Current.CancellationToken);

        // Scaling X and √λ by s divides both slopes by s. Rounding a/(3s)
        // to a subnormal value hides the cancellation in the last two rows.
        Assert.True(double.IsSubnormal(model.Slopes[1]));
        var predictions = model.Predict(features);
        Assert.Equal(-10 * t / 13, predictions[4]);
        Assert.Equal(10 * t / 13, predictions[5]);
    }

    [Theory]
    [InlineData(false, 13)]
    [InlineData(true, 25)]
    public void CancellationWithTheInterceptIncludesAnIndependentShiftedColumn(bool penalizeIntercept, double m)
    {
        var a = Math.ScaleB(1, 100);
        double[] columns = [-1, 1, 0, 0, 0, 0, 0, 1, 1, 0];
        var features = new ReadOnlyTensorSpan<double>(columns, [5, 2], [1, 5]);
        var model = Regressors.Ridge(4, penalizeIntercept).FitSpan(features, [-6 * a, 6 * a, m * a, 0, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        // The first slope is 2a and is independent of the second. Eliminating
        // the second slope gives m b = 2m a + 3 for intercept b. Its correction
        // survives at (−1, 0) even though the second feature is absent there.
        var query = Tensor.Create(new double[] { -1, 0 }, [1, 2]);
        Assert.Equal(3 / m, model.Predict(query)[0]);
    }

    [Theory]
    [InlineData(0, false, 0)]
    [InlineData(0, true, 0)]
    [InlineData(1, false, 0)]
    [InlineData(1, true, 0)]
    [InlineData(262145, false, 35)]
    public void LargeColumnMeansCancelWhenRecoveringTheFreeIntercept(double shift, bool reverse, int exponent)
    {
        var a = Math.ScaleB(1, 51);
        var b = 3 * a + shift;
        // With d = 2³⁵ the intercept exceeds the target-relative threshold
        // and no training row cancels enough to trigger refinement on its own.
        var d = Math.ScaleB(1, exponent);
        double[] data = [a - d, b, a + d, b, a, b - d, a, b + d];
        double[] targets = [-3 * d, 3 * d, d, -d];
        if (reverse)
        {
            Array.Reverse(data);
            Array.Reverse(targets);
        }

        var model = Regressors.Ridge(4 * d * d).Fit(Tensor.Create(data, [4, 2]), targets,
            cancellationToken: TestContext.Current.CancellationToken);

        // Centering gives XᵀX = 2d²I and Xᵀy = d²(6, −2). The mean response
        // is zero, so the intercept is b/3 − a = shift/3.
        Assert.Equal(1, model.Slopes[reverse ? 1 : 0]);
        Assert.Equal(-1.0 / 3, model.Slopes[reverse ? 0 : 1]);
        Assert.Equal(shift / 3, model.Intercept);
        double[] queries = reverse ? [0, 0, b, a] : [0, 0, a, b];
        Assert.Equal<double[]>([shift / 3, 0], model.Predict(Tensor.Create(queries, [2, 2])));
    }
}
