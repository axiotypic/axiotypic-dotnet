// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.TestNumbers;

namespace Axiotypic.Learning;

public sealed class NumericPredictionTests
{
    [Fact]
    public void EveryNumberTypeGivesThePredictionsOfTheConvertedValues()
    {
        Check<int>([3, -2, 0, 7, 1, 1]);
        Check<float>([0.1f, -2.7f, 1e-3f, 7, 3.3f, -1]);
        Check<decimal>([0.1m, -2.7m, 0.001m, 7, 3.3m, -1]);
        Check<long>([(1L << 53) + 1, -2, 0, 7, 1, 1]);
        Check<double>([0.1, -2.7, 1e-3, 7, 3.3, -1]);

        static void Check<T>(T[] values) where T : struct, INumberBase<T>
        {
            var converted = Tensor.Create(Array.ConvertAll(values, double.CreateChecked), [3, 2]);
            var features = Tensor.Create(values, [3, 2]);
            foreach (var model in Models())
            {
                var expected = model.Predict(converted);
                Assert.Equal(expected, model.Predict(features));
                var output = new double[3];
                model.PredictInto(features.AsReadOnlyTensorSpan(), output);
                Assert.Equal(expected, output);
            }
        }
    }

    [Fact]
    public void APredictionFollowsANumericFit()
    {
        var token = TestContext.Current.CancellationToken;
        int[] rows = [-1, 0, 1];
        int[] targets = [1, 4, 4];
        var x = Tensor.Create(rows, [3, 1]);
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(3));
        var model = plan.FitNumeric(x, targets, cancellationToken: token);
        int[] next = [1, 2];
        Assert.Equal(4.5, model.Predict(Tensor.Create(next, [2, 1]))[1], 12);
        // Today's calls with collection expressions still build a double tensor.
        double[] doubles = [1, 2];
        Assert.Equal(model.Predict(Tensor.Create(doubles, [2, 1])), model.Predict(Tensor.Create(next, [2, 1])));
        Assert.Equal(model.Predict(Tensor.Create<double>([1, 2], [2, 1])), model.Predict(Tensor.Create<int>([1, 2], [2, 1])));
        Assert.Equal(model.Predict(Tensor.Create<double>([1, 2.5], [2, 1])),
            model.Predict(Tensor.Create<decimal>([1, 2.5m], [2, 1])));
        Assert.Empty(model.Predict(Tensor.Create(Array.Empty<int>(), [0, 1])));
    }

    [Fact]
    public void StridedFeaturesUseLogicalElementsOnly()
    {
        // The padding between the values is missing.
        var strided = Tensor.Create(new float[] { 1, float.NaN, 2, float.NaN, 3, float.NaN, 4 }, [2, 2], [4, 2]);
        var dense = Tensor.Create(new double[] { 1, 2, 3, 4 }, [2, 2]);
        foreach (var model in Models())
        {
            Assert.Equal(model.Predict(dense), model.Predict(strided));
        }
    }

    [Fact]
    public void InvalidValuesNameTheFeaturesAndLeaveTheDestinationUnchanged()
    {
        Check(float.NaN);
        Check(float.PositiveInfinity);
        Check(float.NegativeInfinity);
        Check(Half.NaN);
        Check(NaInt<int>.Na);
        Check(NaFloat<float>.Na);
        Check(BigInteger.Pow(10, 400));
        Check(new Complex(1, 1));
        // The conversion itself throws for this one.
        Assert.IsType<OverflowException>(Check(new UnconvertibleNumber(2)).InnerException);

        static ArgumentException Check<T>(T bad) where T : struct, INumberBase<T>
        {
            var features = Tensor.Create([T.One, T.One, T.One, bad], [2, 2]);
            ArgumentException? error = null;
            foreach (var model in Models())
            {
                error = Assert.Throws<ArgumentException>("features", () => model.Predict(features));
                Assert.Contains("row 1, column 1", error.Message, StringComparison.Ordinal);
                double[] output = [8, 9];
                Assert.Throws<ArgumentException>("features", () => model.PredictInto(features.AsReadOnlyTensorSpan(), output));
                Assert.Equal([8, 9], output);
            }

            return error!;
        }
    }

    [Fact]
    public void WrongShapesNameTheArgument()
    {
        var wide = Tensor.Create(new int[6], [2, 3]);
        var vector = Tensor.Create(new int[2], [2]);
        var good = Tensor.Create(new int[4], [2, 2]);
        foreach (var model in Models())
        {
            Assert.Throws<ArgumentException>("features", () => model.Predict(wide));
            Assert.Throws<ArgumentException>("features", () => model.Predict(vector));
            Assert.Throws<ArgumentException>("features", () => model.PredictInto(wide.AsReadOnlyTensorSpan(), new double[2]));
            Assert.Throws<ArgumentException>("destination", () => model.PredictInto(good.AsReadOnlyTensorSpan(), new double[1]));
            Assert.Throws<ArgumentNullException>("features", () => model.Predict<int>(null!));
        }

        Assert.Throws<ArgumentNullException>("model", () => RegressionModelExtensions.Predict(null!, good));
        Assert.Throws<ArgumentNullException>("model",
            () => RegressionModelExtensions.PredictInto(null!, good.AsReadOnlyTensorSpan(), new double[2]));
    }

    [Fact]
    public void DoublePredictionsReachTheModelWithoutACopy()
    {
        var model = new Recorder();
        IRegressionModel contract = model;
        var features = Tensor.Create(new double[] { 1, 2 }, [1, 2]);
        contract.Predict(features);
        Assert.Same(features, model.Last);
        // The class hides its own methods, so this call reaches the extension method.
        model.Predict(features);
        Assert.Same(features, model.Last);
        int[] integers = [1, 2];
        model.Predict(Tensor.Create(integers, [1, 2]));
        Assert.NotSame(features, model.Last);

        foreach (var fitted in Models())
        {
            fitted.Predict(features);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var one = new double[1];
            var array = GC.GetAllocatedBytesForCurrentThread() - before;
            before = GC.GetAllocatedBytesForCurrentThread();
            var prediction = fitted.Predict(features);
            Assert.Equal(array, GC.GetAllocatedBytesForCurrentThread() - before);
            before = GC.GetAllocatedBytesForCurrentThread();
            fitted.PredictInto(features.AsReadOnlyTensorSpan(), one);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.Equal(prediction, one);
        }
    }

    private static IRegressionModel[] Models()
    {
        var token = TestContext.Current.CancellationToken;
        var x = Tensor.Create(new[] { -1, 0.5, 0, 2, 1, -1, 3, 0.1 }, [4, 2]);
        double[] y = [1, 4, 4, -2];
        return
        [
            Regressors.Mean().Fit(x, y, cancellationToken: token),
            Regressors.OrdinaryLeastSquares().Fit(x, y, cancellationToken: token),
            Regressors.Ridge(1).Fit(x, y, cancellationToken: token),
            Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(3)).Fit(x, y, cancellationToken: token),
        ];
    }

    // An application's own model, written before the generic methods existed.
    private sealed class Recorder : IRegressionModel
    {
        public Tensor<double>? Last { get; private set; }

        int IRegressionModel.FeatureCount => 2;

        double[] IRegressionModel.Predict(Tensor<double> features)
        {
            Last = features;
            return new double[(int)features.Lengths[0]];
        }

        void IRegressionModel.PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
            destination.Clear();
    }
}
