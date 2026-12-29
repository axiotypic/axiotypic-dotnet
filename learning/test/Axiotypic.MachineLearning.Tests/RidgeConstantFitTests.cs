// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class RidgeConstantFitTests
{
    [Theory]
    [InlineData(false, 1.5)]
    [InlineData(true, 1)]
    public void DependentCenteredColumnsHaveExactlyZeroSlopes(bool penalizeIntercept, double intercept)
    {
        const double a = 1e13;
        double[] data =
        [
            -a,  0,     -a,
             0, -a, -2 * a,
             a,  0,      a,
             0,  a,  2 * a,
        ];
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(Tensor.Create(data, [4, 3]), [1, 2, 1, 2],
            cancellationToken: TestContext.Current.CancellationToken);

        // x₃ = x₁ + 2x₂, so a large error in the slopes can go unnoticed
        // on every training row. Score the first column on its own.
        Assert.Equal(intercept, model.Intercept);
        Assert.Equal<double[]>([0, 0, 0], model.Slopes.ToArray());
        Assert.Equal(intercept, model.Predict(Tensor.Create(new double[] { a, 0, 0 }, [1, 3]))[0]);
    }

    [Fact]
    public void FreeInterceptCancelsTheOffsetOfAnAffinelyDependentColumn()
    {
        const double a = 1e13;
        double[] columns = [-a, 0, a, 0, -a, a, 3 * a, a];
        var features = new ReadOnlyTensorSpan<double>(columns, [4, 2], [1, 4]);
        var model = Regressors.Ridge(2).FitSpan(features, [1, 2, 1, 2],
            cancellationToken: TestContext.Current.CancellationToken);

        // The raw product of 2x + a with y sums to 6a. Its centered product is zero.
        Assert.Equal(1.5, model.Intercept);
        Assert.Equal<double[]>([0, 0], model.Slopes.ToArray());
        Assert.Equal(1.5, model.Predict(Tensor.Create(new double[] { a, 0 }, [1, 2]))[0]);
    }

    [Theory]
    [InlineData(false, 5, 0)]
    [InlineData(true, 1, 2)]
    public void ShiftedCopiesLeaveTheConstantEffectIntact(bool penalizeIntercept, double intercept, double slope)
    {
        // Columns x, 2 and −2x. The residual about 5 is orthogonal to x and
        // sums to twice the intercept when penalized, zero otherwise.
        double[] targets = penalizeIntercept ? [7, 5, 5] : [6, 3, 6];
        var data = Tensor.Create(new double[] { 0, 2, 0, 1, 2, -2, 2, 2, -4 }, [3, 3]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(data, targets,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(intercept, model.Intercept);
        Assert.Equal<double[]>([0, slope, 0], model.Slopes.ToArray());
        var queries = Tensor.Create(new double[] { 1, 2, 3, 1, 0, 3 }, [2, 3]);
        Assert.Equal<double[]>([5, intercept], model.Predict(queries));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConstantFeaturesNeedNoWorkingMemoryPerRow(bool penalizeIntercept)
    {
        // No other test uses as many rows, so a pool of arrays has none of this size to reuse.
        const int rows = 1_100_000;
        var features = Tensor.CreateFromShape<double>([rows, 1]);
        var targets = new double[rows];
        features.Fill(1);
        targets.AsSpan().Fill(1);
        var regressor = Regressors.Ridge(1, penalizeIntercept);
        regressor.Fit(Tensor.Create(new double[] { 1, 1 }, [2, 1]), [1, 1],
            cancellationToken: TestContext.Current.CancellationToken);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var model = regressor.Fit(features, targets, cancellationToken: TestContext.Current.CancellationToken);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100_000);

        // A penalized intercept shares the effect equally with the constant feature.
        var effect = rows / (2.0 * rows + 1);
        Assert.Equal(penalizeIntercept ? effect : 1, model.Intercept);
        Assert.Equal(penalizeIntercept ? effect : 0, model.Slopes[0]);
    }

    [Theory]
    [InlineData(false, 1e20)]
    [InlineData(true, 1e20)]
    [InlineData(false, double.MaxValue)]
    [InlineData(true, double.MaxValue)]
    public void ProductsCanCancelAfterRoundingLossOrOverflow(bool penalizeIntercept, double large)
    {
        // Summing the first column's products in row order loses −a or
        // overflows. The two pairs of opposite rows cancel exactly.
        const double a = 1e13;
        double[] columns = [-a, -a, a, a, 0, -a, 0, a, -a, -3 * a, a, 3 * a];
        var features = new ReadOnlyTensorSpan<double>(columns, [4, 3], [1, 4]);
        var model = Regressors.Ridge(2, penalizeIntercept).FitSpan(features, [large, 1, large, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(large / (penalizeIntercept ? 3 : 2), model.Intercept);
        Assert.Equal<double[]>([0, 0, 0], model.Slopes.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AOneBitDifferenceInTheLastCrossRetainsItsEffect(bool penalizeIntercept)
    {
        double[] columns = [-1, 0, 1, 0, 0, -1, 0, 1];
        var features = new ReadOnlyTensorSpan<double>(columns, [4, 2], [1, 4]);
        var model = Regressors.Ridge(2, penalizeIntercept).FitSpan(features, [1, 1, 1, double.BitIncrement(1)],
            cancellationToken: TestContext.Current.CancellationToken);

        // The second column's product sums to 2⁻⁵². Its squared norm plus
        // penalty is four, giving a unit effect at 2⁵⁴.
        Assert.Equal<double[]>([0, Math.ScaleB(1, -54)], model.Slopes.ToArray());
        var query = Tensor.Create(new double[] { 0, Math.ScaleB(1, 54) }, [1, 2]);
        Assert.Equal(model.Intercept + 1, model.Predict(query)[0]);
    }
}
