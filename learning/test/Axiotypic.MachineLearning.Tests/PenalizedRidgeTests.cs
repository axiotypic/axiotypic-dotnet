// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class PenalizedRidgeTests
{
    [Theory]
    [InlineData(1e12)]
    [InlineData(1e13)]
    [InlineData(double.MaxValue)]
    public void EqualConstantFeaturesShareTheEffectEvenAwayFromTheTrainingRows(double a)
    {
        double[] data = [a, a, a, a, a, a];
        var model = Regressors.Ridge(2, penalizeIntercept: true).Fit(Tensor.Create(data, [3, 2]), [1, 2, 3],
            cancellationToken: TestContext.Current.CancellationToken);

        // 6a / (5 + 6a²) rounds to 1/a at these scales.
        var intercept = 1 / a / a;
        Assert.Equal(intercept, model.Intercept, intercept * 1e-14);
        Assert.Equal(1 / a, model.Slopes[0]);
        Assert.Equal(model.Slopes[0], model.Slopes[1]);
        double[] queries = [a, 0, 0, a, a, -a, a, a];
        Assert.Equal<double[]>([1, 1, model.Intercept, 2], model.Predict(Tensor.Create(queries, [4, 2])));
    }

    [Fact]
    public void MixedColumnsUseTheReducedPenaltyAndRecoverTheOriginalOrder()
    {
        double[] columns = [2, 2, 2, 0, 1, 2, -1, -1, -1];
        var features = new ReadOnlyTensorSpan<double>(columns, [3, 3], [1, 3]);
        var model = Regressors.Ridge(2, penalizeIntercept: true).FitSpan(features, [1, 2, 3],
            cancellationToken: TestContext.Current.CancellationToken);

        // For the constant effect b and the middle slope w, (3 + 2/6)b + 3w = 6 and 3b + 7w = 8.
        Assert.Equal(9.0 / 43, model.Intercept, 1e-14);
        Assert.Equal(18.0 / 43, model.Slopes[0], 1e-14);
        Assert.Equal(26.0 / 43, model.Slopes[1], 1e-14);
        Assert.Equal(-9.0 / 43, model.Slopes[2], 1e-14);
        double[] queries = [0, 1, 1, 3, 0, 3];
        var predictions = new double[2];
        model.PredictInto(new ReadOnlyTensorSpan<double>(queries, [2, 3], [1, 2]), predictions);
        Assert.Equal(35.0 / 43, predictions[0], 1e-14);
        Assert.Equal(78.0 / 43, predictions[1], 1e-14);
    }

    [Theory]
    [InlineData(1e13, 1, 1, 0.5)]
    [InlineData(double.MaxValue, 1, 1, 0.5)]
    [InlineData(1e200, 1e200, 1e-200, 1e-200)]
    public void LargeConstantsPreserveTheVaryingEffectEvenWithUnderflowedSlopes(
        double a, double x, double y, double varyingEffect)
    {
        double[] data = [a, -x, a, a, 0, a, a, x, a];
        var model = Regressors.Ridge(2, penalizeIntercept: true).Fit(Tensor.Create(data, [3, 3]), [y, 2 * y, 3 * y],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(y / a, model.Slopes[0], y / a * 1e-14);
        Assert.Equal(varyingEffect / x, model.Slopes[1], varyingEffect / x * 1e-14);
        Assert.Equal(model.Slopes[0], model.Slopes[2]);

        double[] queries = [a, 0, 0, 0, 0, a, 0, x, 0];
        var predictions = model.Predict(Tensor.Create(queries, [3, 3]));
        Assert.Equal(y, predictions[0], y * 1e-14);
        Assert.Equal(y, predictions[1], y * 1e-14);
        Assert.Equal(varyingEffect, predictions[2], y * 1e-14);
    }

    [Fact]
    public void MixedColumnsCanHaveAFiniteInterceptWhenTheCombinedConstantEffectOverflows()
    {
        double[] data = [1, 1, 1, 2];
        var features = Tensor.Create(data, [2, 2]);
        var model = Regressors.Ridge(0.125, penalizeIntercept: true).Fit(features, [double.MaxValue, 0],
            cancellationToken: TestContext.Current.CancellationToken);

        // The intercept and first slope sum to (272/201) × MaxValue.
        Assert.Equal(136.0 / 201, model.Intercept / double.MaxValue, 1e-14);
        Assert.Equal(model.Intercept, model.Slopes[0]);
        Assert.Equal(-120.0 / 201, model.Slopes[1] / double.MaxValue, 1e-14);
        Assert.Equal(152.0 / 201, model.Predict(features)[0] / double.MaxValue, 1e-14);
    }

    [Fact]
    public void ConstantFitDividesAfterCancellationOrOverflowOfTheTargetSum()
    {
        var estimator = Regressors.Ridge(2, penalizeIntercept: true);
        var token = TestContext.Current.CancellationToken;
        var features = Tensor.Create(new double[] { 1, 1, 1 }, [3, 1]);
        var canceled = estimator.Fit(features, [double.MaxValue, 1, -double.MaxValue], cancellationToken: token);
        Assert.Equal(0.125, canceled.Intercept);
        Assert.Equal(0.125, canceled.Slopes[0]);

        var large = double.MaxValue;
        var overflowing = estimator.Fit(features, [large, large, large], cancellationToken: token);
        Assert.Equal(0.375 * large, overflowing.Intercept);
        Assert.Equal(0.75 * large, overflowing.Predict(features)[0]);
    }
}
