// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public sealed class ReadOnlySeriesExtensionsTests
{
    [Fact]
    public void CastToSeriesWithElementType_WithMismatchedType_ShouldThrowInvalidDataException()
    {
        // Arrange
        var series = ReadOnlySeries.Create([1, 2, 3], "Test Series");

        // Act
        void Act() => series.CastToSeriesWithElementType<string>();

        // Assert
        _ = Assert.Throws<InvalidDataException>(Act);
    }
}
