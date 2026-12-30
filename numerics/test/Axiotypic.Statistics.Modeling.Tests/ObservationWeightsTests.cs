// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Modeling;

public sealed class ObservationWeightsTests
{
    [Fact]
    public void TheWeightsAreCopies()
    {
        int[] counts = [3, 0, 2];
        double[] precisions = [1, 0.5, 4];
        var frequency = ObservationWeights.Frequency(counts);
        var precision = ObservationWeights.Precision(precisions);
        var both = ObservationWeights.Combine(frequency, precision);
        counts[0] = 9;
        precisions[0] = 9;

        Assert.Equal([3, 0, 2], frequency.Frequencies);
        Assert.True(frequency.Precisions.IsEmpty);
        Assert.Equal([1, 0.5, 4], precision.Precisions);
        Assert.True(precision.Frequencies.IsEmpty);
        Assert.Equal([3, 0, 2], both.Frequencies);
        Assert.Equal([1, 0.5, 4], both.Precisions);
        Assert.Equal((3, 3, 3), (frequency.Count, precision.Count, both.Count));
        Assert.Empty(both.Missing);
    }

    [Fact]
    public void WholeNumbersOfAnyTypeAreFrequencies()
    {
        Assert.Equal([2, 1], ObservationWeights.Frequency([2d, 1d]).Frequencies);
        Assert.Equal([2, 1], ObservationWeights.Frequency([2L, 1L]).Frequencies);
        Assert.Equal([2, 1], ObservationWeights.Precision([2, 1]).Precisions);
        Assert.Equal([0.1], ObservationWeights.Precision([0.1m]).Precisions);
    }

    [Fact]
    public void MissingWeightsKeepTheirNameAndRow()
    {
        var copies = ObservationWeights.Frequency(Series.Create([double.NaN, 2, 0], name: "copies"));
        var inverse = ObservationWeights.Precision(Series.Create([1d, 2, double.NaN], name: "inverse variance"));
        Assert.Equal([0, 2, 0], copies.Frequencies);
        Assert.Equal([1, 2, double.NaN], inverse.Precisions);
        Assert.Equal([new("copies", 0), new("inverse variance", 2)], ObservationWeights.Combine(copies, inverse).Missing);

        // The missing count could be positive, so these zeros are not yet a mistake.
        Assert.Equal([new("frequency", 1)], ObservationWeights.Frequency([0, double.NaN]).Missing);
        Assert.Equal([new("precision", 0)], ObservationWeights.Precision([double.NaN, 1]).Missing);
    }

    [Theory]
    [InlineData(-1d, "at row 1")]
    [InlineData(1.5, "at row 1")]
    [InlineData(double.PositiveInfinity, "at row 1")]
    [InlineData(2147483648d, "at row 1")]
    public void AFrequencyMustBeAWholeNumber(double value, string row)
    {
        var error = Assert.Throws<ArgumentException>("counts", () => ObservationWeights.Frequency([1, value]));
        Assert.Contains(row, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-2d)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void APrecisionMustBePositiveAndFinite(double value)
    {
        var error = Assert.Throws<ArgumentException>("precisions", () => ObservationWeights.Precision([1, value]));
        Assert.Contains("at row 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThereMustBeAnObservation()
    {
        Assert.Throws<ArgumentException>("counts", () => ObservationWeights.Frequency([0, 0]));
        Assert.Throws<ArgumentOutOfRangeException>("counts", () => ObservationWeights.Frequency([]));
        Assert.Throws<ArgumentOutOfRangeException>("precisions", () => ObservationWeights.Precision([]));
        Assert.Throws<ArgumentNullException>("counts", () => ObservationWeights.Frequency((IReadOnlySeries<int>)null!));
        Assert.Throws<ArgumentNullException>("precisions", () => ObservationWeights.Precision((IReadOnlySeries<double>)null!));
    }

    [Fact]
    public void EachKindGoesInItsOwnPlace()
    {
        var frequency = ObservationWeights.Frequency([1, 2]);
        var precision = ObservationWeights.Precision([1d, 2]);
        var both = ObservationWeights.Combine(frequency, precision);
        Assert.Throws<ArgumentException>("precision", () => ObservationWeights.Combine(frequency, frequency));
        Assert.Throws<ArgumentException>("frequency", () => ObservationWeights.Combine(precision, precision));
        Assert.Throws<ArgumentException>("frequency", () => ObservationWeights.Combine(both, precision));
        Assert.Throws<ArgumentException>("precision", () => ObservationWeights.Combine(frequency, both));
        Assert.Throws<ArgumentException>("precision",
            () => ObservationWeights.Combine(frequency, ObservationWeights.Precision([1d, 2, 3])));
        Assert.Throws<ArgumentNullException>("frequency", () => ObservationWeights.Combine(null!, precision));
        Assert.Throws<ArgumentNullException>("precision", () => ObservationWeights.Combine(frequency, null!));
    }
}
