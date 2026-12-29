// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

public sealed class RidgeBlockIntegrationTests
{
    [Theory]
    [InlineData(false, 3.0 / 7)]
    [InlineData(true, 3.0 / 13)]
    public void OpposingLargeSlopesPreserveTheInterceptThatCouplesThem(bool penalizeIntercept, double intercept)
    {
        var features = Tensor.Create(new double[] { 0, 0, 1, 0, 0, 1 }, [3, 2]);
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, [1, 1e40, -1e40],
            cancellationToken: TestContext.Current.CancellationToken);

        // 3w₁ + b = 1e40 and 3w₂ + b = −1e40. Thus w₁ + w₂ = −2b/3,
        // although both slopes round to values of equal magnitude.
        Assert.Equal(intercept, model.Intercept);
        var queries = Tensor.Create(new double[] { 0, 0, 1, 1 }, [2, 2]);
        var predictions = model.Predict(queries);
        Assert.Equal(intercept, predictions[0]);
        Assert.Equal(intercept / 3, predictions[1], 1e-16);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void DependentColumnsRetainANonzeroResponseCross(bool penalizeIntercept, bool oneUlp)
    {
        // The third column equals the first plus twice the second. The
        // penalty resolves this dependency even though the QR pivot is tiny.
        const double a = 1e13;
        var features = Tensor.Create(new double[]
        {
            -a, 0, -a,
            0, -a, -2 * a,
            a, 0, a,
            0, a, 2 * a,
        }, [4, 3]);
        var y = oneUlp ? double.BitIncrement(1) : 3;
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, [1, 2, y, 2],
            cancellationToken: TestContext.Current.CancellationToken);

        // For z = 1/a² the normal equations give a w = (y−1)/2 times
        // [5+z, −2, 1+z] / ((1+z)(6+z)). Extrapolate to expose a one-ulp change.
        var z = 1 / (a * a);
        var scale = 2 * a / (y - 1);
        var queries = Tensor.Create(new double[] { scale, 0, 0, 0, scale, 0, 0, 0, scale }, [3, 3]);
        var predictions = model.Predict(queries);
        var intercept = (5 + y) / (penalizeIntercept ? 6 : 4);
        Assert.Equal(intercept, model.Intercept, 1e-15);
        double[] effects = [5 + z, -2, 1 + z];
        for (var i = 0; i < effects.Length; i++)
        {
            var expected = effects[i] / ((1 + z) * (6 + z));
            Assert.Equal(expected, scale * model.Slopes[i], 1e-15);
            Assert.Equal(intercept + expected, predictions[i], 1e-15);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AConstantSolutionStillRequiresANumericallySolvableDesign(bool penalizeIntercept)
    {
        var features = Tensor.Create(new double[] { -1, 0, -1, 0, -1, -2, 1, 0, 1, 0, 1, 2 }, [4, 3]);
        var estimator = Regressors.Ridge(double.Epsilon, penalizeIntercept);
        Assert.Throws<InvalidOperationException>(() => estimator.Fit(features, [1, 2, 1, 2],
            cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(32, 0)]
    [InlineData(32, 32)]
    [InlineData(64, 0)]
    [InlineData(64, 32)]
    public void WideBlockRetainsAnEffectThatCancelsAtLargeQueryValues(int size, int exponent)
    {
        var scale = Math.ScaleB(1, exponent);
        var n = 2 * (size + 2);
        var features = Tensor.Create(new double[n * (size + 1)], [n, size + 1]);
        var targets = new double[n];
        for (var j = 0; j <= size; j++)
        {
            features[2 * j, j] = -1;
            features[2 * j + 1, j] = 1;
            if (j > 0)
            {
                features[n - 2, j] = -scale;
                features[n - 1, j] = scale;
            }
        }

        targets[0] = -1e40;
        targets[1] = 1e40;
        targets[2] = -1;
        targets[3] = 1;
        var model = Regressors.Ridge(2).Fit(features, targets, cancellationToken: TestContext.Current.CancellationToken);

        // The small system is (2I + scale² 11ᵀ) w = e₁. At scale 2³² the
        // diagonal adjustment disappears in double precision.
        var denominator = 2 + size * scale * scale;
        var b = scale * scale / (2 * denominator);
        Assert.Equal(0.5 - b, model.Slopes[1]);
        for (var j = 2; j <= size; j++)
        {
            Assert.Equal(-b, model.Slopes[j]);
        }

        var query = Tensor.Create(new double[size + 1], [1, size + 1]);
        query[0, 1] = Math.ScaleB(1, 1016);
        query[0, 2] = (size - 1) * query[0, 1];
        Assert.Equal(query[0, 1] / denominator, model.Predict(query)[0], query[0, 1] / denominator * 1e-14);
        if (scale == 1)
        {
            query[0, 2] = (size + 1) * query[0, 1];
            Assert.Equal(0, model.Predict(query)[0]);
        }
    }

    [Theory]
    [InlineData(false, -10, 0)]
    [InlineData(true, -2, -4)]
    public void ShiftedBlockRestoresProportionalSlopesAndTheConstantEffect(
        bool penalizeIntercept, double intercept, double constantSlope)
    {
        // Columns [u, 2x, 2, z, −3x]. Only u carries the large effect.
        // x and z have means 1 and −1 and centered cross product 2.
        var features = Tensor.Create(new double[]
        {
            -1, 2, 2, -1, -3,
             1, 2, 2, -1, -3,
             0, 0, 2, -1,  0,
             0, 4, 2, -1, -6,
             0, 2, 2, -2, -3,
             0, 2, 2,  0, -3,
             0, 0, 2, -2,  0,
             0, 4, 2,  0, -6,
             0, 2, 2, -1, -3,
        }, [9, 5]);

        // Construct y from 5e39 u + 13x + 3z − 10. The residuals satisfy
        // Xᵀe = 2w and sum to twice the intercept if penalized, zero otherwise.
        double[] targets = penalizeIntercept
            ? [-1e40, 1e40, -16, 16, -4, 4, -16, 16, -4]
            : [-1e40, 1e40, -14, 14, -6, 6, -16, 16, 0];
        var model = Regressors.Ridge(2, penalizeIntercept).Fit(features, targets,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(intercept, model.Intercept);
        Assert.Equal(5e39, model.Slopes[0], 5e25);
        Assert.Equal<double[]>([2, constantSlope, 3, -3], model.Slopes[1..].ToArray());

        // Score the two proportional features separately. Their products in
        // the first query cancel even though each exceeds the double range.
        var t = Math.ScaleB(1, 1022);
        var queries = Tensor.Create(new double[] { 0, 3 * t, 2, 1, 2 * t, 0, 1, 2, 2, 1 }, [2, 5]);
        Assert.Equal<double[]>([-7, -5], model.Predict(queries));
    }
}
