// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class TensorReductionTests
{
    [Fact]
    public void Int32SumsAndMeansAreExactAcrossSimdBoundaries()
    {
        var width = Vector<int>.Count;
        foreach (var length in new[] { 1, width - 1, width, width + 1, 3 * width + 5, 1025 })
        {
            var values = new int[length * 2];
            long sum = 0;
            for (var i = 0; i < length; i++)
            {
                values[2 * i] = int.MaxValue;
                values[(2 * i) + 1] = i % 3 == 0 ? int.MaxValue : int.MinValue;
                sum += values[(2 * i) + 1];
            }

            var input = values.AsReadOnlyTensorSpan([1, length, 2]);
            var output = new double[2];
            TensorStatistics.SumChecked(input, 1, output);
            Assert.Equal<double[]>([(double)length * int.MaxValue, sum], output);
            TensorStatistics.Mean(input, 1, output);
            Assert.Equal<double[]>([int.MaxValue, (double)sum / length], output);
        }
    }

    [Theory]
    [InlineData(1e200)]
    [InlineData(1e-200)]
    public void StridedStandardDeviationSurvivesUnrepresentableVariance(double scale)
    {
        double[] values = [-scale, double.MaxValue, 0, double.MaxValue, scale, double.MaxValue];
        var input = values.AsReadOnlyTensorSpan([1, 3, 2]);
        var output = new double[2];
        TensorStatistics.Mean(input, 1, output);
        Assert.Equal<double[]>([0, double.MaxValue], output);
        TensorStatistics.StandardDeviation(input, 1, output);
        Assert.Equal(1, output[0] / scale, 2e-15);
        Assert.Equal(0, output[1]);
        TensorStatistics.PopulationStandardDeviation(input, 1, output);
        Assert.Equal(Math.Sqrt(2.0 / 3), output[0] / scale, 2e-15);
        Assert.Equal(0, output[1]);
    }

    [Fact]
    public void FloatingSumsKeepTheSpanOrderThroughCancellation()
    {
        double[] sample = [1e16, 1, -1e16, 3, 4, 7, 8, 9, -11];
        var padded = new double[2 * sample.Length];
        for (var i = 0; i < sample.Length; i++)
        {
            padded[2 * i] = sample[i];
            padded[(2 * i) + 1] = double.NaN;
        }

        var input = padded.AsReadOnlyTensorSpan([1, sample.Length, 2]);
        var output = new double[2];
        TensorStatistics.SumChecked(input, 1, output);
        Assert.Equal(Stats.SumChecked<double, double>(sample), output[0]);
        Assert.True(double.IsNaN(output[1]));
        TensorStatistics.Mean(input, 1, output);
        Assert.Equal(Stats.Mean(sample), output[0]);
        Assert.True(double.IsNaN(output[1]));
    }

    [Fact]
    public void SmallDifferencesNearIntegerLimitsSurviveGathering()
    {
        const long x = long.MaxValue;
        const long y = long.MinValue;
        long[] values = [x - 2, y + 4, x - 1, y + 2, x, y];
        var input = values.AsReadOnlyTensorSpan([3, 1, 2]);
        var output = new double[2];
        TensorStatistics.Variance(input, 0, output);
        Assert.Equal<double[]>([1, 4], output);
        TensorStatistics.StandardDeviation(input, 0, output);
        Assert.Equal<double[]>([1, 2], output);
    }

    [Fact]
    public void BroadcastDimensionsCanBeReducedOrRetained()
    {
        int[] values = [2, 3, 5, 7, 11, 13, 17, 19];
        var input = values.AsReadOnlyTensorSpan([2, 2, 2], [2, 0, 1]);
        var output = new double[4];
        TensorStatistics.SumChecked(input, 1, output);
        Assert.Equal<double[]>([4, 6, 10, 14], output);
        TensorStatistics.Mean(input, 2, output);
        Assert.Equal<double[]>([2.5, 2.5, 6, 6], output);
        TensorStatistics.Variance(input, 1, output);
        Assert.Equal(new double[4], output);
        TensorStatistics.PopulationSkewness(input, 1, output);
        Assert.All(output, x => Assert.True(double.IsNaN(x)));
        TensorStatistics.PopulationKurtosis(input, 1, output);
        Assert.All(output, x => Assert.True(double.IsNaN(x)));
    }

    [Fact]
    public void MissingValuesAndInfinitiesStayInTheirOwnVectors()
    {
        NaInt<int>[] values = [1, 2, 3, 4, 2, NaInt<int>.Na, 4, 5, 3, 4, 5, 6, 4, 5, 6, 7];
        var input = values.AsReadOnlyTensorSpan([4, 2, 2]);
        var output = new double[4];
        TensorStatistics.SumChecked(input, 0, output);
        Assert.Equal<double[]>([10, double.NaN, 18, 22], output);
        TensorStatistics.StandardDeviation(input, 0, output);
        Assert.True(double.IsNaN(output[1]));
        Assert.Equal(Math.Sqrt(5.0 / 3), output[2], 2e-15);
        TensorStatistics.Skewness(input, 0, output);
        Assert.Equal<double[]>([0, double.NaN, 0, 0], output);
        TensorStatistics.Kurtosis(input, 0, output);
        Assert.True(double.IsNaN(output[1]));
        Assert.Equal(-1.2, output[3], 2e-14);

        NaFloat<double>[] floating = [1, NaFloat<double>.Na, 2, double.NegativeInfinity, 3, 4, 5, 6];
        var other = floating.AsReadOnlyTensorSpan([2, 2, 2]);
        TensorStatistics.Mean(other, 2, output);
        Assert.Equal<double[]>([double.NaN, double.NegativeInfinity, 3.5, 5.5], output);
        TensorStatistics.PopulationVariance(other, 2, output);
        Assert.Equal<double[]>([double.NaN, double.NaN, 0.25, 0.25], output);
    }

    [Fact]
    public void EmptyVectorsAndEmptyResultsHaveDistinctSemantics()
    {
        var empty = Array.Empty<double>();
        var tensor = empty.AsReadOnlyTensorSpan([2, 0, 3]);
        double[] output = [1, 2, 3, 4, 5, 6, 7];
        TensorStatistics.Mean(tensor, 2, output);
        TensorStatistics.Mean(empty.AsReadOnlyTensorSpan([50000, 50000, 0, 2]), 3, output);
        Assert.Equal<double[]>([1, 2, 3, 4, 5, 6, 7], output);
        TensorStatistics.SumChecked(tensor, 1, output);
        Assert.Equal<double[]>([0, 0, 0, 0, 0, 0, 7], output);
        Assert.Throws<NumericsArgumentException>(() =>
            TensorStatistics.Mean(empty.AsReadOnlyTensorSpan([2, 0, 3]), 1, output));
        Assert.Throws<NumericsArgumentException>(() =>
            TensorStatistics.PopulationVariance(empty.AsReadOnlyTensorSpan([2, 0, 3]), 1, output));
    }

    [Fact]
    public void InvalidShapesAndShortSamplesLeaveTheDestinationAlone()
    {
        int[] values = [1, 2, 3, 4, 5, 6];
        double[] output = [-1, -2, -3, -4, -5, -6];
        Assert.Throws<ArgumentOutOfRangeException>(() => TensorStatistics.Mean<int>(default, 0, output));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TensorStatistics.Mean(values.AsReadOnlyTensorSpan([1, 2, 3]), -1, output));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TensorStatistics.Mean(values.AsReadOnlyTensorSpan([1, 2, 3]), 3, output));
        Assert.Throws<NumericsArgumentException>(() =>
            TensorStatistics.Mean(values.AsReadOnlyTensorSpan([1, 2, 3]), 0, output.AsSpan(0, 5)));
        Assert.Throws<NumericsArgumentException>(() =>
            TensorStatistics.StandardDeviation(values.AsReadOnlyTensorSpan([1, 2, 3]), 0, output));
        Assert.Throws<NumericsArgumentException>(() =>
            TensorStatistics.Skewness(values.AsReadOnlyTensorSpan([1, 2, 3]), 1, output));
        Assert.Throws<NumericsArgumentException>(() =>
            TensorStatistics.Kurtosis(values.AsReadOnlyTensorSpan([1, 2, 3]), 2, output));
        Assert.Equal<double[]>([-1, -2, -3, -4, -5, -6], output);
    }

    [Fact]
    public void OverlapChecksIncludeTheLastLogicalElementButExcludePaddingAndUnusedCapacity()
    {
        double[] data = [-1, 1, 2, 3, 4, -1, -1, -1, -1, 5, 6, 7, 8, -1, -1, -1];
        var original = data.ToArray();
        Assert.Throws<NumericsArgumentException>(() =>
            TensorStatistics.Mean(data.AsReadOnlyTensorSpan(1, [2, 2, 2], [8, 2, 1]), 0, data.AsSpan(12)));
        Assert.Equal(original, data);
        var input = data.AsReadOnlyTensorSpan(1, [2, 2, 2], [8, 2, 1]);
        TensorStatistics.Mean(input, 0, data.AsSpan(5));
        Assert.Equal<double[]>([-1, 1, 2, 3, 4, 3, 4, 5, 6, 5, 6, 7, 8, -1, -1, -1], data);
    }

    [Fact]
    public void HighRankTraversalPreservesTheRemainingAxisOrder()
    {
        var shape = Enumerable.Repeat((nint)1, 40).ToArray();
        shape[1] = shape[19] = shape[38] = 2;
        int[] data = [1, 2, 3, 4, 5, 6, 7, 8];
        var output = new double[4];
        TensorStatistics.Mean(data.AsReadOnlyTensorSpan(shape), 19, output);
        Assert.Equal<double[]>([2, 3, 6, 7], output);
    }

    [Fact]
    public void RepeatedRowsAndANeighboringFirstDimensionKeepTheirOrder()
    {
        // Each vector repeats one value.
        double[] data = [.. Enumerable.Range(0, 24)];
        var output = new double[6];
        var repeated = new ReadOnlyTensorSpan<double>(data, [5, 3], [0, 1]);
        TensorStatistics.Mean(repeated, 0, output);
        Assert.Equal<double[]>([0, 1, 2, 0, 0, 0], output);
        TensorStatistics.Variance(repeated, 0, output);
        Assert.Equal(new double[6], output);

        // The results are in the order of the second dimension, whose elements are not neighbors.
        TensorStatistics.Mean(new ReadOnlyTensorSpan<double>(data, [3, 2, 4], [1, 3, 6]), 2, output);
        Assert.Equal<double[]>([9, 12, 10, 13, 11, 14], output);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void NeighboringVectorsHaveTheBitsOfEachVectorAlone(bool isTransposed, int columnStep)
    {
        // The columns fill no vector, one vector and several, with and without some left over.
        foreach (var columns in new[] { 1, 2, 3, 7, 8, 19 })
        {
            foreach (var rows in new[] { 2, 3, 7, 8, 9, 16, 29 })
            {
                AssertBothBatches(rows, columns);
            }
        }

        void AssertBothBatches(int rows, int columns)
        {
            var rowStep = (columns * columnStep) + 2;
            var data = new double[2 * rows * rowStep];
            Array.Fill(data, double.NaN);
            var random = new Pcg64Dxsm((ulong)((100 * rows) + columns));

            for (var i = 0; i < 2 * rows * columns; i++)
            {
                var (batch, row, column) = (i / rows / columns, i / columns % rows, i % columns);
                At(batch, row, column) = GetValue(row, column, random.NextDouble());
            }

            // One column of each batch lacks a value, which must not reach its neighbors.
            At(0, rows - 1, columns / 2) = BitConverter.Int64BitsToDouble(0x7ff8000000000001);
            At(1, 0, columns - 1) = double.NegativeInfinity;

            nint step = columns == 1 ? 0 : columnStep;
            var input = isTransposed
                ? data.AsReadOnlyTensorSpan([2, columns, rows], [rows * rowStep, step, rowStep])
                : data.AsReadOnlyTensorSpan([2, rows, columns], [rows * rowStep, rowStep, step]);
            var dimension = isTransposed ? 2 : 1;
            var output = new double[(2 * columns) + 1];
            output[^1] = -1;

            TensorStatistics.Mean(input, dimension, output);
            AssertVectors(Stats.Mean<double, double>);
            TensorStatistics.Variance(input, dimension, output);
            AssertVectors(static vector => Stats.Variance<double, double>(vector));
            TensorStatistics.PopulationVariance(input, dimension, output);
            AssertVectors(static vector => Stats.PopulationVariance<double, double>(vector));
            TensorStatistics.StandardDeviation(input, dimension, output);
            AssertVectors(Stats.StandardDeviation<double, double>);
            TensorStatistics.PopulationStandardDeviation(input, dimension, output);
            AssertVectors(Stats.PopulationStandardDeviation<double, double>);
            Assert.Equal(-1, output[^1]);

            ref double At(int batch, int row, int column) =>
                ref data[(((batch * rows) + row) * rowStep) + (column * columnStep)];

            void AssertVectors(Func<ReadOnlySpan<double>, double> statistic)
            {
                for (var i = 0; i < 2 * columns; i++)
                {
                    double[] vector = [.. Enumerable.Range(0, rows).Select(row => At(i / columns, row, i % columns))];
                    Assert.Equal(BitConverter.DoubleToInt64Bits(statistic(vector)), BitConverter.DoubleToInt64Bits(output[i]));
                }
            }
        }

        // The largest and smallest values need more care than the others. The largest have sums that overflow in both
        // directions, so that adding them gives NaN although no value is missing. A variance of values that are close
        // together depends on the correction for the rounding of the mean.
        static double GetValue(int row, int column, double random) => (column % 8) switch
        {
            2 => 1.0 + (1e-8 * random),
            3 => (row % 2 == 0 ? double.MaxValue : double.MinValue) * (0.9 + (0.1 * random)),
            4 => 1e200 * random,
            5 => 1e-200 * random,
            _ => random - 0.3,
        };
    }
}
