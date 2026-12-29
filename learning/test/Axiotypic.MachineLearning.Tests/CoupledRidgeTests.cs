// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class CoupledRidgeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASmallSlopeSurvivesCouplingToALargeSlope(bool penalizeIntercept)
    {
        const double a = 1e40;
        var features = Tensor.Create(new double[] { -1, -1, 1, 1, 0, -1, 0, 1, 0, -1, 0, 1 }, [6, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, [-2 * a, 2 * a, a, -a, -1, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        // 4u + 2v = 4a and 2u + 8v = 2a + 2 give u = a − 1/7 and v = 2/7.
        Assert.Equal(0, model.Intercept);
        Assert.Equal(a, model.Slopes[0]);
        Assert.Equal(2.0 / 7, model.Slopes[1]);
        Assert.Equal(2.0 / 7, model.Predict(features)[3]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASmallSlopeRefinesAChainOfLargeSlopes(bool penalizeIntercept)
    {
        var a = Math.ScaleB(1, 130);
        double[] columns =
        [
            -1, 1, 0, 0, 0, 0,
            -1, 1, -1, 1, 0, 0,
            0, 0, -1, 1, -1, 1,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [6, 3], [1, 6]);
        var model = Regressors.Ridge(2, penalizeIntercept).FitSpan(features, [-3 * a, 3 * a, -a, a, -1, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        // After subtracting (a, a, 0), the corrections solve 2u + v = 0,
        // u + 3v + w = 0 and v + 3w = 1. Scoring must retain u − v.
        Assert.Equal<double[]>([a, a, 5.0 / 13], model.Slopes.ToArray());
        var query = Tensor.Create(new double[] { 1, -1, 0 }, [1, 3]);
        Assert.Equal(3.0 / 13, model.Predict(query)[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EliminatingTheInterceptLinksDisjointColumns(bool penalizeIntercept)
    {
        var a = Math.ScaleB(1, 130);
        var features = Tensor.Create(new double[] { 1, 0, 0, 1, 0, 0, 0, 0 }, [4, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, [3 * a, 3, -2 * a, -2],
            cancellationToken: TestContext.Current.CancellationToken);

        // The uncentered slopes solve b + 3u = 3a and b + 3v = 3.
        // Both columns sum to one, so they are linked even though b = 0.
        Assert.Equal(0, model.Intercept);
        Assert.Equal<double[]>([a, 1], model.Slopes.ToArray());
        Assert.Equal(1, model.Predict(features)[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShiftedLargeSlopeCancelsTheInterceptWhenScoringASmallSlope(bool penalizeIntercept)
    {
        const double a = 1e40;
        var features = Tensor.Create(new double[] { 0, -1, 2, 1, 1, -1, 1, 1, 1, -1, 1, 1 }, [6, 2]);
        double[] targets = penalizeIntercept ? [-4 * a, 2 * a, 2 * a, -2 * a, -1, 1] : [-2 * a, 2 * a, a, -a, -1, 1];
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, targets,
            cancellationToken: TestContext.Current.CancellationToken);

        // The corrections to (−a, a, 0) are (1, −1, 2)/7 with a free intercept
        // and (3, −4, 11)/40 when penalized. Only those corrections survive at (1, 1).
        Assert.Equal(-a, model.Intercept);
        Assert.Equal(a, model.Slopes[0]);
        Assert.Equal(penalizeIntercept ? 11.0 / 40 : 2.0 / 7, model.Slopes[1]);
        Assert.Equal(penalizeIntercept ? 0.25 : 2.0 / 7, model.Predict(features)[3]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void LargeEffectLeavesAnIndependentPairIntact(bool penalizeIntercept, bool permute)
    {
        double[] data =
        [
            -1, 0, 0,
            0, -1, -1,
            1, 0, 0,
            0, 1, 1,
            0, 0, -1,
            0, 0, 1,
        ];
        double[] targets = [-1e40, -1, 1e40, 1, -1, 1];
        if (permute)
        {
            // Reverse both the row order and the column order.
            Array.Reverse(data);
            Array.Reverse(targets);
        }

        var features = Tensor.Create(data, [6, 3]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, targets,
            cancellationToken: TestContext.Current.CancellationToken);

        // The small effects solve 4u + 2v = 2 and 2u + 6v = 4.
        Assert.Equal(0, model.Intercept);
        Assert.Equal(5e39, model.Slopes[permute ? 2 : 0], 5e25);
        Assert.Equal(0.2, model.Slopes[1]);
        Assert.Equal(0.6, model.Slopes[permute ? 0 : 2]);
        Assert.Equal(0.8, model.Predict(features)[permute ? 2 : 3], 1e-15);

        // Rounding the two slopes before scoring would leave a large residual.
        var scale = Math.ScaleB(1, 120);
        double[] query = permute ? [scale, -3 * scale, 0] : [0, -3 * scale, scale];
        Assert.Equal(0, model.Predict(Tensor.Create(query, [1, 3]))[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneNonzeroRightHandSideCanDriveAnEntireChain(bool penalizeIntercept)
    {
        double[] columns =
        [
            -1, 1, 0, 0, 0, 0, 0, 0,
            0, 0, -1, 1, 0, 0, 0, 0,
            0, 0, -1, 1, -1, 1, 0, 0,
            0, 0, 0, 0, -1, 1, -1, 1,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [8, 4], [1, 8]);
        var model = Regressors.Ridge(2, penalizeIntercept).FitSpan(features, [-1e40, 1e40, 0, 0, 0, 0, -1, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        // Divide by two to get 2u + v = 0, u + 3v + w = 0 and v + 3w = 1.
        Assert.Equal<double[]>([1.0 / 13, -2.0 / 13, 5.0 / 13], model.Slopes[1..].ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APathToALargeEffectKeepsTheWholeChainTogether(bool penalizeIntercept)
    {
        const double a = 1e10;
        double[] columns =
        [
            0, 0, -1, 1, -1, 1, 0, 0, 0, 0,
            -1, 1, -1, 1, 0, 0, 0, 0, 0, 0,
            -1, 1, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, -1, 1, 0, 0,
            0, 0, 0, 0, 0, 0, -1, 1, -1, 1,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [10, 5], [1, 10]);
        double[] targets = [-2 * a - 2, 2 * a + 2, a - 7, 7 - a, -a - 4, a + 4, -1, 1, -1, 1];
        var model = Regressors.Ridge(2, penalizeIntercept).FitSpan(features, targets,
            cancellationToken: TestContext.Current.CancellationToken);

        // The second column couples the first to the third. Dropping that
        // connection would leave a + 9 on the right of the second equation.
        Assert.Equal(3, model.Slopes[0], 1e-5);
        Assert.Equal(2, model.Slopes[1], 1e-5);
        Assert.Equal(a, model.Slopes[2], 1e-5);
        Assert.Equal<double[]>([0.2, 0.6], model.Slopes[3..].ToArray());
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, -1)]
    [InlineData(true, -1)]
    public void OverlappingColumnsCancelOverflowingTargetProducts(bool penalizeIntercept, double sign)
    {
        double[] columns =
        [
            -1, 1, 0, 0, 0, 0,
            2, 2, -2, -2, 0, 0,
            2, 2, 0, 0, -2, -2,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [6, 3], [1, 6]);
        double[] targets = [-double.MaxValue, double.MaxValue, -1, -sign, -2, -2 * sign];
        var model = Regressors.Ridge(8, penalizeIntercept).FitSpan(features, targets,
            cancellationToken: TestContext.Current.CancellationToken);

        // Both columns overlap the large targets. The overflowing terms cancel,
        // leaving 24u + 8v = 4 and 8u + 24v = 8 for like signs. Opposite
        // signs make both right-hand sides zero.
        var scale = (1 + sign) / 2;
        Assert.Equal(scale * (penalizeIntercept ? -3.0 / 7 : -1), model.Intercept);
        Assert.Equal(scale / 16, model.Slopes[1]);
        Assert.Equal(5 * scale / 16, model.Slopes[2]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnderflowedSlopesRetainTheirOpposingEffects(bool penalizeIntercept)
    {
        const double large = 1e200;
        const double tiny = 1e-200;
        double[] columns =
        [
            -1, 1, 0, 0, 0, 0,
            0, 0, -large, large, 0, 0,
            0, 0, -large, large, -large, large,
        ];
        var features = new ReadOnlyTensorSpan<double>(columns, [6, 3], [1, 6]);
        var model = Regressors.Ridge(2, penalizeIntercept).FitSpan(features, [-1e40, 1e40, 0, 0, -tiny, tiny],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal<double[]>([0, 0], model.Slopes[1..].ToArray());
        double[] queries = [0, large, 0, 0, 0, large, 0, large, large];
        Assert.Equal<double[]>([-tiny, tiny, 0], model.Predict(Tensor.Create(queries, [3, 3])));
    }
}
