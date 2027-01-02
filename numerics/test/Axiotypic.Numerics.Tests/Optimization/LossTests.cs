// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.Optimization;

public sealed class LossTests
{
    [Fact]
    public void ConfidentPredictionsRetainTheLossAndBothDerivatives()
    {
        var expected = Math.Exp(-50);
        double[] scores = [-50, 50];
        var loss = Losses.BinaryCrossEntropyFromLogits<double>(scores, [0, 1], scores);
        Assert.Equal(expected, loss, 1e-36);
        Assert.Equal([expected / 2, -expected / 2], scores);

        double[] logits = [50, 0, 0, 50];
        var multiclass = Evaluate(logits, [0, 1], logits);
        Assert.Equal(expected, multiclass, 1e-36);
        Assert.Equal([-expected / 2, expected / 2, expected / 2, -expected / 2], logits);
    }

    [Fact]
    public void BinaryLossSumsTinyProbabilitiesBeforeRounding()
    {
        // exp(-746) is about 0.2102 units of double.Epsilon. Three terms round to one unit.
        double[] logits = [746, -746, 746];
        var value = Losses.BinaryCrossEntropyFromLogits<double>(logits, [1, 0, 1], logits, LossReduction.Sum);
        Assert.Equal(double.Epsilon, value);
        Assert.Equal([0, 0, 0], logits);
    }

    [Fact]
    public void MeanGradientRoundsAfterDividingByTheBatchSize()
    {
        // exp(-744.25) is about 1.2093 units. Its half rounds up, but half a rounded unit rounds down.
        double[] scores = [744.25, -744.25];
        var unit = double.Epsilon;
        Losses.BinaryCrossEntropyFromLogits<double>(scores, [1, 0], scores);
        Assert.Equal([-unit, unit], scores);
        double[] logits = [0, -744.25, -744.25, 0];
        Evaluate(logits, [0, 1], logits);
        Assert.Equal([-unit, unit, unit, -unit], logits);
    }

    [Fact]
    public void WinningClassGradientCombinesTinyProbabilitiesBeforeRounding()
    {
        double[] logits = [0, -746, -746, -746];
        Assert.Equal(double.Epsilon, Evaluate(logits, [0], logits));
        Assert.Equal([-double.Epsilon, 0, 0, 0], logits);
    }

    [Fact]
    public void ConfidentMistakesAndTiedMaximaStayFinite()
    {
        double[] scores = [-1000, 1000, -1000, 1000, 0];
        var binary = Losses.BinaryCrossEntropyFromLogits<double>(scores, [1, 0, 0, 1, 1], scores, LossReduction.Sum);
        Assert.Equal(2000 + Math.Log(2), binary);
        Assert.Equal([-1, 1, 0, 0, -0.5], scores);

        double[] logits = [1000, -1000, 1000, -1000, -1000, -1000];
        var value = Evaluate(logits, [1, 2], logits, LossReduction.Sum);
        Assert.Equal(2000 + Math.Log(2) + Math.Log(3), value, 5e-13);
        Assert.Equal([0.5, -1, 0.5, 1.0 / 3, 1.0 / 3, -2.0 / 3], logits);
    }

    [Fact]
    public void MeanCanBeFiniteWhenTheSumOrASingleGapWouldOverflow()
    {
        var max = double.MaxValue;
        var gradient = new double[2];
        Assert.Equal(max, Losses.BinaryCrossEntropyFromLogits<double>([max, -max], [0, 1], gradient));
        Assert.Equal([0.5, -0.5], gradient);
        double[] logits = [max, -max, max, max];
        Assert.Equal(max, Evaluate(logits, [1, 0], logits));
        Assert.Equal([0.5, -0.5, -0.25, 0.25], logits);

        Assert.Equal(1e308, Losses.HalfSquaredError<double>([2e154, 0], [0, 0], gradient));
        Assert.Equal([1e154, 0], gradient);
        Assert.Equal(double.PositiveInfinity, Losses.HalfSquaredError<double>([max, 0], [-max, 0], gradient));
        Assert.Equal([max, 0], gradient);
        var tiny = Math.ScaleB(1, -537);
        Assert.Equal(double.Epsilon, Losses.HalfSquaredError<double>([tiny, tiny], [0, 0], gradient, LossReduction.Sum));
    }

