// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class ProportionalRidgeTests
{
    [Theory]
    [InlineData(false, 11, -3)]
    [InlineData(true, 11, -3)]
    [InlineData(false, -3, 11)]
    [InlineData(true, -3, 11)]
    public void SignedScalesShareThePenaltyInEitherColumnOrder(bool penalizeIntercept, double first, double second)
    {
        // y = 6 + 131x − 14z. The orthogonal columns x and z have squared norms
        // 52 and 4. Since 11² + 3² = 130, their total slopes shrink to 130 and −1.
        double[] columns =
        [
            -first, -5 * first, first, 5 * first,
            2, 2, 2, 2,
            -1, 1, -1, 1,
            -second, -5 * second, second, 5 * second,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [4, 4], [1, 4]);
        var model = Regressors.Ridge(52, penalizeIntercept).FitSpan(features, [-111, -663, 151, 647],
            cancellationToken: TestContext.Current.CancellationToken);

        var intercept = penalizeIntercept ? 1.0 / 3 : 6;
        Assert.Equal(intercept, model.Intercept, 1e-13);
        Assert.Equal(first, model.Slopes[0], 1e-13);
        Assert.Equal(penalizeIntercept ? 2 * intercept : 0, model.Slopes[1], 1e-13);
        Assert.Equal(-1, model.Slopes[2], 1e-13);
        Assert.Equal(second, model.Slopes[3], 1e-13);
        var queries = Tensor.Create(new double[] { 1, 0, 0, 0, 0, 0, 0, 1 }, [2, 4]);
        var predictions = model.Predict(queries);
        Assert.Equal(intercept + first, predictions[0], 1e-13);
        Assert.Equal(intercept + second, predictions[1], 1e-13);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExactRatioSurvivesLeadingZerosAndANegligiblePenalty(bool penalizeIntercept)
    {
        // Multiplying 55 by the rounded ratio 3/11 misses 15 by one ulp.
        var data = Tensor.Create(new double[] { 0, 0, -11, 3, -55, 15, 11, -3, 55, -15 }, [5, 2]);
        var model = Regressors.Ridge(double.Epsilon, penalizeIntercept).Fit(data, [0, -130, -650, 130, 650],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal<double[]>([11, -3], model.Slopes.ToArray());
        Assert.Equal(0, model.Intercept);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, -600)]
    [InlineData(true, 600)]
    public void EqualRoundedProductsDoNotProveProportionality(bool penalizeIntercept, int exponent)
    {
        // b² rounds to c but differs from it exactly. Scaling the first two
        // rows can also make both products round to zero or to infinity.
        var b = double.BitIncrement(1);
        var c = double.BitIncrement(b);
        var a = Math.ScaleB(1, exponent);
        var data = Tensor.Create(new double[] { -a, -b * a, b * a, c * a, -1, -b, 1, b }, [4, 2]);
        var ridge = Regressors.Ridge(double.Epsilon, penalizeIntercept);
        Assert.Throws<InvalidOperationException>(() => ridge.Fit(data, [1, 2, 3, 4],
            cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScoringKeepsACopyWhoseRelativeScaleUnderflows(bool penalizeIntercept)
    {
        var small = Math.ScaleB(1, -900);
        var large = Math.ScaleB(1, 600);
        var data = Tensor.Create(new double[] { -small, large, small, -large }, [2, 2]);
        var model = Regressors.Ridge(1, penalizeIntercept).Fit(data, [-large, large],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal<double[]>([0, -1], model.Slopes.ToArray());
        var query = Tensor.Create(new double[] { Math.ScaleB(1, 1000), 0 }, [1, 2]);
        Assert.Equal(Math.ScaleB(1, -500), model.Predict(query)[0]);
    }
}
