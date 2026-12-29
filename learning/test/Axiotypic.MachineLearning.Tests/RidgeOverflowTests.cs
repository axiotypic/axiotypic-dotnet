// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class RidgeOverflowTests
{
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(2, 1)]
    [InlineData(1, 1)]
    [InlineData(2, -1)]
    [InlineData(1, -1)]
    public void WideBlockRoundsOverflowTiesIndependentlyOfColumnOrder(int column, double sign)
    {
        var model = FitWideBlock(mean: 0);

        // The first two terms give ±MaxValue. The third adds half an ulp
        // at the overflow midpoint, which rounds away from the finite range.
        var query = Tensor.Create(new double[model.FeatureCount], [1, model.FeatureCount]);
        query[0, 0] = sign * double.MaxValue;
        query[0, column] = -query[0, 0];
        var offset = Math.ScaleB(66, 970);
        query[0, 4] = -sign * double.BitDecrement(offset);
        Assert.Equal(sign * double.MaxValue, model.Predict(query)[0]);
        query[0, 4] = -sign * offset;
        Assert.Throws<OverflowException>(() => model.Predict(query));
        query[0, 4] = -sign * double.BitIncrement(offset);
        Assert.Throws<OverflowException>(() => model.Predict(query));
    }

    [Fact]
    public void DeferredWideBlockRoundsSubnormalTiesToEven()
    {
        // Adding one to every target defers the wide solve until prediction.
        // The fifth slope cancels the intercept, leaving 0.5 and 1.5 subnormal units.
        var model = FitWideBlock(mean: 1);
        var query = Tensor.Create(new double[2 * model.FeatureCount], [2, model.FeatureCount]);
        query[0, 4] = query[1, 4] = 66;
        query[0, 2] = -33 * double.Epsilon;
        query[1, 2] = -99 * double.Epsilon;
        Assert.Equal<double[]>([0, 2 * double.Epsilon], model.Predict(query));
    }

    [Theory]
    [InlineData(33, 32, 0)]
    [InlineData(99, 98, -2)]
    public void WideBlockSlopesAgreeWithUnitQueriesAtSubnormalTies(double scale, double first, double rest)
    {
        var model = FitWideBlock(mean: 0, scale: scale * double.Epsilon);
        var queries = Tensor.Create(new double[2 * model.FeatureCount], [2, model.FeatureCount]);
        queries[0, 0] = 1;
        queries[1, 2] = 1;
        Assert.Equal<double[]>([first * double.Epsilon, rest * double.Epsilon], model.Predict(queries));
        Assert.Equal(first * double.Epsilon, model.Slopes[0]);
        foreach (var slope in model.Slopes[1..])
        {
            Assert.Equal(rest * double.Epsilon, slope);
        }
    }

    [Theory]
    [InlineData(33, 0)]
    [InlineData(99, 2)]
    public void ShiftedWideBlockRoundsTiesAtTheOrigin(double shift, double units)
    {
        // The slope on the shifted column is −ε/66, so the origin is at
        // a midpoint even when every input is zero.
        var model = FitWideBlock(mean: 0, scale: double.Epsilon, shift: shift);
        var origin = Tensor.Create(new double[model.FeatureCount], [1, model.FeatureCount]);
        Assert.Equal(units * double.Epsilon, model.Predict(origin)[0]);
        Assert.Equal(units * double.Epsilon, model.Intercept);
    }

    private static RidgeRegressionModel FitWideBlock(double mean, double scale = 1, double shift = 0)
    {
        const int width = 64;
        const int rows = 2 * (width + 1);
        var features = Tensor.Create(new double[rows * width], [rows, width]);
        var targets = new double[rows];
        for (var j = 0; j < width; j++)
        {
            features[2 * j, j] = 1;
            features[2 * j + 1, j] = -1;
            features[rows - 2, j] = 1;
            features[rows - 1, j] = -1;
        }

        for (var i = 0; i < rows; i++)
        {
            features[i, 2] += shift;
        }

        // At unit scale (2I + 11ᵀ) w = 2e₀ gives w₀ = 65/66 and all other slopes −1/66.
        Array.Fill(targets, mean);
        targets[0] += 2 * scale;
        targets[1] -= 2 * scale;
        return Regressors.Ridge(2).Fit(features, targets, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AdjacentTargetsStraddleTheSlopeOverflowBoundary(bool penalizeIntercept)
    {
        var features = Tensor.Create(new double[] { -0.125, 0.125 }, [2, 1]);
        var estimator = Regressors.Ridge(0.03125, penalizeIntercept);
        var a = Math.ScaleB(1, 1023);
        var token = TestContext.Current.CancellationToken;

        // The column is centered, so w = (y₂ / 8) / (2 / 64 + 1 / 32) = 2y₂.
        // QR can return double.MaxValue even for the exact slope 2¹⁰²⁴.
        Assert.Throws<OverflowException>(() => estimator.Fit(features, [0, a], cancellationToken: token));
        Assert.Throws<OverflowException>(() => estimator.Fit(features, [0, -a], cancellationToken: token));
        var finite = estimator.Fit(features, [0, double.BitDecrement(a)], cancellationToken: token);
        Assert.Equal(double.MaxValue, finite.Slopes[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGroupSlopeAtTheOverflowBoundarySplitsIntoFiniteSlopes(bool penalizeIntercept)
    {
        // The opposite columns halve the effective penalty to 1/32.
        // Their total slope on the first column is 2¹⁰²⁴.
        var features = Tensor.Create(new double[] { -0.125, 0.125, 0.125, -0.125 }, [2, 2]);
        var a = Math.ScaleB(1, 1023);
        var model = Regressors.Ridge(0.0625, penalizeIntercept).Fit(features, [0, a],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal<double[]>([a, -a], model.Slopes.ToArray());
    }

    [Theory]
    [InlineData(false, 49, 15)]
    [InlineData(true, 61, 11)]
    public void AdjacentTargetsStraddleTheInterceptOverflowBoundary(bool penalizeIntercept, double first, double second)
    {
        var features = Tensor.Create(new double[] { 1, 3 }, [2, 1]);
        var estimator = Regressors.Ridge(0.125, penalizeIntercept);
        var a = Math.ScaleB(first, 1018);
        var b = Math.ScaleB(second, 1018);
        var token = TestContext.Current.CancellationToken;

        // In units of 2¹⁰¹⁸ the normal equations give intercept 64 and slope −16.
        // Decreasing y₁ by one ulp decreases the intercept by 49/34 ulps
        // (free) or 392/353 ulps (penalized) at double.MaxValue.
        Assert.Throws<OverflowException>(() => estimator.Fit(features, [a, b], cancellationToken: token));
        var finite = estimator.Fit(features, [double.BitDecrement(a), b], cancellationToken: token);
        Assert.Equal(double.MaxValue, finite.Intercept);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void FiniteSlopesSurviveProvisionalOverflowInEitherRowOrder(bool penalizeIntercept, bool swapPairs)
    {
        var s = Math.ScaleB(1, -500);
        var a = Math.ScaleB(1, 900);
        double[] data = swapPairs ? [0, -8 * s, 0, 8 * s, -1, -s, 1, s] : [-1, -s, 1, s, 0, -8 * s, 0, 8 * s];
        double[] targets = swapPairs ? [-1, 1, -a, a] : [-a, a, -1, 1];
        var features = Tensor.Create(data, [4, 2]);
        var model = Regressors.Ridge(2 * s * s, penalizeIntercept).Fit(features, targets,
            cancellationToken: TestContext.Current.CancellationToken);

        // With u = w₁ and v = s w₂ the equations are (1 + s²)u + v = a
        // and u + 66v = a + 8. Since a s² = 2⁻¹⁰⁰, v rounds to 8/65.
        Assert.Equal(0, model.Intercept);
        Assert.Equal(a, model.Slopes[0]);
        Assert.Equal(8.0 / 65 / s, model.Slopes[1]);
        var query = Tensor.Create(new double[] { 0, s }, [1, 2]);
        Assert.Equal(8.0 / 65, model.Predict(query)[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOverflowingGroupEstimateIsRefinedBeforeSplittingTheSlope(bool penalizeIntercept)
    {
        var s = Math.ScaleB(1, -500);
        var a = Math.ScaleB(1, 900);
        var features = Tensor.Create(new double[]
        {
            -1, -s, -s,
             1,  s,  s,
             0, -8 * s, -8 * s,
             0,  8 * s,  8 * s,
        }, [4, 3]);
        var model = Regressors.Ridge(2 * s * s, penalizeIntercept).Fit(features, [-a, a, -1, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        // The two identical columns share the effect. With v = s w₂ = s w₃
        // the equations become (1 + s²)u + 2v = a and u + 131v = a + 8.
        var slope = 8.0 / 129 / s;
        Assert.Equal<double[]>([a, slope, slope], model.Slopes.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnrepresentableFinalSlopeStillThrows(bool penalizeIntercept)
    {
        var s = Math.ScaleB(1, -500);
        var a = Math.ScaleB(1, 900);
        var features = Tensor.Create(new double[] { -s, s }, [2, 1]);
        var estimator = Regressors.Ridge(2 * s * s, penalizeIntercept);

        // The exact slope is a / (2s) = 2¹³⁹⁹.
        Assert.Throws<OverflowException>(() => estimator.Fit(features, [-a, a],
            cancellationToken: TestContext.Current.CancellationToken));
    }
}