    [Fact]
    public void LargeGapPreservesEarlierLossTermsWhenTheAccumulatorChangesScale()
    {
        var small = Math.ScaleB(1, 920);
        var large = Math.ScaleB(1, 940);
        double[] scores = [small, large, small];
        var expected = large + 2 * small;
        Assert.Equal(expected,
            Losses.BinaryCrossEntropyFromLogits<double>(scores, [0, 0, 0], scores, LossReduction.Sum));
        Assert.Equal([1, 1, 1], scores);

        double[] logits = [small, 0, 0, -large, 0, small];
        Assert.Equal(expected, Evaluate(logits, [1, 1, 0], logits, LossReduction.Sum));
        Assert.Equal([1, -1, 1, -1, -1, 1], logits);
    }

    [Fact]
    public void SquaredErrorChecksTheReducedGradientBeforeWriting()
    {
        var max = float.MaxValue;
        float[] gradient = [42, 24];
        Assert.Throws<OverflowException>(() =>
            Losses.HalfSquaredError<float>([1, max], [0, -max], gradient, LossReduction.Sum));
        Assert.Equal([42f, 24f], gradient);
        var value = Losses.HalfSquaredError<float>([1, max], [0, -max], gradient);
        Assert.Equal((double)max * max, value);
        Assert.Equal([0.5f, max], gradient);
    }

    [Fact]
    public void TransposedRowsAndPaddedOutputPreserveLogicalOrderAndSentinels()
    {
        double[] storage = [1, -1, 2, -2, 3, -3];
        var logits = new ReadOnlyTensorSpan<double>(storage, [2, 3], [1, 2]);
        var output = Enumerable.Repeat(99.0, 8).ToArray();
        var gradient = new TensorSpan<double>(output, [2, 3], [4, 1]);
        double[] reference = [1, 2, 3, -1, -2, -3];
        var expected = Evaluate(reference, [1, 0], reference);
        Assert.Equal(expected, Losses.CrossEntropyFromLogits(logits, [1, 0], gradient));
        Assert.Equal([.. reference[..3], 99, .. reference[3..], 99], output);
        Assert.Equal([1, -1, 2, -2, 3, -3], storage);
    }

    [Fact]
    public void GradientCanReplaceTransposedLogits()
    {
        // The rows of the matrix are the columns of its storage, so their elements are not adjacent.
        double[] storage = [1, -1, 2, -2, 3, -3];
        double[] reference = [1, 2, 3, -1, -2, -3];
        var expected = Evaluate(reference, [1, 0], reference);
        Assert.Equal(expected, Losses.CrossEntropyFromLogits(new ReadOnlyTensorSpan<double>(storage, [2, 3], [1, 2]),
            [1, 0], new TensorSpan<double>(storage, [2, 3], [1, 2])));
        Assert.Equal([reference[0], reference[3], reference[1], reference[4], reference[2], reference[5]], storage);
    }

