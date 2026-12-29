// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class RidgeSlopeTests
{
    [Theory]
    [InlineData(false, 0, 1, 2, 3)]
    [InlineData(true, 0, 1, 2, 3)]
    [InlineData(false, 1, 3, 0, 2)]
    [InlineData(true, 3, 2, 0, 1)]
    public void LargeSlopeLeavesAnIndependentSmallSlopeIntact(bool penalizeIntercept, int i, int j, int k, int l)
    {
        double[] x = [-1, 0, 1, 0];
        double[] z = [0, -1, 0, 1];
        double[] y = [-1e40, -1, 1e40, 1];
        double[] data = [x[i], z[i], x[j], z[j], x[k], z[k], x[l], z[l]];
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(Tensor.Create(data, [4, 2]), [y[i], y[j], y[k], y[l]],
            cancellationToken: TestContext.Current.CancellationToken);

        // Both columns sum to zero and XᵀX = 2I, so each slope is halved.
        Assert.Equal(0, model.Intercept);
        Assert.Equal(5e39, model.Slopes[0], 5e25);
        Assert.Equal(0.5, model.Slopes[1]);
        Assert.Equal(0.5, model.Predict(Tensor.Create(new double[] { 0, 1 }, [1, 2]))[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SignedCopiesAndZeroEffectsCanPrecedeTheLargeSlope(bool penalizeIntercept)
    {
        double[] columns =
        [
            0, 1, 0, -1, 0, 0,
            0, 0, 0, 0, -1, 1,
            -1, 0, 1, 0, 0, 0,
            0, -1, 0, 1, 0, 0,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [6, 4], [1, 6]);
        var model = Regressors.Ridge(2, penalizeIntercept).FitSpan(features, [-1e40, -1, 1e40, 1, 0, 0],
            cancellationToken: TestContext.Current.CancellationToken);

        // The two signed copies share a group slope of 2 / (2 + 2/2).
        Assert.Equal(-1.0 / 3, model.Slopes[0]);
        Assert.Equal(0, model.Slopes[1]);
        Assert.Equal(1.0 / 3, model.Slopes[3]);
        var queries = Tensor.Create(new double[] { 1, 1e40, 0, 0, 0, 0, 0, 1 }, [2, 4]);
        Assert.Equal<double[]>([-1.0 / 3, 1.0 / 3], model.Predict(queries));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScoringPreservesASmallEffectWhenItsSlopeUnderflows(bool penalizeIntercept)
    {
        const double large = 1e200;
        const double tiny = 1e-200;
        var data = Tensor.Create(new double[] { -1, 0, 0, -large, 1, 0, 0, large }, [4, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(data, [-1e40, -tiny, 1e40, tiny],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, model.Slopes[1]);
        Assert.Equal(tiny, model.Predict(data)[3]);
    }

    [Theory]
    [InlineData(false, -1, 0.5, 0)]
    [InlineData(true, -2.0 / 15, 11.0 / 30, 1.0 / 15)]
    public void AShiftedSmallColumnAlsoContributesToTheIntercept(
        bool penalizeIntercept, double intercept, double slope, double prediction)
    {
        var data = Tensor.Create(new double[] { -1, 2, 2, 0, 1, 2, 1, 2, 2, 0, 3, 2 }, [4, 3]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(data, [-1e40, -1, 1e40, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        // The first column is orthogonal to both others. With the constant
        // penalized, the remaining equations are 22a + 8w = 0 and 40a + 20w = 2.
        Assert.Equal(intercept, model.Intercept);
        Assert.Equal(slope, model.Slopes[1]);
        Assert.Equal(penalizeIntercept ? 2 * intercept : 0, model.Slopes[2]);
        var query = Tensor.Create(new double[] { 0, 2, 2 }, [1, 3]);
        Assert.Equal(prediction, model.Predict(query)[0], 1e-15);
    }

    [Theory]
    [InlineData(false, 0.5)]
    [InlineData(true, 0.25)]
    public void AShiftedLargeColumnCanLeaveASmallInterceptAndSlope(bool penalizeIntercept, double intercept)
    {
        var data = Tensor.Create(new double[] { 0, 0, 1, -1, 2, 0, 1, 1 }, [4, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(data, [1, -1, 1e40, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        // Subtracting half the first slope equation from the intercept equation
        // leaves 2a = 1 for the free intercept and 4a = 1 for the penalized one.
        Assert.Equal(intercept, model.Intercept);
        Assert.Equal(0.5, model.Slopes[1]);
        var query = Tensor.Create(new double[] { 0, 1 }, [1, 2]);
        Assert.Equal(intercept + 0.5, model.Predict(query)[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALargeInterceptDoesNotHideASmallSlope(bool penalizeIntercept)
    {
        var data = Tensor.Create(new double[] { -1, 0, 0, -1, 1, 0, 0, 1, 0, 0 }, [5, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(data, [-1e40, -1, 1e40, 1, 1e40],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1e40 / (penalizeIntercept ? 7 : 5), model.Intercept);
        Assert.Equal(0.5, model.Slopes[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnIndependentSlopeDoesNotChangeCoupledSlopes(bool penalizeIntercept)
    {
        const double a = 1e10;
        double[] columns =
        [
            -1, 0, 1, 0, 0, 0,
            -1, -1, 1, 1, 0, 0,
            0, 0, 0, 0, -1, 1,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [6, 3], [1, 6]);
        var model = Regressors.Ridge(2, penalizeIntercept).FitSpan(features, [-2 * a, a - 5, 2 * a, 5 - a, -1, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        // The first two slopes solve 4u + 2v = 4a and 2u + 6v = 2a + 10.
        Assert.Equal(a - 1, model.Slopes[0], 1e-5);
        Assert.Equal(2, model.Slopes[1], 1e-5);
        Assert.Equal(0.5, model.Slopes[2]);
    }

    [Fact]
    public void RefiningACenteredColumnPreservesTheOriginOfCoupledColumns()
    {
        var offset = Math.ScaleB(1, 48);
        var tiny = Math.ScaleB(1, -40);
        double[] columns =
        [
            offset - 1, offset - 1, offset + 1, offset + 1,
            offset - 1, offset, offset + 1, offset,
            -1, 1, -1, 1,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [4, 3], [1, 4]);
        var model = Regressors.Ridge(2).FitSpan(features, [1, 2, 3, 2 + tiny],
            cancellationToken: TestContext.Current.CancellationToken);

        // At the means of the coupled columns only the target mean and
        // the independent column's contribution remain.
        Assert.Equal(tiny / 6, model.Slopes[2]);
        var query = Tensor.Create(new double[] { offset, offset, 6 / tiny }, [1, 3]);
        Assert.Equal(3 + tiny / 4, model.Predict(query)[0], 1e-14);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RawOrthogonalityCanBeLostWhenFittingAnIntercept(bool penalizeIntercept)
    {
        const double a = 1e10;
        var data = Tensor.Create(new double[] { 1, 0, 0, 1, 0, 0 }, [3, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(data, [3 * a, 3, -2 * a - 2],
            cancellationToken: TestContext.Current.CancellationToken);

        // The columns have disjoint support but are coupled through the intercept.
        Assert.Equal(0, model.Intercept, 1e-5);
        Assert.Equal(a, model.Slopes[0], 1e-5);
        Assert.Equal(1, model.Slopes[1], 1e-5);
    }
}
