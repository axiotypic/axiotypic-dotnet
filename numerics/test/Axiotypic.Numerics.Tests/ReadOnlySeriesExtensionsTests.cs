// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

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