    [Fact]
    public void InvalidInputsLeaveTheOutputUntouched()
    {
        double[] output = [1, 2, 3, 4];
        Assert.Throws<ArgumentException>(() => Losses.HalfSquaredError<double>(output, [1, 2, 3, double.NaN], output));
        Assert.Throws<ArgumentException>(() => Losses.HalfSquaredError<double>(output, [1], output));
        Assert.Throws<ArgumentException>(() => Losses.HalfSquaredError<double>([0, 0, 0, 0], output, output));
        Assert.Throws<ArgumentException>(() => Losses.BinaryCrossEntropyFromLogits<double>(output, [0], output));
        Assert.Throws<ArgumentException>(() =>
            Losses.BinaryCrossEntropyFromLogits<double>([1, 2, 3, double.PositiveInfinity], [0, 0, 0, 0], output));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Losses.BinaryCrossEntropyFromLogits<double>(output, [0, 1, 0, -1], output));
        Assert.Throws<ArgumentOutOfRangeException>(() => Evaluate(output, [0, 2], output));
        Assert.Throws<ArgumentException>(() => Evaluate([0, 1, 2, double.NegativeInfinity], [0, 1], output));
        Assert.Throws<ArgumentException>(() => Evaluate(output, [0, 0, 0, 0], output));
        Assert.Throws<ArgumentOutOfRangeException>(() => Evaluate(output, [1, 1], output, (LossReduction)88));
        Assert.Throws<NotSupportedException>(() => Losses.HalfSquaredError<Half>([Half.One], [Half.Zero], new Half[1]));
        Assert.Equal([1, 2, 3, 4], output);
    }

    [Fact]
    public void SupportAgreesWithEveryLossOnValidInputs()
    {
        Check<float>(supported: true);
        Check<double>(supported: true);
        Check<Half>(supported: false);

        static void Check<T>(bool supported) where T : struct, IFloatingPointIeee754<T>
        {
            Assert.Equal(supported, Losses.IsSupported<T>());
            T[] scores = [T.One, T.Zero];
            CheckLoss(gradient => Losses.HalfSquaredError<T>(scores, [T.Zero, T.Zero], gradient));
            CheckLoss(gradient => Losses.BinaryCrossEntropyFromLogits<T>(scores, [0, 1], gradient));
            CheckLoss(gradient => Losses.CrossEntropyFromLogits(
                new ReadOnlyTensorSpan<T>(scores, [1, 2]), [0], new TensorSpan<T>(gradient, [1, 2])));

            void CheckLoss(Func<T[], double> evaluate)
            {
                T[] gradient = [T.NaN, T.NaN];
                if (supported)
                {
                    Assert.InRange(evaluate(gradient), double.Epsilon, double.MaxValue);
                    Assert.All(gradient, value => Assert.True(T.IsFinite(value)));
                }
                else
                {
                    Assert.Throws<NotSupportedException>(() => evaluate(gradient));
                    Assert.All(gradient, value => Assert.True(T.IsNaN(value)));
                }
            }
        }
    }

    [Fact]
    public void EmptyBatchesIdentifyTheScoreArgument()
    {
        Assert.Throws<ArgumentException>("predictions", () => Losses.HalfSquaredError<double>([], [], []));
        Assert.Throws<ArgumentException>("logits", () => Losses.BinaryCrossEntropyFromLogits<double>([], [], []));
        Assert.Throws<ArgumentException>("logits", () => Losses.CrossEntropyFromLogits(
            new ReadOnlyTensorSpan<double>(Array.Empty<double>(), [0, 2]), [],
            new TensorSpan<double>(Array.Empty<double>(), [0, 2])));
    }

    private static void AssertGradientIsRejected(Action evaluate)
    {
        Assert.Equal("gradient", Assert.Throws<NumericsArgumentException>(evaluate).ParamName);
    }

    [Fact]
    public void InvalidLayoutsAndOverlapsAreRejectedBeforeWriting()
    {
        double[] buffer = [1, 2, 3, 4, 5];
        Assert.Throws<ArgumentException>(() =>
            Losses.HalfSquaredError<double>(buffer.AsSpan(0, 4), [1, 2, 3, 4], buffer.AsSpan(1)));
        Assert.Throws<ArgumentException>(() =>
            Losses.BinaryCrossEntropyFromLogits<double>(buffer, [1, 1, 1, 1, 0], buffer.AsSpan(1)));
        AssertGradientIsRejected(() => Losses.CrossEntropyFromLogits(
            new ReadOnlyTensorSpan<double>(buffer, [2, 2]), [0, 1], new TensorSpan<double>(buffer.AsSpan(1), [2, 2])));
        AssertGradientIsRejected(() => Losses.CrossEntropyFromLogits(
            new ReadOnlyTensorSpan<double>(buffer, [2, 2]), [0, 1], new TensorSpan<double>(buffer, [2, 2], [1, 2])));
        AssertGradientIsRejected(() => Losses.CrossEntropyFromLogits(
            new ReadOnlyTensorSpan<double>(buffer, [2, 2]), [0, 1], new TensorSpan<double>(buffer, [2, 2], [0, 1])));
        Assert.Throws<NumericsArgumentException>(() => Losses.CrossEntropyFromLogits(
            new ReadOnlyTensorSpan<double>(buffer, [4]), [0, 1], new TensorSpan<double>(buffer, [2, 2])));
        AssertGradientIsRejected(() => Losses.CrossEntropyFromLogits(
            new ReadOnlyTensorSpan<double>(buffer, [2, 2]), [0, 1], new TensorSpan<double>(buffer, [1, 4])));
        Assert.Equal([1, 2, 3, 4, 5], buffer);
    }

    // Equal-size primitive types create overlapping label and gradient views of the same array.
    [Fact]
    public void LabelsCannotShareGradientStorage()
    {
        int[] labels = [0, 1, 0, 1];
        AssertGradientIsRejected(() =>
            Losses.BinaryCrossEntropyFromLogits<float>([0, 1, 2, 3], labels, AsFloats(labels)));
        AssertGradientIsRejected(() => Losses.CrossEntropyFromLogits(
            new ReadOnlyTensorSpan<float>([1, 2, 3, 4], [2, 2]), labels.AsSpan(0, 2),
            new TensorSpan<float>(AsFloats(labels), [2, 2])));
        Assert.Equal([0, 1, 0, 1], labels);

        static Span<float> AsFloats(int[] values)
        {
            unsafe
            {
                return MemoryMarshal.Cast<int, float>(values);
            }
        }
    }

    [Fact]
    public void DenseLayerDerivativesMatchCentralDifferencesWithRepeatedRows()
    {
        // Y = XW + b. All four rows share W and b.
        double[] x = [1, -1, 2, 3, 1, -1, 0.2, 0.4];
        double[] w = [0.3, -1.2, 0.5, 0.7, 0.2, -1.3];
        double[] b = [0, 0.2, -0.5];
        var logits = new double[12];
        var dy = new double[12];
        var dx = new double[x.Length];
        var dw = new double[w.Length];
        var db = new double[b.Length];

        double Forward()
        {
            Matrix.Multiply(new ReadOnlyTensorSpan<double>(x, [4, 2]), new ReadOnlyTensorSpan<double>(w, [2, 3]),
                new TensorSpan<double>(logits, [4, 3]));
            for (var i = 0; i < logits.Length; i++)
            {
                logits[i] += b[i % 3];
            }

            return Evaluate(logits, [2, 1, 0, 1], dy);
        }

        Forward();
        var derivative = new ReadOnlyTensorSpan<double>(dy, [4, 3]);
        Matrix.Multiply(derivative, new ReadOnlyTensorSpan<double>(w, [2, 3]),
            new TensorSpan<double>(dx, [4, 2]), 1, 0, transposeRight: true);
        Matrix.Multiply(new ReadOnlyTensorSpan<double>(x, [4, 2]), derivative,
            new TensorSpan<double>(dw, [2, 3]), 1, 0, transposeLeft: true);
        for (var i = 0; i < dy.Length; i++)
        {
            db[i % 3] += dy[i];
        }

        Check(x, dx);
        Check(w, dw);
        Check(b, db);

        void Check(double[] values, double[] expected)
        {
            const double h = 1e-5;
            for (var i = 0; i < values.Length; i++)
            {
                var original = values[i];
                values[i] = original + h;
                var upper = Forward();
                values[i] = original - h;
                var lower = Forward();
                values[i] = original;
                Assert.Equal((upper - lower) / (2 * h), expected[i], 1e-9);
            }
        }
    }

    [Fact]
    public void LargeBatchDirectionalDerivativeAndConcurrentEvaluationsAgree()
    {
        const int rows = 257;
        const int classes = 17;
        var random = new Philox(871);
        var scores = new double[rows * classes];
        var direction = new double[scores.Length];
        var labels = Enumerable.Range(0, rows).Select(i => i % classes).ToArray();
        for (var i = 0; i < scores.Length; i++)
        {
            scores[i] = 20 * random.NextDouble() - 10;
            direction[i] = random.NextDouble() - 0.5;
        }

        var gradient = new double[scores.Length];
        var loss = Evaluate(scores, labels, gradient);
        var expected = gradient.Zip(direction, (g, d) => g * d).Sum();
        const double h = 1e-4;
        var above = scores.Zip(direction, (x, d) => x + h * d).ToArray();
        var below = scores.Zip(direction, (x, d) => x - h * d).ToArray();
        var difference = Evaluate(above, labels, above) - Evaluate(below, labels, below);
        Assert.Equal(expected, difference / (2 * h), 1e-9);

        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 2 }, _ =>
        {
            var actual = new double[scores.Length];
            Assert.Equal(loss, Evaluate(scores, labels, actual));
            Assert.Equal(gradient, actual);
        });
    }

    [Fact]
    public void WarmEvaluationsDoNotAllocate()
    {
        double[] scores = [1, 2, 3, 4];
        double[] targets = [4, 0, 1, 2];
        // Build every input here, not in Run. In a Debug build, each use of constants such as [0, 1]
        // as a ReadOnlySpan<int> allocates.
        int[] binaryLabels = [0, 0, 1, 1];
        int[] classLabels = [0, 1];
        nint[] shape = [2, 2];
        var gradient = new double[4];
        void Run()
        {
            Losses.HalfSquaredError<double>(scores, targets, gradient);
            Losses.BinaryCrossEntropyFromLogits<double>(scores, binaryLabels, gradient);
            Losses.CrossEntropyFromLogits(new ReadOnlyTensorSpan<double>(scores, shape), classLabels,
                new TensorSpan<double>(gradient, shape));
        }

        Assert.Equal(0, AllocationCounter.Allocated(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                Run();
            }

            return gradient;
        }));
    }

    private static double Evaluate(double[] logits, int[] labels, double[] gradient,
        LossReduction reduction = LossReduction.Mean)
    {
        nint[] shape = [labels.Length, logits.Length / labels.Length];
        return Losses.CrossEntropyFromLogits(new ReadOnlyTensorSpan<double>(logits, shape), labels,
            new TensorSpan<double>(gradient, shape), reduction);
    }
}
