// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;

namespace Axiotypic.Numerics;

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
        Assert.Equal(SpanPrimitives.SumChecked<double, double>(sample), output[0]);
        Assert.True(double.IsNaN(output[1]));
        TensorStatistics.Mean(input, 1, output);
        Assert.Equal(SpanPrimitives.Mean(sample), output[0]);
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
}
