// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling.Reference;

namespace Axiotypic.MachineLearning;

public sealed class PipelineTests
{
    [Fact]
    public void RidgeOnStandardizedFeaturesOwnsTheFittedState()
    {
        var data = GaussianExample.X.ToArray();
        var targets = GaussianExample.Y.ToArray();
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty: 3));
        var fitted = plan.Fit(Column(data), targets, cancellationToken: TestContext.Current.CancellationToken);
        Array.Clear(data);
        Array.Clear(targets);

        Assert.Equal(0, fitted.Standardizer.Means[0]);
        Assert.Equal(Math.Sqrt(2.0 / 3), fitted.Standardizer.Scales[0], 14);
        Assert.Equal(3, fitted.Model.Intercept, 12);
        Assert.Equal(0.75 * Math.Sqrt(2.0 / 3), fitted.Model.Slopes[0], 12);
        Assert.Equal(4.5, fitted.Predict(Column([2]))[0], 12);
        Assert.Empty(fitted.Predict(Column([])));
        Assert.True(fitted.Standardizer.Transform(Column([])).IsEmpty);
    }

    [Fact]
    public void StandardizationRespectsColumnStridesAndConstantTrainingValues()
    {
        double[] values = [1, 3, double.NaN, 5, 5];
        var training = Tensor.Create(values, [2, 2], [1, 3]);
        var transform = Transforms.Standardize().Fit(training);
        Assert.Equal<double>([2, 5], transform.Means);
        Assert.Equal<double>([1, 1], transform.Scales);
        var result = new double[4];
        transform.TransformInto(training.AsReadOnlyTensorSpan(), result);
        Assert.Equal<double[]>([-1, 0, 1, 0], result);

        var query = Tensor.Create(new double[] { 5, 7, double.NaN, 0, 5 }, [2, 2], [3, 1]);
        var transformed = transform.Transform(query);
        Assert.Equal(3, transformed[0, 0]);
        Assert.Equal(2, transformed[0, 1]);
        Assert.Equal(-2, transformed[1, 0]);
        Assert.Equal(0, transformed[1, 1]);
    }

    [Fact]
    public void StandardizationAvoidsOverflowDuringCenteringAndRejectsAnUnrepresentableScale()
    {
        var fitted = Transforms.Standardize().Fit(Column([-double.MaxValue, 0]));
        Assert.Equal(3, fitted.Transform(Column([double.MaxValue]))[0, 0], 12);
        Assert.Throws<OverflowException>(() => Transforms.Standardize().Fit(Column([0, double.Epsilon])));
        var tiny = Transforms.Standardize().Fit(Column([-1e-200, 1e-200]));
        Assert.Throws<OverflowException>(() => tiny.Transform(Column([double.MaxValue])));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-3)]
    [InlineData(5)]
    [InlineData(-5)]
    public void SubnormalColumnsUseTheUnroundedCenterAndDivisor(int units)
    {
        var step = units * double.Epsilon;
        var training = Column([0, step]);
        var fitted = Transforms.Standardize().Fit(training);
        // Both 1.5 and 2.5 units round to 2, but the fitted transformations differ.
        Assert.Equal(Math.CopySign(2 * double.Epsilon, step), fitted.Means[0]);
        Assert.Equal(2 * double.Epsilon, fitted.Scales[0]);
        var sign = Math.Sign(step);
        var transformed = fitted.Transform(training);
        Assert.Equal(-sign, transformed[0, 0]);
        Assert.Equal(sign, transformed[1, 0]);
        var query = fitted.Transform(Column([-step, 2 * step]));
        Assert.Equal(-3 * sign, query[0, 0]);
        Assert.Equal(3 * sign, query[1, 0]);
    }

    [Fact]
    public void UnevenlySpacedSubnormalValuesStandardizeLikeTheirNormalMultiples()
    {
        const double unit = double.Epsilon;
        var training = Tensor.Create(new double[] { 0, 0, unit, 1, 3 * unit, 3 }, [3, 2]);
        var fitted = Transforms.Standardize().FitSpan(training.AsReadOnlyTensorSpan());
        Assert.Equal(unit, fitted.Means[0]);
        Assert.Equal(unit, fitted.Scales[0]);
        var transformed = fitted.Transform(training);
        for (var row = 0; row < 3; row++)
        {
            Assert.Equal(transformed[row, 1], transformed[row, 0], 14);
        }
    }

    [Fact]
    public void SubnormalSpreadRetainsTheMeanRemainderInMixedStridedColumns()
    {
        const double unit = double.Epsilon;
        var origin = Math.ScaleB(1, -1022);
        // The normal values in the first column have a midpoint half a unit below the rounded mean.
        double[] data = [origin, origin + 3 * unit, double.NaN, 1, 5, double.NaN,
            unit, unit, double.NaN, 0, -3 * unit];
        var training = Tensor.Create(data, [2, 4], [1, 3]);
        var fitted = Transforms.Standardize().Fit(training);
        Assert.Equal<double>([origin + 2 * unit, 3, unit, -2 * unit], fitted.Means);
        Assert.Equal<double>([2 * unit, 2, 1, 2 * unit], fitted.Scales);
        var transformed = new double[8];
        fitted.TransformInto(training.AsReadOnlyTensorSpan(), transformed);
        Assert.Equal<double[]>([-1, -1, 0, 1, 1, 1, 0, -1], transformed);

        var query = Tensor.Create(new double[] { origin + 6 * unit, 7, 3 * unit, 3 * unit }, [1, 4]);
        fitted.TransformInto(query.AsReadOnlyTensorSpan(), transformed.AsSpan(0, 4));
        Assert.Equal<double>([3, 2, 2 * unit, 3], transformed.AsSpan(0, 4));
    }

    [Fact]
    public void SubnormalScaleUsesTheActualDivisorAtTheTransformOverflowBoundary()
    {
        var fitted = Transforms.Standardize().Fit(Column([0, 3 * double.Epsilon]));
        var query = fitted.Transform(Column([Math.ScaleB(1, -50)]));
        Assert.Equal(Math.ScaleB(4.0 / 3, 1023), query[0, 0]);
        // The rounded scale of two units would make this quotient appear finite.
        Assert.Throws<OverflowException>(() => fitted.Transform(Column([Math.ScaleB(7, -52)])));
        Assert.Throws<OverflowException>(() => fitted.Transform(Column([double.MaxValue])));
    }

    [Theory]
    [InlineData(3, 1)]
    [InlineData(1, 96)]
    public void LargeConstantColumnsKeepTheirExactCenter(int rowStride, int columnStride)
    {
        // Repeated addition of 95 copies of 1e20 followed by division rounds up by 16,384.
        const int rows = 95;
        const double center = 1e20;
        var data = new double[(rows - 1) * rowStride + columnStride + 1];
        Array.Fill(data, double.NaN);
        for (var i = 0; i < rows; i++)
        {
            data[i * rowStride] = i;
            data[i * rowStride + columnStride] = center;
        }

        var training = Tensor.Create(data, [rows, 2], [rowStride, columnStride]);
        var fitted = Transforms.Standardize().Fit(training);
        Assert.Equal(center, fitted.Means[1]);
        Assert.Equal(1, fitted.Scales[1]);
        var transformed = fitted.Transform(training);
        for (var i = 0; i < rows; i++)
        {
            Assert.Equal(0, transformed[i, 1]);
        }

        data[columnStride] = Math.BitIncrement(center);
        data[rowStride + columnStride] = Math.BitDecrement(center);
        var output = new double[rows * 2];
        fitted.TransformInto(training.AsReadOnlyTensorSpan(), output);
        Assert.Equal(16384, output[1]);
        Assert.Equal(-16384, output[3]);
    }

    [Fact]
    public void LargeOffsetsPreserveTheTrainingMeanAndTheBaselineScore()
    {
        const int rows = 100_000;
        const double origin = 1e12;
        var targets = new double[rows];
        var data = new double[rows * 2];
        var expected = new double[rows];
        for (var i = 0; i < rows; i++)
        {
            targets[i] = origin + i % 2;
            data[2 * i] = targets[i];
            data[2 * i + 1] = double.NaN;
            expected[i] = i % 2 == 0 ? -1 : 1;
        }

        var features = Tensor.Create(data, [rows, 1], [2, 0]);
        var baseline = Regressors.Mean().Fit(features, targets, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(origin + 0.5, baseline.Mean);
        Assert.Equal(0, Metrics.RSquared(targets, baseline.Predict(features)));

        var fitted = Transforms.Standardize().Fit(features);
        Assert.Equal(origin + 0.5, fitted.Means[0]);
        Assert.Equal(0.5, fitted.Scales[0]);
        var transformed = new double[rows];
        fitted.TransformInto(features.AsReadOnlyTensorSpan(), transformed);
        Assert.Equal(expected, transformed);
    }

    [Fact]
    public void StandardizationRetainsTheCenterBetweenAdjacentDoubles()
    {
        var origin = Math.ScaleB(1, 53);
        double[] data = [origin, origin + 2, double.NaN, -origin, -origin - 2];
        var training = Tensor.Create(data, [2, 2], [1, 3]);
        var fitted = Transforms.Standardize().Fit(training);
        Assert.Equal<double>([origin, -origin], fitted.Means);
        Assert.Equal<double>([1, 1], fitted.Scales);
        var transformed = new double[4];
        fitted.TransformInto(training.AsReadOnlyTensorSpan(), transformed);
        Assert.Equal<double[]>([-1, 1, 1, -1], transformed);

        var query = Tensor.Create(new double[] { origin + 4, -origin - 4 }, [1, 2]);
        var result = fitted.Transform(query);
        Assert.Equal(3, result[0, 0]);
        Assert.Equal(-3, result[0, 1]);
    }

    [Fact]
    public void BothTrainingMeansPreserveNestedCancellationAcrossStridedColumns()
    {
        // The inner pair can erase the unit from the compensation itself.
        double[] values = [1e40, 1e20, 1, -1e20, -1e40];
        var features = Tensor.Create(new double[] { 1e40, 1, 1e20, 2, 1, 3, -1e20, 4, -1e40, 5 }, [5, 2]);
        var model = Regressors.Mean().Fit(features, values, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0.2, model.Mean);
        var fitted = Transforms.Standardize().Fit(features);
        Assert.Equal<double>([0.2, 3], fitted.Means);
        Assert.Equal(0.8 / fitted.Scales[0], fitted.Transform(features)[2, 0]);
    }

    [Fact]
    public void BothTrainingMeansHandleCancellationAndOverflowingPartialSums()
    {
        CheckMean([1e16, 1, -1e16], 1.0 / 3);
        CheckMean([1e40, 1e20, 1, -1e20, 2, -1e40], 0.5);
        // The sum 1 + 2^-53 would round to 1, but its quotient by 6 is exactly representable.
        CheckMean([1e40, 1e20, 1, -1e20, Math.ScaleB(1, -53), -1e40], Math.BitIncrement(1.0 / 6));
        CheckMean([double.MaxValue, double.MaxValue, 15 * double.Epsilon, -double.MaxValue, -double.MaxValue],
            3 * double.Epsilon);
        CheckMean([double.MaxValue, double.MaxValue, -double.MaxValue, -double.MaxValue], 0);
        CheckMean([double.MaxValue, double.MaxValue, -double.MaxValue], double.MaxValue / 3);

        static void CheckMean(double[] values, double expected)
        {
            var features = Column(values);
            var model = Regressors.Mean().Fit(features, values, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(expected, model.Mean);
            Assert.Equal(expected, Transforms.Standardize().Fit(features).Means[0]);
        }
    }

    [Fact]
    public void CheckedNumericFitReadsLogicalElementsAndPreservesTheTypedResult()
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(3));
        var token = TestContext.Current.CancellationToken;
        var features = Tensor.Create(new float[] { -1, float.NaN, 0, float.NaN, 1 }, [3, 1], [2, 0]);
        short[] targets = [1, 4, 4];
        var model = plan.FitNumeric(features, targets, cancellationToken: token);
        Assert.Equal(3, model.Model.Intercept, 12);
        Assert.Equal(4.5, model.Predict(Column([2]))[0], 12);
        features[1, 0] = float.NaN;
        Assert.Throws<ArgumentException>("features", () =>
            plan.FitNumeric(features, targets, cancellationToken: token));
    }

    [Fact]
    public void InvalidInputsAndOverlapAreRejectedBeforeWriting()
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Mean());
        var model = plan.Fit(Column([1, 3]), [1, 2], cancellationToken: TestContext.Current.CancellationToken);
        var transform = model.Standardizer;
        double[] data = [1, 0, 3];
        var query = Tensor.Create(data, [2, 1], [2, 0]);
        Assert.Throws<ArgumentException>("destination", () =>
            transform.TransformInto(query.AsReadOnlyTensorSpan(), data.AsSpan(1)));
        Assert.Throws<ArgumentException>("destination", () =>
            model.PredictInto(query.AsReadOnlyTensorSpan(), data.AsSpan(1)));
        Assert.Equal<double[]>([1, 0, 3], data);

        var invalid = Column([1, double.NaN]);
        Assert.Throws<ArgumentException>("features", () =>
            transform.TransformInto(invalid.AsReadOnlyTensorSpan(), data.AsSpan(0, 2)));
        Assert.Equal<double[]>([1, 0, 3], data);
        Assert.Throws<ArgumentException>("features", () => transform.Transform(Tensor.Create(data, [1, 3])));
        Assert.Throws<ArgumentException>("features", () => model.Predict(Tensor.Create(data, [3])));
        Assert.Throws<ArgumentException>("destination", () => transform.TransformInto(query.AsReadOnlyTensorSpan(), data));
        Assert.Throws<ArgumentException>("features", () => Transforms.Standardize().Fit(invalid));
    }

    [Theory]
    [InlineData(2, 5, "features")]
    [InlineData(2, 0, "destination")]
    [InlineData(4, 5, "destination")]
    [InlineData(9, 5, "destination")]
    [InlineData(12, 9, "destination")]
    public void ADenseMatrixReportsTheFaultInItsEarliestRow(int invalid, int destination, string parameter)
    {
        // Five rows of two features, and room after them. In one row, an overlap comes before a value that is not finite.
        var token = TestContext.Current.CancellationToken;
        double[] targets = [1, 2];
        var model = Regressors.Mean().Fit(Tensor.Create(new double[] { 1, 3, 4, 1 }, [2, 2]), targets, cancellationToken: token);
        var data = new double[14];
        data[invalid] = double.NaN;
        var error = Assert.Throws<ArgumentException>(parameter, () =>
            model.PredictInto(new ReadOnlyTensorSpan<double>(data.AsSpan(0, 10), [5, 2]), data.AsSpan(destination, 5)));
        Assert.Equal(13, data.Count(value => value == 0));
        if (parameter == "features")
        {
            Assert.Contains($"row {invalid / 2}, column {invalid % 2} ", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryFitReportsAnEmptyMatrixInTheSameWay()
    {
        var token = TestContext.Current.CancellationToken;
        var empty = Column([]);
        string[] messages =
        [
            Assert.Throws<ArgumentException>("features", () => Transforms.Standardize().Fit(empty)).Message,
            Assert.Throws<ArgumentException>("features", () => Regressors.Mean().Fit(empty, [], cancellationToken: token)).Message,
            Assert.Throws<ArgumentException>("features", () =>
                Regressors.Mean().FitNumeric(empty, Array.Empty<double>(), cancellationToken: token)).Message,
        ];
        Assert.Single(messages.Distinct());
    }

    [Fact]
    public void ConcurrentPredictionsKeepScratchPrivate()
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(3));
        var token = TestContext.Current.CancellationToken;
        var model = plan.FitSpan(GaussianExample.X.ToArray().AsReadOnlyTensorSpan([3, 1]), GaussianExample.Y,
            cancellationToken: token);
        var options = new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = token };
        _ = Parallel.For(0, 32, options, i =>
        {
            var query = Column([i, -i]);
            Span<double> result = stackalloc double[2];
            model.PredictInto(query.AsReadOnlyTensorSpan(), result);
            Assert.Equal(3 + (0.75 * i), result[0], 11);
            Assert.Equal(3 - (0.75 * i), result[1], 11);
        });
    }

    private static Tensor<double> Column(double[] data) => Tensor.Create(data, [data.Length, 1]);
}
