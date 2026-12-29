// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class DuplicateRidgeTests
{
    [Theory]
    [InlineData(false, 1, 4.0 / 3)]
    [InlineData(false, -1, 4.0 / 3)]
    [InlineData(false, 2, 4.0 / 3)]
    [InlineData(true, 1, 0.8)]
    [InlineData(true, -1, 0.8)]
    [InlineData(true, 2, 0.8)]
    public void OrthogonalColumnsHaveZeroSlopesEvenWhenScoredSeparately(
        bool penalizeIntercept, double factor, double intercept)
    {
        const double a = 1e13;
        var data = Tensor.Create(new double[] { -a, -factor * a, 0, 0, a, factor * a }, [3, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(data, [1, 2, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal<double[]>([0, 0], model.Slopes.ToArray());
        Assert.Equal(intercept, model.Intercept);
        var queries = Tensor.Create(new double[] { a, 0, 0, factor * a }, [2, 2]);
        Assert.Equal<double[]>([intercept, intercept], model.Predict(queries));
    }

    [Theory]
    [InlineData(false, 1, 2.5, 2.5)]
    [InlineData(false, -1, 2.5, 2.5)]
    [InlineData(false, 2, 2.2, 2.8)]
    [InlineData(true, 1, 1.7, 1.7)]
    [InlineData(true, -1, 1.7, 1.7)]
    [InlineData(true, 2, 1.4, 2.0)]
    public void LargeProportionalColumnsShareANonzeroEffect(
        bool penalizeIntercept, double factor, double first, double second)
    {
        const double a = 1e13;
        var data = Tensor.Create(new double[] { -a, -factor * a, 0, 0, a, factor * a }, [3, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(data, [1, 2, 3],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(a / ((1 + factor * factor) * a * a + 1), model.Slopes[0], 1e-27);
        Assert.Equal(factor * model.Slopes[0], model.Slopes[1]);
        var queries = Tensor.Create(new double[] { a, 0, 0, factor * a }, [2, 2]);
        var predictions = model.Predict(queries);
        Assert.Equal(first, predictions[0], 1e-14);
        Assert.Equal(second, predictions[1], 1e-14);
    }

    [Theory]
    [InlineData(false, 1, 6, 0)]
    [InlineData(false, -1, 6, 0)]
    [InlineData(true, 1, 1, 2)]
    [InlineData(true, -1, 1, 2)]
    public void DistinctGroupsAndConstantsRetainTheirPenaltiesAndColumnOrder(
        bool penalizeIntercept, double sign, double intercept, double constantSlope)
    {
        // y = 6 + 4x − 3z, with three signed copies of x and two of z. Both columns
        // have squared norm four. Their total slopes shrink to 3 and −2.
        double[] columns =
        [
            -1, -1, 1, 1,
            -1, 1, -1, 1,
            2, 2, 2, 2,
            -sign, -sign, sign, sign,
            -sign, sign, -sign, sign,
            -1, -1, 1, 1,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [4, 6], [1, 4]);
        var model = Regressors.Ridge(4, penalizeIntercept).FitSpan(features, [5, -1, 13, 7],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(6, model.FeatureCount);
        Assert.Equal(intercept, model.Intercept, 1e-14);
        Assert.Equal(1, model.Slopes[0], 1e-14);
        Assert.Equal(-1, model.Slopes[1], 1e-14);
        Assert.Equal(constantSlope, model.Slopes[2], 1e-14);
        Assert.Equal(sign * model.Slopes[0], model.Slopes[3]);
        Assert.Equal(sign * model.Slopes[1], model.Slopes[4]);
        Assert.Equal(model.Slopes[0], model.Slopes[5]);
        double[] queries = [2, 0, 3, 0, 0, 4, 0, -2 * sign, 5 * sign, sign, 10, 0];
        var predictions = new double[2];
        model.PredictInto(new ReadOnlyTensorSpan<double>(queries, [2, 6], [1, 2]), predictions);
        Assert.Equal(intercept + 4, predictions[0], 1e-14);
        Assert.Equal(intercept + 4 * constantSlope - 3, predictions[1], 1e-14);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, -1)]
    [InlineData(true, 1)]
    [InlineData(true, -1)]
    public void ScoringRetainsTheEffectOfSlopesThatUnderflow(bool penalizeIntercept, double sign)
    {
        const double a = 1e200;
        var data = Tensor.Create(new double[] { -a, -sign * a, 0, a, sign * a, 0, 0, 0, -a, 0, 0, a }, [4, 3]);
        var model = Regressors.Ridge(1, penalizeIntercept).Fit(data, [-1e-200, 1e-200, -2e-200, 2e-200],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal<double[]>([0, 0, 0], model.Slopes.ToArray());
        var predictions = model.Predict(Tensor.Create(new double[] { a, 0, 0, 0, -sign * a, 0, 0, 0, a }, [3, 3]));
        Assert.Equal(5e-201, predictions[0], 1e-214);
        Assert.Equal(-5e-201, predictions[1], 1e-214);
        Assert.Equal(2e-200, predictions[2], 1e-214);
    }

    [Theory]
    [InlineData(false, 1.0 / 3)]
    [InlineData(true, 1.0 / 5)]
    public void OpposingSlopesPreserveTheSmallInterceptWhenScoredTogether(bool penalizeIntercept, double intercept)
    {
        var data = Tensor.Create(new double[] { 0, -0.0, -1, 1, 1, -1 }, [3, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(data, [1, -1e40, 1e40],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(intercept, model.Intercept);
        Assert.Equal(1e40 / 3, model.Slopes[0]);
        Assert.Equal(-model.Slopes[0], model.Slopes[1]);
        var query = Tensor.Create(new double[] { 1, 1 }, [1, 2]);
        Assert.Equal(intercept, model.Predict(query)[0]);
    }

    [Theory]
    [InlineData(false, 0.5, 0.25)]
    [InlineData(true, 0.5, 4.0 / 17)]
    [InlineData(false, -0.375, 0.25)]
    [InlineData(true, -0.375, 4.0 / 17)]
    public void IndividualSlopesCanBeFiniteWhenTheirAggregateOverflows(
        bool penalizeIntercept, double second, double intercept)
    {
        var scale = Math.ScaleB(1, 1023);
        var data = Tensor.Create(new double[] { -0.5, -second, 0.5, second }, [2, 2]);
        var model = Regressors.Ridge(0.125, penalizeIntercept).Fit(data, [-1.25 * scale, 1.75 * scale],
            cancellationToken: TestContext.Current.CancellationToken);

        var norm = 0.25 + second * second;
        var factor = 3 / (2 * norm + 0.125);
        Assert.Equal(0.5 * factor, model.Slopes[0] / scale, 1e-14);
        Assert.Equal(second * factor, model.Slopes[1] / scale, 1e-14);
        Assert.Equal(intercept + norm * factor, model.Predict(data)[1] / scale, 1e-14);
    }

    [Fact]
    public void ScoringThreeCopiesRetainsTheSolversOriginShift()
    {
        var x = Math.ScaleB(1, 48);
        var data = Tensor.Create(new double[] { x, x, x, x + 3, x + 3, x + 3, x + 6, x + 6, x + 6 }, [3, 3]);
        var model = Regressors.Ridge(6).Fit(data, [1, 2, 3], cancellationToken: TestContext.Current.CancellationToken);

        // The group slope is 6 / (18 + 6/3). Rounding the intercept or
        // averaging the three feature values before scoring can lose the offset.
        var queries = Tensor.Create(new double[] { x, x + 1, x, x, x, x + 11 }, [2, 3]);
        var predictions = model.Predict(queries);
        Assert.Equal(1.2, predictions[0], 1e-14);
        Assert.Equal(2.2, predictions[1], 1e-14);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, -1)]
    [InlineData(true, -1)]
    public void OnlyExactSignedCopiesShareASlopeWithANegligiblePenalty(bool penalizeIntercept, double sign)
    {
        var ridge = Regressors.Ridge(double.Epsilon, penalizeIntercept);
        var token = TestContext.Current.CancellationToken;
        var duplicates = Tensor.Create(new double[] { -1, -sign, 1, sign }, [2, 2]);
        var model = ridge.Fit(duplicates, [1, 3], cancellationToken: token);
        Assert.Equal(2, model.Intercept, 1e-14);
        Assert.Equal(0.5, model.Slopes[0], 1e-14);
        Assert.Equal(sign * model.Slopes[0], model.Slopes[1]);

        duplicates[1, 1] = sign * double.BitIncrement(1);
        Assert.Throws<InvalidOperationException>(() => ridge.Fit(duplicates, [1, 3], cancellationToken: token));
    }
}
