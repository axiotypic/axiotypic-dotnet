// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public sealed class ReadOnlyDataFrameExtensionsTests
{
    [Fact]
    public void AFailedLookupEscapesAndShortensTheNameOnlyInTheMessage()
    {
        var name = "line\nbreak\u2028" + new string('x', 80);
        var column = ReadOnlySeries.Create([1], name);
        Assert.Same(column, ReadOnlyDataFrame.Create(column).GetRequiredNamedSeries(name));

        var error = Assert.Throws<KeyNotFoundException>(() => ReadOnlyDataFrame.Empty.GetRequiredNamedSeries(name));
        Assert.Contains(@"line\u000abreak\u2028", error.Message, StringComparison.Ordinal);
        Assert.Contains("...'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void GetRequiredNamedSeriesWithElementType_WithValidSeries_ShouldReturnTypedSeries()
    {
        // Arrange
        const string seriesName = "Test Series";
        var expected = ReadOnlySeries.Create([1, 2, 3], seriesName);
        var dataFrame = ReadOnlyDataFrame.Create([expected]);

        // Act
        var series = dataFrame.GetRequiredNamedSeriesWithElementType<int>(seriesName);

        // Assert
        Assert.Same(expected, series);
    }

    [Fact]
    public void GetRequiredNamedSeriesWithElementType_WithMissingSeries_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        var dataFrame = ReadOnlyDataFrame.Create([]);

        // Act
        void Act() => dataFrame.GetRequiredNamedSeriesWithElementType<int>("Missing Series");

        // Assert
        _ = Assert.Throws<KeyNotFoundException>(Act);
    }

    [Fact]
    public void GetRequiredNamedSeriesWithElementType_WithMismatchedType_ShouldThrowInvalidDataException()
    {
        // Arrange
        const string seriesName = "Test Series";
        var dataFrame = ReadOnlyDataFrame.Create([ReadOnlySeries.Create([1, 2, 3], seriesName)]);

        // Act
        void Act() => dataFrame.GetRequiredNamedSeriesWithElementType<string>(seriesName);

        // Assert
        _ = Assert.Throws<InvalidDataException>(Act);
    }
}
