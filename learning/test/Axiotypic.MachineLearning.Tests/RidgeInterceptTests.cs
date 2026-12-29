// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class RidgeInterceptTests
{
    [Theory]
    [InlineData(false, 0, 1, 2)]
    [InlineData(true, 0, 1, 2)]
    [InlineData(false, 1, 2, 0)]
    [InlineData(true, 2, 0, 1)]
    public void LargeSlopeLeavesTheInterceptIndependentOfRowOrder(bool penalizeIntercept, int i, int j, int k)
    {
        double[] x = [i - 1, j - 1, k - 1];
        double[] y = [1e40, 1, -1e40];
        var features = Tensor.Create(x, [3, 1]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, [y[i], y[j], y[k]],
            cancellationToken: TestContext.Current.CancellationToken);

        // Σx = 0, so only Σy = 1 contributes to the intercept.
        var expected = penalizeIntercept ? 1.0 / 5 : 1.0 / 3;
        Assert.Equal(expected, model.Intercept);
        Assert.Equal(-5e39, model.Slopes[0]);
        Assert.Equal(expected, model.Predict(features)[Array.IndexOf(x, 0.0)]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoncenteredDuplicatesRetainTheSmallInterceptSharedWithAConstant(bool penalizeIntercept)
    {
        double[] data = [0, 2, 0, 1, 2, 1, 2, 2, 2];
        var features = Tensor.Create(data, [3, 3]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, [1, 0, 1e40],
            cancellationToken: TestContext.Current.CancellationToken);

        // With constant effect b and equal slopes w, 3b + 12w = 2e40.
        // Eliminate w from 3b + 6w = 1 + 1e40 (add 2b/5 when penalized).
        var expected = penalizeIntercept ? 2.0 / 19 : 2.0 / 3;
        Assert.Equal(expected, model.Intercept);
        Assert.Equal(penalizeIntercept ? 2 * expected : 0, model.Slopes[1]);
        Assert.Equal(model.Slopes[0], model.Slopes[2]);
        Assert.Equal(penalizeIntercept ? 10.0 / 19 : expected, model.Predict(features)[0]);
        var query = Tensor.Create(new double[] { 1, 0, -1 }, [1, 3]);
        Assert.Equal(expected, model.Predict(query)[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CenteredVaryingColumnsPreserveTheInterceptAndBothSlopes(bool penalizeIntercept)
    {
        double[] columns = [-1, 0, 1, 0, 0, 2, 2, 2, 2, 2, 0, 0, 0, -1, 1];
        var features = new ReadOnlyTensorSpan<double>(columns, [5, 3], [1, 5]);
        var model = Regressors.Ridge(2, penalizeIntercept).FitSpan(features, [1e40, 1, -1e40, 5e39, -5e39],
            cancellationToken: TestContext.Current.CancellationToken);

        // The varying columns each sum to zero. When penalized, the constant
        // effect is five times the intercept, so (5 × 5 + 2) intercept = 1.
        var expected = penalizeIntercept ? 1.0 / 27 : 1.0 / 5;
        Assert.Equal(expected, model.Intercept);
        Assert.Equal(-5e39, model.Slopes[0], 5e25);
        Assert.Equal(penalizeIntercept ? 2 * expected : 0, model.Slopes[1]);
        Assert.Equal(-2.5e39, model.Slopes[2], 2.5e25);
        var queries = Tensor.Create(new double[] { 0, 0, 0, 0, 2, 0 }, [2, 3]);
        Assert.Equal<double[]>([expected, penalizeIntercept ? 5.0 / 27 : expected], model.Predict(queries));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefiningTheInterceptKeepsUnderflowedSlopesInPredictions(bool penalizeIntercept)
    {
        const double large = 1e200;
        const double tiny = 1e-200;
        double[] data = [-large, 0, 0, 0, large, 0, 0, -large, 0, large];
        var features = Tensor.Create(data, [5, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, [tiny, 1e-260, -tiny, -tiny, tiny],
            cancellationToken: TestContext.Current.CancellationToken);

        var expected = 1e-260 / (penalizeIntercept ? 7 : 5);
        Assert.Equal(expected, model.Intercept);
        Assert.Equal<double[]>([0, 0], model.Slopes.ToArray());
        var predictions = model.Predict(features);
        Assert.Equal(expected, predictions[1]);
        Assert.Equal(tiny, predictions[0], tiny * 1e-14);
        Assert.Equal(-tiny, predictions[3], tiny * 1e-14);
    }
}
