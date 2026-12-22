// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Reflection;
using Axiotypic.Modelling.Reference;

namespace Axiotypic.Learning;

public sealed class RegressorsTests
{
    [Fact]
    public void OrdinaryLeastSquaresAndRidgeMatchTheSharedReference()
    {
        var x = Column(GaussianExample.X.ToArray());
        var y = GaussianExample.Y.ToArray();
        var query = Column([2]);
        var token = TestContext.Current.CancellationToken;

        var unpenalized = Regressors.OrdinaryLeastSquares().Fit(x, y, cancellationToken: token);
        Assert.Equal(GaussianExample.LeastSquares[0], unpenalized.Intercept, 1e-12);
        Assert.Equal(GaussianExample.LeastSquares[1], unpenalized.Slopes[0], 1e-12);
        Assert.Equal(6, Assert.Single(unpenalized.Predict(query)), 1e-12);

        var ridge = Regressors.Ridge(penalty: 1, penalizeIntercept: true).Fit(x, y, cancellationToken: token);
        Assert.Equal(1, ridge.Penalty);
        Assert.True(ridge.PenalizeIntercept);
        Assert.Equal(GaussianExample.PosteriorMean[0], ridge.Intercept, 1e-12);
        Assert.Equal(GaussianExample.PosteriorMean[1], ridge.Slopes[0], 1e-12);
        Assert.Equal(GaussianExample.MeanAtTwo, Assert.Single(ridge.Predict(query)), 1e-12);
    }

    [Fact]
    public void RidgeUsesTheSuppliedScaleAndLeavesTheInterceptUnpenalizedByDefault()
    {
        var estimator = Regressors.Ridge(3);
        Assert.Equal(3, estimator.Penalty);
        Assert.False(estimator.PenalizeIntercept);
        var y = GaussianExample.Y.ToArray();
        var token = TestContext.Current.CancellationToken;
        var raw = estimator.Fit(Column(GaussianExample.X.ToArray()), y, cancellationToken: token);
        var scale = Math.Sqrt(2.0 / 3);
        var standardized = estimator.Fit(Column([-1 / scale, 0, 1 / scale]), y, cancellationToken: token);

        Assert.Equal(3, raw.Intercept, 1e-12);
        Assert.Equal(3.0 / 5, raw.Slopes[0], 1e-12);
        Assert.Equal(4.2, raw.Predict(Column([2]))[0], 1e-12);
        Assert.Equal(3, standardized.Intercept, 1e-12);
        Assert.Equal(0.5 / scale, standardized.Slopes[0], 1e-12);
        Assert.Equal(4.5, standardized.Predict(Column([2 / scale]))[0], 1e-12);
    }

    [Fact]
    public void RidgeFitsWideDesignsWithDuplicateAndConstantColumns()
    {
        double[] values = [-1, -1, 5, 1, 1, 5];
        var x = Tensor.Create(values, [2, 3]);
        var token = TestContext.Current.CancellationToken;
        var ridge = Regressors.Ridge(2).Fit(x, [0, 6], cancellationToken: token);
        Assert.Equal(3, ridge.FeatureCount);
        Assert.Equal(3, ridge.Intercept, 1e-12);
        Assert.Equal(1, ridge.Slopes[0], 1e-12);
        Assert.Equal(1, ridge.Slopes[1], 1e-12);
        Assert.Equal(0, ridge.Slopes[2], 1e-12);

        var single = Regressors.Ridge(2).Fit(Column([4]), [7], cancellationToken: token);
        Assert.Equal(7, single.Predict(Column([0]))[0], 1e-12);
    }

    [Theory]
    [InlineData(1e12, 2)]
    [InlineData(1e13, 2)]
    [InlineData(double.MaxValue, 2)]
    [InlineData(1, double.Epsilon)]
    public void RidgeAbsorbsConstantFeaturesIntoTheUnpenalizedIntercept(double constant, double penalty)
    {
        var model = Regressors.Ridge(penalty).Fit(Column([constant, constant, constant]), [1, 2, 3],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, model.Intercept, 1e-14);
        Assert.Equal(0, model.Slopes[0]);
        Assert.Equal<double[]>([model.Intercept, model.Intercept, model.Intercept],
            model.Predict(Column([0, constant, -double.MaxValue])));
    }

