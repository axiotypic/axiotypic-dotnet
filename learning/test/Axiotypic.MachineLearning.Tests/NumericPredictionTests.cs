// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.TestNumbers;

namespace Axiotypic.MachineLearning;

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
    public void ADenseMatrixOfFloatsOrIntegersConvertsInBulkToTheSameBits()
    {
        // More values than one block holds. The shifts give small values, and long ones that a double has to round.
        var random = new Philox(3);
        var bits = new ulong[5000];
        for (var i = 0; i < bits.Length; i++)
        {
            bits[i] = random.NextUInt64() >> (i % 64);
        }

        Check(Array.ConvertAll(bits, value => (float)value * (value % 2 == 0 ? 1e-40f : -1e-3f)));
        Check(Array.ConvertAll(bits, value => BitConverter.UInt16BitsToHalf((ushort)(value & 0xBBFF))));
        Check(Array.ConvertAll(bits, int.CreateTruncating));
        Check(Array.ConvertAll(bits, uint.CreateTruncating));
        Check(Array.ConvertAll(bits, long.CreateTruncating));
        Check(bits);
        Check(Array.ConvertAll(bits, short.CreateTruncating));
        Check(Array.ConvertAll(bits, ushort.CreateTruncating));
        Check(Array.ConvertAll(bits, byte.CreateTruncating));
        Check(Array.ConvertAll(bits, sbyte.CreateTruncating));

        static void Check<T>(T[] values) where T : struct, INumberBase<T>
        {
            var expected = Array.ConvertAll(values, double.CreateChecked);
            var converted = new double[values.Length];
            Assert.True(DenseData.TryConvert(new ReadOnlyTensorSpan<T>(values, [values.Length / 2, 2]), converted));
            Assert.Equal(expected, converted);
        }
    }

    [Fact]
    public void ABulkConversionCanBeCanceled()
    {
        var output = new double[2];
        Assert.ThrowsAny<OperationCanceledException>(() => DenseData.TryConvert(
            new ReadOnlyTensorSpan<int>([1, 2], [2, 1]), output, new CancellationToken(canceled: true)));
        Assert.Equal([0, 0], output);
    }

    [Fact]
    public void AnInvalidValueFarIntoALargeMatrixIsNamedByEveryMethod()
    {
        var token = TestContext.Current.CancellationToken;
        const int rows = 3000;
        var values = new float[rows * 2];
        values[2 * 2500 + 1] = float.NaN;
        var features = Tensor.Create(values, [rows, 2]);
        // This model does not look at its features, so only the conversion can find the value.
        var error = Assert.Throws<ArgumentException>("features", () => new Recorder().Predict(features));
        Assert.Contains("row 2500, column 1", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("features",
            () => Regressors.Mean().FitNumeric(features, new int[rows], cancellationToken: token));
        Assert.Contains("row 2500, column 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NumericFitsRejectValuesOutsideTheDoubleRangeEvenIfTheyRoundBackIntoIt()
    {
        var token = TestContext.Current.CancellationToken;
        var largest = new BigInteger(double.MaxValue);
        var plan = Regressors.Mean();
        var features = Tensor.Create<BigInteger>([-largest, largest], [2, 1]);
        BigInteger[] targets = [-largest, largest];
        Assert.Equal(0, plan.FitNumeric(features, targets, cancellationToken: token).Mean);

        features[1, 0]++;
        var error = Assert.Throws<ArgumentException>("features",
            () => plan.FitNumeric(features, targets, cancellationToken: token));
        Assert.Contains("row 1, column 0", error.Message, StringComparison.Ordinal);

        features[1, 0] = largest;
        targets[0]--;
        error = Assert.Throws<ArgumentException>("targets",
            () => plan.FitNumeric(features, targets, cancellationToken: token));
        Assert.Contains("row 0", error.Message, StringComparison.Ordinal);

        var classifier = Classifiers.PositiveShare(new LabelRule(double.MaxValue, double.MinValue));
        Assert.Throws<ArgumentException>("targets",
            () => classifier.FitNumeric(features, targets, cancellationToken: token));
        Assert.Throws<ArgumentException>("targets", () => classifier.LabelRule.EncodeTargets(targets));
    }

    [Fact]
    public void NumericFitsReportFailedConversionsWithTheirArgumentAndRow()
    {
        var token = TestContext.Current.CancellationToken;
        var plan = Regressors.Mean();
        var features = Tensor.Create<UnconvertibleNumber>([new(2)], [1, 1]);
        var error = Assert.Throws<ArgumentException>("features",
            () => plan.FitNumeric(features, new int[1], cancellationToken: token));
        Assert.IsType<OverflowException>(error.InnerException);
        Assert.Contains("row 0, column 0", error.Message, StringComparison.Ordinal);

        UnconvertibleNumber[] targets = [new(3)];
        error = Assert.Throws<ArgumentException>("targets",
            () => plan.FitNumeric(Tensor.Create<int>([1], [1, 1]), targets, cancellationToken: token));
        Assert.IsType<NotSupportedException>(error.InnerException);
        Assert.Contains("row 0", error.Message, StringComparison.Ordinal);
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
        // These two round to a finite double, but they are outside its range.
        Check(new BigInteger(double.MaxValue) + 1);
        Check(new BigInteger(double.MinValue) - 1);
        Check(new Complex(1, 1));
        // The conversion itself throws for this one.
        Assert.IsType<OverflowException>(Check(new UnconvertibleNumber(2)).InnerException);
        // This one declines, so double.CreateChecked reports that it has no conversion.
        Assert.IsType<NotSupportedException>(Check(new UnconvertibleNumber(3)).InnerException);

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
            var one = new double[1];
            Assert.Equal(AllocationCounter.Allocated(() => new double[1]), AllocationCounter.Allocated(() => fitted.Predict(features)));
            Assert.Equal(0, AllocationCounter.Allocated(() =>
            {
                fitted.PredictInto(features.AsReadOnlyTensorSpan(), one);
                return one;
            }));
            Assert.Equal(fitted.Predict(features), one);
        }
    }

    [Fact]
    public void AnOverlappingDestinationIsRejectedBeforeWriting()
    {
        var token = TestContext.Current.CancellationToken;
        double[] targets = [1, 2];
        var model = Regressors.Mean().Fit(Tensor.Create(targets, [2, 1]), targets, cancellationToken: token);

        double[] doubles = [1, 3];
        Assert.Throws<ArgumentException>("destination", () => Score(model, doubles, [2, 1], [1, 0], doubles));
        Assert.Equal([1, 3], doubles);

        long[] longs = [1, 3];
        Assert.Throws<ArgumentException>("destination",
            () => Score(model, longs, [2, 1], [1, 0], AsDoubles(longs)));
        Assert.Equal([1, 3], longs);

        // Only the last feature and the first result share storage.
        long[] shared = [1, 2, 3, 0, 0];
        Assert.Throws<ArgumentException>("destination",
            () => Score(model, shared, [3, 1], [1, 0], AsDoubles(shared.AsSpan(2))));
        Assert.Equal([1, 2, 3, 0, 0], shared);

        // Output can go into the padding between the features, as it can for doubles.
        double[] padded = [1, 0, 0, 3];
        Score(model, padded, [2, 1], [3, 0], padded.AsSpan(1, 2));
        Assert.Equal([1, 1.5, 1.5, 3], padded);
        long[] spaced = [1, 0, 0, 3];
        Score(model, spaced, [2, 1], [3, 0], AsDoubles(spaced.AsSpan(1, 2)));
        Assert.Equal([1, BitConverter.DoubleToInt64Bits(1.5), BitConverter.DoubleToInt64Bits(1.5), 3], spaced);
    }

    // The features fit in a span of longs, but their bytes do not fit in a span of bytes.
    [Fact(Explicit = true)]
    [Trait("Tier", "Slow")]
    public void OverlapIsReportedEvenWhenTheFeaturesOccupyTwoGiB()
    {
        Assert.SkipUnless(Environment.Is64BitProcess, "The test needs a two GiB array.");
        const int Rows = 1 << 27;
        var shared = new long[2 * Rows];
        Assert.Throws<ArgumentException>("destination",
            () => Score(new Recorder(), shared, [Rows, 2], [2, 1], AsDoubles(shared.AsSpan(0, Rows))));
    }

    [Fact]
    public void GenericCodeDoesNotCopyDoubleFeatures()
    {
        double[] features = [1, 2, 3, 4];
        var output = new double[2];
        foreach (var model in Models())
        {
            Assert.Equal(0, AllocationCounter.Allocated(() =>
            {
                Score(model, features, [2, 2], [2, 1], output);
                return output;
            }));
        }
    }

    private static Span<double> AsDoubles(Span<long> values)
    {
        unsafe
        {
            // SAFETY: both types have eight bytes and no references.
            return MemoryMarshal.Cast<long, double>(values);
        }
    }

    // T is not known where this compiles, so the call always reaches the generic method.
    private static void Score<T>(IRegressionModel model, T[] features, ReadOnlySpan<nint> lengths, ReadOnlySpan<nint> strides,
        Span<double> destination) where T : struct, INumberBase<T> =>
        model.PredictInto(new ReadOnlyTensorSpan<T>(features, lengths, strides), destination);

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
