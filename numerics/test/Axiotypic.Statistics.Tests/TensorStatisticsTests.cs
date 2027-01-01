// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics;

public sealed class TensorStatisticsTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ReductionsMatchSpansAndIgnorePadding(int stride)
    {
        double[] values = [6, 2, 4, 3, 2, 6];
        var sample = Vector(values, stride);
        Assert.Equal(Stats.Mean(values), Stats.Mean(sample));
        Assert.Equal(Stats.GeometricMean(values), Stats.GeometricMean(sample));
        Assert.Equal(Stats.HarmonicMean(values), Stats.HarmonicMean(sample));
        Assert.Equal(Stats.Median(values), Stats.Median(sample));
        Assert.Equal(2, Stats.Mode(sample));
        Assert.Equal(Stats.Variance(values), Stats.Variance(sample));
        Assert.Equal(Stats.PopulationVariance(values, 4), Stats.PopulationVariance(sample, 4));
        Assert.Equal(Stats.StandardDeviation(values), Stats.StandardDeviation(sample));
        Assert.Equal(Stats.PopulationStandardDeviation(values),
            Stats.PopulationStandardDeviation(sample));
        Assert.Equal(Stats.Skewness(values), Stats.Skewness(sample));
        Assert.Equal(Stats.PopulationSkewness(values), Stats.PopulationSkewness(sample));
        Assert.Equal(Stats.Kurtosis(values), Stats.Kurtosis(sample));
        Assert.Equal(Stats.PopulationKurtosis(values), Stats.PopulationKurtosis(sample));
        Assert.Equal(Stats.Describe(values), Stats.Describe(sample));
        Assert.Equal(Stats.SumChecked(values), Stats.SumChecked(sample));
        Assert.Equal(Stats.Quantile(values, 0.25), Stats.Quantile(sample, 0.25));
        Assert.Equal(6, sample[0]);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(33, 2)]
    [InlineData(257, 17)]
    [InlineData(4096, 3)]
    public void StridedCopiesStartAtTheViewAndEndAtTheLastSelectedElement(int length, int stride)
    {
        const int offset = 7;
        var data = new int[offset + ((length - 1) * stride) + 1];
        Array.Fill(data, int.MaxValue);
        var expected = new int[length];
        for (var i = 0; i < length; i++)
        {
            data[offset + (i * stride)] = expected[i] = stride == 0 ? 42 : i % 71;
        }

        var view = data.AsReadOnlyTensorSpan(offset, [length], [stride]);
        Assert.Equal(Stats.SumChecked(expected), Stats.SumChecked(view));
        Assert.Equal(Stats.Describe<int, double>(expected), Stats.Describe<int, double>(view));
    }

    [Fact]
    public void DifferentSampleTypesKeepTheirNumericPrecision()
    {
        long[] large = [long.MaxValue - 2, 0, long.MaxValue - 1, 0, long.MaxValue];
        var x = large.AsReadOnlyTensorSpan([3], [2]);
        var y = Vector([1, 2, 3], 2);
        Assert.Equal(1, Stats.Variance<long, double>(x));
        Assert.Equal(1, Stats.PearsonCorrelation<long, double, double>(x, y), 14);
        Assert.Equal(1, Stats.SpearmanCorrelation<long, double, double>(x, y), 14);
        Assert.Equal(1, LinearRegression.Fit(x, y).Slope);
    }

    [Fact]
    public void NumericalContractsHoldForStridedSamples()
    {
        var huge = Vector([double.MaxValue, double.MaxValue], 2);
        Assert.Equal(double.MaxValue, Stats.Mean(huge));

        double[] values = [1e16, 1, -1e16, 3];
        foreach (var method in Enum.GetValues<SummationCompensation>())
        {
            Assert.Equal(Stats.SumChecked(values, method), Stats.SumChecked(Vector(values, 2), method));
        }

        int[] integers = [int.MaxValue, 0, 1];
        Assert.Equal(2147483648L, Stats.SumChecked<int, long>(integers.AsReadOnlyTensorSpan([2], [2])));
        _ = Assert.Throws<OverflowException>(() => Stats.SumChecked(integers.AsReadOnlyTensorSpan([2], [2])));

        NaInt<int>[] missing = [1, 0, NaInt<int>.Na];
        Assert.True(double.IsNaN(Stats.Mean<NaInt<int>, double>(missing.AsReadOnlyTensorSpan([2], [2]))));
        _ = Assert.Throws<OverflowException>(() =>
            Stats.Mean<NaInt<int>, int>(missing.AsReadOnlyTensorSpan([2], [2])));
    }

    [Fact]
    public void EmptyAndBroadcastSamplesRespectLogicalLengths()
    {
        var empty = ReadOnlySeries<double>.Empty.AsReadOnlyTensorSpan();
        Assert.Equal(0, Stats.SumChecked(empty));
        _ = Assert.Throws<EmptySequenceException>(() =>
            Stats.Mean(ReadOnlySeries<int>.Empty.AsReadOnlyTensorSpan()));
        _ = Assert.Throws<EmptySequenceException>(() => Stats.Mean<int>(default));
        int[] repeated = [5, 99, 99];
        Assert.Equal(15, Stats.SumChecked(repeated.AsReadOnlyTensorSpan([3], [0])));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void QuantilesUseLogicalInputAndOutputOrder(int stride)
    {
        var sample = Vector([5, 3, 2, 4, 1], stride);
        double[] buffer = [-1, -1, -1, -1, -1, -1];
        var cuts = buffer.AsTensorSpan([3], [stride]);
        Stats.Quantiles(sample, cuts);
        Assert.Equal(2, cuts[0]);
        Assert.Equal(3, cuts[1]);
        Assert.Equal(4, cuts[2]);

        Stats.Quantiles(sample, Vector([1, 0, 0.5], stride), cuts);
        Assert.Equal(5, cuts[0]);
        Assert.Equal(1, cuts[1]);
        Assert.Equal(3, cuts[2]);
        if (stride == 2)
        {
            Assert.Equal([5, -1, 1, -1, 3, -1], buffer);
        }

        Span<double> target = stackalloc double[3];
        Stats.Quantiles(sample, target);
        Assert.True(target.SequenceEqual([2, 3, 4]));
        Stats.Quantiles(sample, [0, 0.5, 1], target);
        Assert.True(target.SequenceEqual([1, 3, 5]));
    }

    [Fact]
    public void QuantilesAllowInputOverlapAndMedianSortsOnlyTheSelectedElements()
    {
        int[] values = [5, -1, 2, -1, 1, -1, 4, -1, 3];
        var view = values.AsTensorSpan([5], [2]);
        var median = Stats.Median<int, double, Comparer<int>>(view, Comparer<int>.Default);
        Assert.Equal(3, median);
        Assert.Equal([1, -1, 2, -1, 3, -1, 4, -1, 5], values);

        double[] buffer = [1, -1, 2, -1, 3, -1, 4];
        var cuts = buffer.AsTensorSpan([2], [2]);
        Stats.Quantiles(buffer.AsReadOnlyTensorSpan([4], [2]), [0.75, 0.25], cuts);
        Assert.Equal([3.25, -1, 1.75, -1, 3, -1, 4], buffer);
        Stats.Quantiles<int, double>(view, [0.5, 1.0], cuts);
        Assert.Equal(3, cuts[0]);
        Assert.Equal(5, cuts[1]);
    }

    [Fact]
    public void InvalidTensorShapesAreRejectedBeforeWriting()
    {
        double[] data = [1, 2, 3, 4];
        _ = Assert.Throws<NumericsArgumentException>(() => Stats.Mean(data.AsReadOnlyTensorSpan([2, 2])));
        _ = Assert.Throws<NumericsArgumentException>(() =>
            Stats.Quantiles(data.AsReadOnlyTensorSpan(), data.AsTensorSpan([2, 2])));
        _ = Assert.Throws<NumericsArgumentException>(() =>
            Stats.Quantiles(data.AsReadOnlyTensorSpan(), data.AsTensorSpan([3], [0])));
        _ = Assert.Throws<NumericsArgumentException>(() =>
            Stats.Quantiles(data.AsReadOnlyTensorSpan(), [0.5], data.AsTensorSpan([2], [2])));

        // The in-place median writes to its input, which has its own parameter name.
        _ = Assert.Throws<NumericsArgumentException>("span", () =>
            Stats.Median<double, double, Comparer<double>>(
                data.AsTensorSpan([2, 2]), Comparer<double>.Default));
        _ = Assert.Throws<NumericsArgumentException>("span", () =>
            Stats.Median<double, double, Comparer<double>>(
                data.AsTensorSpan([3], [0]), Comparer<double>.Default));
        Assert.Equal([1, 2, 3, 4], data);
    }

    [Fact]
    public void SamplesRejectInvalidLengthsBeforeCopyingBroadcastValues()
    {
        double[] data = [1, 2, 3];
        Assert.Throws<NumericsArgumentException>(() => Stats.PearsonCorrelation(Long(), Short()));
        Assert.Throws<NumericsArgumentException>(() => Stats.CorrelationRatio(Short(), Long()));
        Assert.Throws<NumericsArgumentException>(() => LinearRegression.Fit(Long(), Short()));
        Assert.Throws<NumericsArgumentException>(() => TTest.Paired(Short(), Long()));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit(Long(), Short()));
        Assert.Throws<NumericsArgumentException>(() =>
            PermutationTest.Paired(Short(), Long(), (_, _) => 0, 1, new Philox(5)));
        Assert.Throws<NumericsArgumentException>(() =>
            PermutationTest.Pairings(Long(), Short(), (_, _) => 0, 1, seed: 5, maxDegreeOfParallelism: 1,
                cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<OverflowException>(() =>
            PermutationTest.TwoSample(Long(), Short(), (_, _) => 0, 1, new Philox(5)));
        Assert.Throws<OverflowException>(() => KolmogorovSmirnovTest.TwoSample(Long(), Short()));
        Assert.Throws<OverflowException>(() => KolmogorovSmirnovTest.TwoSample(Short(), Long()));
        Assert.Throws<EmptySequenceException>(() =>
            PermutationTest.Paired(Long(), Array.Empty<double>().AsReadOnlyTensorSpan(), (_, _) => 0, 1, new Philox(5)));

        ReadOnlyTensorSpan<double> Long() => new(data, [int.MaxValue], [0]);
        ReadOnlyTensorSpan<double> Short() => data.AsReadOnlyTensorSpan();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void InferenceAndCorrelationMatchTheOriginalSamples(int stride)
    {
        double[] x = [5, 1, 1, 2, 3];
        double[] y = [3, 4, 2, 6, 5];
        var a = Vector(x, stride);
        var b = Vector(y, stride);
        Assert.Equal(Stats.PearsonCorrelation(x, y), Stats.PearsonCorrelation(a, b));
        Assert.Equal(Stats.SpearmanCorrelation(x, y), Stats.SpearmanCorrelation(a, b));
        Assert.Equal(Stats.KendallCorrelation(x, y), Stats.KendallCorrelation(a, b));
        Assert.Equal(Stats.DistanceCorrelation(x, y), Stats.DistanceCorrelation(a, b));
        Assert.Equal(
            Stats.BiasCorrectedSquaredDistanceCorrelation(x, y),
            Stats.BiasCorrectedSquaredDistanceCorrelation(a, b));
        Assert.Equal(Stats.CorrelationRatio(x, y), Stats.CorrelationRatio(a, b));
        Assert.Equal(LinearRegression.Fit(x, y), LinearRegression.Fit(a, b));
        Assert.Equal(TTest.OneSample(x, 2), TTest.OneSample(a, 2));
        Assert.Equal(TTest.Paired(x, y, 1), TTest.Paired(a, b, 1));
        Assert.Equal(TTest.TwoSample(x, y, equalVariances: true), TTest.TwoSample(a, b, equalVariances: true));
        Assert.Equal(ShapiroWilkTest.Normality(x), ShapiroWilkTest.Normality(a));
        Assert.Equal(ChiSquaredTest.GoodnessOfFit(x), ChiSquaredTest.GoodnessOfFit(a));
        double[] expected = [2, 2, 2, 2, 4];
        Assert.Equal(ChiSquaredTest.GoodnessOfFit(x, expected, 1),
            ChiSquaredTest.GoodnessOfFit(a, Vector(expected, stride), 1));
        Assert.Equal(Bootstrap.Mean(x, 17, new Philox(5)), Bootstrap.Mean(a, 17, new Philox(5)));
    }

    private static ReadOnlyTensorSpan<double> Vector(double[] data, int stride)
    {
        var padded = new double[1 + (stride * data.Length)];
        Array.Fill(padded, double.NaN);
        for (var i = 0; i < data.Length; i++)
        {
            padded[1 + (stride * i)] = data[i];
        }

        return padded.AsReadOnlyTensorSpan(1, [data.Length], [stride]);
    }
}