    [Fact]
    public void RidgeUsesTheCancellationAwareMeanWhenEveryFeatureIsConstant()
    {
        var model = Regressors.Ridge(2).Fit(Column([1e13, 1e13, 1e13]), [1e40, 1, -1e40],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1.0 / 3, model.Intercept);
        Assert.Equal(0, model.Slopes[0]);
        Assert.Equal<double[]>([1.0 / 3, 1.0 / 3], model.Predict(Column([1e13, 0])));
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(0, 2, 1)]
    [InlineData(1, 0, 2)]
    [InlineData(1, 2, 0)]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, 0)]
    public void RidgePreservesOrthogonalityAfterALargeOriginShift(int first, int second, int third)
    {
        const double offset = 1e12;
        var features = Column([offset + first, offset + second, offset + third]);
        double[] y = [1, 2, 1];
        var model = Regressors.Ridge(2).Fit(features, [y[first], y[second], y[third]],
            cancellationToken: TestContext.Current.CancellationToken);

        // The centered column [-1, 0, 1] has zero dot product with the response.
        Assert.Equal(0, model.Slopes[0]);
        Assert.Equal(4.0 / 3, model.Intercept);
        Assert.Equal<double[]>([model.Intercept, model.Intercept, model.Intercept],
            model.Predict(Column([0, offset + 1, 1e40])));
    }

    [Fact]
    public void RidgeUsesTheMeanWhenEveryVaryingColumnIsOrthogonalToTheTargets()
    {
        const double a = 1e12;
        double[] data = [a + 1, a, a - 1, a + 1, a, a, a + 1, a, a - 1, a - 1];
        var model = Regressors.Ridge(2).Fit(Tensor.Create(data, [5, 2]), [1e40, 0, 1, -1e40, 0],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal<double[]>([0, 0], model.Slopes.ToArray());
        Assert.Equal(0.2, model.Intercept);
        Assert.Equal(0.2, model.Predict(Tensor.Create(new double[] { 1e40, -1e40 }, [1, 2]))[0]);
    }

    [Fact]
    public void RidgePreservesANonzeroSlopeCloseToOrthogonality()
    {
        const double offset = 1e12;
        var next = double.BitIncrement(1);
        var model = Regressors.Ridge(2).Fit(Column([offset, offset + 1, offset + 2]), [1, 2, next],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal((next - 1) / 4, model.Slopes[0], 1e-30);
        Assert.Equal(4.0 / 3 - (offset + 1) * (next - 1) / 4, model.Predict(Column([0]))[0], 1e-14);
    }

    [Fact]
    public void RidgeRecoversASmallSignalBetweenCancelingProducts()
    {
        const double offset = 1e12;
        double[] data = [4, offset, 4, offset + 1, 4, offset + 2];
        var model = Regressors.Ridge(2).Fit(Tensor.Create(data, [3, 2]), [0, 1, 1e-40],
            cancellationToken: TestContext.Current.CancellationToken);

        // The large middle target contributes nothing to the centered dot product.
        Assert.False(model.PenalizeIntercept);
        Assert.Equal(0, model.Slopes[0]);
        Assert.Equal(1e-40 / 4, model.Slopes[1]);
        Assert.Equal(1.0 / 3, model.Intercept);
        var query = Tensor.Create(new double[] { -1e40, 1e40 }, [1, 2]);
        Assert.Equal(1.0 / 3 + 0.25, model.Predict(query)[0], 1e-14);
    }

    [Fact]
    public void RidgeScoresStridedQueriesRelativeToTheVaryingFeaturesOrigin()
    {
        var offset = Math.ScaleB(1, 48);
        double[] data = [7, 7, 7, offset, offset + 3, offset + 6];
        var features = new ReadOnlyTensorSpan<double>(data, [3, 2], [1, 3]);
        var model = Regressors.Ridge(2).FitSpan(features, [1, 2, 3],
            cancellationToken: TestContext.Current.CancellationToken);

        // The centered slope is 6 / (18 + 2). Evaluating the rounded intercept
        // plus the raw feature product would lose precision near the training rows.
        Assert.Equal(0, model.Slopes[0]);
        Assert.Equal(0.3, model.Slopes[1], 1e-15);
        Assert.Equal(1.1 - 0.3 * offset, model.Intercept);
        double[] queries = [0, -1, double.NaN, offset + 1, offset + 4];
        var result = new double[2];
        model.PredictInto(new ReadOnlyTensorSpan<double>(queries, [2, 2], [1, 3]), result);
        Assert.Equal(1.4, result[0], 1e-14);
        Assert.Equal(2.3, result[1], 1e-14);
    }

    [Fact]
    public void RidgeRetainsSmallQueriesFarFromTheFeatureAndResponseOrigins()
    {
        var offset = Math.ScaleB(1, 48);
        var model = Regressors.Ridge(4).Fit(Column([offset, offset, offset + 2, offset + 2]),
            [offset - 1, offset - 1, offset + 3, offset + 3], cancellationToken: TestContext.Current.CancellationToken);

        // The penalty halves the original slope of two. The fitted line passes through zero.
        Assert.Equal(0, model.Intercept);
        Assert.Equal(1, model.Slopes[0]);
        Assert.Equal<double[]>([1e-20, -1e-20], model.Predict(Column([1e-20, -1e-20])));
    }

    [Fact]
    public void RidgeKeepsVaryingFeaturesBetweenConstantColumnsEvenWhenTheirSlopeUnderflows()
    {
        double[] data = [1e13, 1e13, -1e200, 1e200, 2, 2];
        var features = new ReadOnlyTensorSpan<double>(data, [2, 3], [1, 2]);
        var model = Regressors.Ridge(1).FitSpan(features, [-1e-200, 1e-200],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, model.FeatureCount);
        Assert.Equal<double[]>([0, 0, 0], model.Slopes.ToArray());
        double[] queries = [0, 1e200, -1e200, 0, -1e200, 1e200];
        var predictions = model.Predict(Tensor.Create(queries, [2, 3]));
        Assert.Equal(1e-200, predictions[0], 1e-214);
        Assert.Equal(-1e-200, predictions[1], 1e-214);
    }

    [Fact]
    public void RidgeRetainsAOneUlpDifferenceInAVaryingColumn()
    {
        var next = double.BitIncrement(1);
        double[] data = [1e13, 1, 1e13, next];
        var model = Regressors.Ridge(2).Fit(Tensor.Create(data, [2, 2]), [-1, 1],
            cancellationToken: TestContext.Current.CancellationToken);

        // For a gap d and targets ±1, the slope is d / (2 + d²/2).
        Assert.Equal(0, model.Slopes[0]);
        Assert.Equal((next - 1) / 2, model.Slopes[1], 1e-30);
    }

    [Fact]
    public void RidgeSharesAConstantEffectWhenTheInterceptIsPenalized()
    {
        var model = Regressors.Ridge(2, penalizeIntercept: true).Fit(Column([2, 2, 2]), [1, 2, 3],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(6.0 / 17, model.Intercept, 1e-14);
        Assert.Equal(12.0 / 17, model.Slopes[0], 1e-14);
        Assert.Equal(18.0 / 17, model.Predict(Column([1]))[0], 1e-14);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RidgePredictsEvenWhenTheReportedSlopeUnderflows(bool penalizeIntercept)
    {
        var features = Column([-1e200, 1e200]);
        var model = Regressors.Ridge(1, penalizeIntercept).Fit(features, [-1e-200, 1e-200],
            cancellationToken: TestContext.Current.CancellationToken);

        // The slope is about 1e-400, but both fitted values are representable.
        Assert.Equal(0, model.Slopes[0]);
        var predictions = model.Predict(features);
        Assert.Equal(-1e-200, predictions[0], 1e-214);
        Assert.Equal(1e-200, predictions[1], 1e-214);
    }

    [Theory]
    [InlineData(1e200, 1e-200, 1e-200, 0)]
    [InlineData(1e308, 1, 1e-20, 0)]
    [InlineData(1e200, 1e-200, 1e-200, 2e-200)]
    public void RidgeKeepsTheFirstContributionWhenTheSecondFeatureUnderflowsOnScaling(
        double large, double small, double first, double second)
    {
        double[] data = [-large, small, large, small, 0, large, 0, -large];
        var features = Tensor.Create(data, [4, 2]);
        var model = Regressors.Ridge(1).Fit(features, [-first, first, second, -second],
            cancellationToken: TestContext.Current.CancellationToken);

        var predictions = model.Predict(features);
        Assert.Equal(-first, predictions[0], first * 1e-14);
        Assert.Equal(first, predictions[1], first * 1e-14);
        Assert.Equal(second, predictions[2], first * 1e-14);
        Assert.Equal(-second, predictions[3], first * 1e-14);
    }

    [Fact]
    public void RidgeCombinesTheInterceptBeforeRestoringTheResponseScale()
    {
        var scale = Math.ScaleB(1, 1023);
        var model = Regressors.Ridge(2).Fit(Column([0, 1, 2]), [scale, 1.25 * scale, 1.5 * scale],
            cancellationToken: TestContext.Current.CancellationToken);

        // The product -20 × 0.125 × scale would overflow before adding 1.125 × scale.
        Assert.Equal(-1.375, model.Predict(Column([-20]))[0] / scale, 1e-14);
        Assert.Throws<OverflowException>(() => model.Predict(Column([-30])));
    }

    [Fact]
    public void OrdinaryLeastSquaresAndRidgeRetainSmallTermsBetweenCancelingFeaturePairs()
    {
        // The ten signed unit vectors give XᵀX = 2I and y = X·1. The OLS
        // slopes are all one, and a penalty of two halves every ridge slope.
        var data = new double[50];
        var targets = new double[10];
        for (var i = 0; i < 5; i++)
        {
            data[2 * i * 5 + i] = targets[2 * i] = 1;
            data[(2 * i + 1) * 5 + i] = targets[2 * i + 1] = -1;
        }

        var train = Tensor.Create(data, [10, 5]);
        var query = Tensor.Create(new double[] { 1e40, 1e20, 1, -1e20, -1e40 }, [1, 5]);
        var token = TestContext.Current.CancellationToken;
        var ols = Regressors.OrdinaryLeastSquares().Fit(train, targets, cancellationToken: token);
        var ridge = Regressors.Ridge(2).Fit(train, targets, cancellationToken: token);
        Assert.Equal(1, ols.Predict(query)[0], 1e-14);
        Assert.Equal(0.5, ridge.Predict(query)[0], 1e-14);
    }

    [Fact]
    public void OrdinaryLeastSquaresUsesTheSolversOriginShiftWhenPredicting()
    {
        var offset = Math.ScaleB(1, 48);
        var x = Column([offset, offset + 3, offset + 6]);
        var fit = Regressors.OrdinaryLeastSquares().Fit(x, [1, 2, 3],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(4.0 / 3, fit.Predict(Column([offset + 1]))[0], 1e-12);
    }

    [Fact]
    public void OrdinaryLeastSquaresPredictsSmallValuesFarFromTheTrainingOrigin()
    {
        const double a = 1e16;
        double[] values = [a, -1, a, 1, a + 2, -1, a + 2, 1];
        var model = Regressors.OrdinaryLeastSquares().Fit(Tensor.Create(values, [4, 2]), [a, a, a + 2, a + 2],
            cancellationToken: TestContext.Current.CancellationToken);

        double[] queries = [1, 0, 1, double.Epsilon, -1, 0];
        Assert.Equal<double[]>([1, 1, -1], model.Predict(Tensor.Create(queries, [3, 2])));
    }

    [Fact]
    public void OrdinaryLeastSquaresRetainsSmallTermsAfterCancellationFarFromTheTrainingOrigin()
    {
        const double a = 1e16;
        double[] values = [a, -2, -2, a, 2, 2, a + 2, -2, 2, a + 2, 2, -2];
        var model = Regressors.OrdinaryLeastSquares().Fit(Tensor.Create(values, [4, 3]),
            [a - 4, a + 4, a + 2, a + 2], cancellationToken: TestContext.Current.CancellationToken);

        double[] queries = [1, -1, 1e-20, 2, -2, 1e-20];
        Assert.Equal<double[]>([1e-20, 1e-20], model.Predict(Tensor.Create(queries, [2, 3])));
    }

    [Fact]
    public void OrdinaryLeastSquaresCombinesTheInterceptBeforeRestoringTheResponseScale()
    {
        var scale = Math.ScaleB(1, 1023);
        var model = Regressors.OrdinaryLeastSquares().Fit(Column([0, 1, 2]), [scale, 1.25 * scale, 1.5 * scale],
            cancellationToken: TestContext.Current.CancellationToken);
        // Multiplying the reported slope by -10 would overflow before adding the intercept.
        Assert.Equal(-1.5 * scale, model.Predict(Column([-10]))[0]);
    }

    [Fact]
    public void OrdinaryLeastSquaresDistinguishesTheLastFinitePredictionFromOverflow()
    {
        double[] values = [1, 0, 0, -1, 0, 0, 0, 1, 0, 0, -1, 0, 0, 0, 1, 0, 0, -1];
        var large = Math.ScaleB(1, 1000);
        var model = Regressors.OrdinaryLeastSquares().Fit(Tensor.Create(values, [6, 3]),
            [1, -1, 1, -1, 1 / large, -1 / large], cancellationToken: TestContext.Current.CancellationToken);

        var query = Tensor.Create(new[] { double.MaxValue, Math.ScaleB(1, 970), -large }, [1, 3]);
        Assert.Equal(double.MaxValue, Assert.Single(model.Predict(query)));
        query[0, 2] = 0;
        Assert.Throws<OverflowException>(() => model.Predict(query));
    }

    [Fact]
    public void OrdinaryLeastSquaresRetainsStorageProportionalToFeatureCountAlone()
    {
        var elements = FitAndCount(128, 4);
        Assert.Equal(elements, FitAndCount(512, 4));
        Assert.InRange(FitAndCount(128, 16), 16, 4 * elements);

        static int FitAndCount(int rows, int columns)
        {
            var features = new double[rows * columns];
            var targets = new double[rows];
            for (var j = 0; j < columns; j++)
            {
                features[j * columns + j] = 1;
                targets[j] = j + 1;
            }

            var model = Regressors.OrdinaryLeastSquares().Fit(Tensor.Create(features, [rows, columns]), targets,
                cancellationToken: TestContext.Current.CancellationToken);
            return RetainedElements(model);
        }

        // Count reachable arrays directly. Allocation counters would include temporary QR workspaces.
        static int RetainedElements(object state)
        {
            if (state is Array array)
            {
                return array.Length;
            }

            const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.DeclaredOnly;
            var count = 0;
            for (var type = state.GetType(); type is not null; type = type.BaseType)
            {
                foreach (var field in type.GetFields(fields))
                {
                    if (!field.FieldType.IsPrimitive && field.GetValue(state) is { } value)
                    {
                        count += RetainedElements(value);
                    }
                }
            }

            return count;
        }
    }

    [Fact]
    public void MeanSurvivesAnOverflowingSum()
    {
        var model = Regressors.Mean().Fit(Column([0, 0]), [double.MaxValue, double.MaxValue],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(double.MaxValue, model.Mean);
        Assert.Equal<double[]>([double.MaxValue, double.MaxValue], model.Predict(Column([-1, 1])));
    }

    [Fact]
    public void FittedModelsOwnTheirStateAcrossBufferReuseAndRefitting()
    {
        double[] values = [-1, 0, 1];
        double[] targets = [1, 4, 4];
        var x = Column(values);
        var token = TestContext.Current.CancellationToken;
        var mean = Regressors.Mean().Fit(x, targets, cancellationToken: token);
        var ols = Regressors.OrdinaryLeastSquares().Fit(x, targets, cancellationToken: token);
        var estimator = Regressors.Ridge(1);
        var ridge = estimator.Fit(x, targets, cancellationToken: token);
        Assert.Equal<double[]>([-1, 0, 1], values);
        Assert.Equal<double[]>([1, 4, 4], targets);

        Array.Clear(values);
        Array.Clear(targets);
        var next = estimator.Fit(x, targets, cancellationToken: token);
        var query = Column([2]);
        Assert.Equal(0, next.Predict(query)[0]);
        Assert.Equal(3, mean.Predict(query)[0]);
        Assert.Equal(6, ols.Predict(query)[0], 1e-12);
        Assert.Equal(5, ridge.Predict(query)[0], 1e-12);
    }

    [Fact]
    public void TransposedTrainingAndStridedQueriesPreserveFeatureOrderAndSkipPadding()
    {
        // Orthogonal columns and y = 10 + 2 x₀ − 4 x₁. A penalty of four halves both slopes.
        double[] columns = [-1, -1, 1, 1, -1, 1, -1, 1];
        var features = new ReadOnlyTensorSpan<double>(columns, [4, 2], [1, 4]);
        double[] targets = [12, 4, 16, 8];
        var token = TestContext.Current.CancellationToken;
        var ols = Regressors.OrdinaryLeastSquares().FitSpan(features, targets, cancellationToken: token);
        var ridge = Regressors.Ridge(4).FitSpan(features, targets, cancellationToken: token);

        double[] queries = [0, 1, double.NaN, 3, -2];
        var view = new ReadOnlyTensorSpan<double>(queries, [2, 2], [1, 3]);
        double[] result = [-1, 0, 0, -1];
        ols.PredictInto(view, result.AsSpan(1, 2));
        Assert.Equal(-2, result[1], 1e-12);
        Assert.Equal(20, result[2], 1e-12);
        ridge.PredictInto(view, result.AsSpan(1, 2));
        Assert.Equal(4, result[1], 1e-12);
        Assert.Equal(15, result[2], 1e-12);
        Assert.Equal(-1, result[0]);
        Assert.Equal(-1, result[3]);
        Assert.True(double.IsNaN(queries[2]));
    }

    [Fact]
    public void RepeatedPredictionsReuseTheDestinationWithoutAllocating()
    {
        var features = Column([-1, 0, 1]);
        double[] targets = [1, 4, 4];
        var token = TestContext.Current.CancellationToken;
        foreach (var estimator in Estimators())
        {
            CheckPredictions(estimator.Fit(features, targets, cancellationToken: token), features);
        }

        var shifted = Regressors.OrdinaryLeastSquares().Fit(Column([100, 101, 102]), targets, cancellationToken: token);
        CheckPredictions(shifted, Column([100, 101, 0.1]));

        const int width = 129;
        var wide = Tensor.Create(new double[2 * width], [2, width]);
        wide[0, width - 1] = -1;
        wide[1, width - 1] = 1;
        var ridge = Regressors.Ridge(1).Fit(wide, [-3, 3], cancellationToken: token);
        CheckPredictions(ridge, wide);
        var strided = Tensor.Create(new double[2 * width], [2, width], [1, 2]);
        strided[0, width - 1] = 2;
        strided[1, width - 1] = -2;
        CheckPredictions(ridge, strided);

        static void CheckPredictions(IRegressionModel model, Tensor<double> features)
        {
            var expected = model.Predict(features);
            var view = features.AsReadOnlyTensorSpan();
            var output = new double[expected.Length];
            model.PredictInto(view, output);
            Array.Clear(output);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 10; i++)
            {
                model.PredictInto(view, output);
            }

            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.Equal(expected, output);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RidgeRequiresAPositiveFinitePenalty(double penalty)
    {
        Assert.Throws<ArgumentOutOfRangeException>(nameof(penalty), () => Regressors.Ridge(penalty));
    }

    [Fact]
    public void RankFailuresPropagateEvenWhenThePenaltyIsNumericallyNegligible()
    {
        var ols = Regressors.OrdinaryLeastSquares();
        var ridge = Regressors.Ridge(double.Epsilon);
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<InvalidOperationException>(() => ols.Fit(Column([1]), [2], cancellationToken: token));
        Assert.Throws<InvalidOperationException>(() => ols.Fit(Column([1, 1]), [1, 3], cancellationToken: token));
        // The third feature is the sum of the first two. No pair is proportional.
        var collinear = Tensor.Create(new double[] { -1, 0, -1, 0, -1, -1, 1, 0, 1, 0, 1, 1 }, [4, 3]);
        Assert.Throws<InvalidOperationException>(() => ridge.Fit(collinear, [1, 2, 3, 4], cancellationToken: token));
    }

    [Fact]
    public void RidgeRejectsAnOversizedAugmentedMatrixBeforeAllocation()
    {
        var features = Tensor.Create(new double[50_000], [1, 50_000]);
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<ArgumentException>("features",
            () => Regressors.Ridge(1).Fit(features, [1], cancellationToken: token));
    }

    [Fact]
    public void EveryEstimatorChecksShapesAndFiniteInputsEvenWhenPredictingAConstant()
    {
        var x = Column([0, 1]);
        var invalid = Column([0, double.PositiveInfinity]);
        var empty = Column([]);
        var token = TestContext.Current.CancellationToken;
        foreach (var estimator in Estimators())
        {
            Assert.Throws<ArgumentException>("features", () => estimator.Fit(empty, [], cancellationToken: token));
            Assert.Throws<ArgumentException>("features",
                () => estimator.Fit(invalid, [1, 2], cancellationToken: token));
            Assert.Throws<ArgumentException>("targets",
                () => estimator.Fit(x, [1, double.NaN], cancellationToken: token));
            Assert.Throws<ArgumentException>("targets", () => estimator.Fit(x, [1], cancellationToken: token));
            var model = estimator.Fit(x, [1, 2], cancellationToken: token);
            Assert.Empty(model.Predict(empty));
            Assert.Throws<ArgumentException>("features", () => model.Predict(invalid));
            Assert.Throws<ArgumentException>("destination", () => model.PredictInto(x.AsReadOnlyTensorSpan(), [0]));
        }
    }

    private static Tensor<double> Column(double[] values) => Tensor.Create(values, [values.Length, 1]);

    private static IRegressor<IRegressionModel>[] Estimators()
        => [Regressors.Mean(), Regressors.OrdinaryLeastSquares(), Regressors.Ridge(1)];
}
