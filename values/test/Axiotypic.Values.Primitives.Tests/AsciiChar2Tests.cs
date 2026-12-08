// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Values.Primitives;

public class AsciiChar2Tests
{
    [Fact]
    public void TryParse_WithInvalidLength_ShouldReturnFalse()
    {
        // Arrange
        var input = "abc"u8.ToArray();

        // Act
        var result = AsciiChar2.TryParse(input, default, out var value);

        // Assert
        Assert.False(result);
        Assert.Equal(default, value);
    }

    [Fact]
    public void TryParse_WithInvalidChars_ShouldReturnFalse()
    {
        // Arrange
        const char ch = (char)129;
        Span<char> input = [ch, ch];

        // Act
        var result = AsciiChar2.TryParse(input, default, out var value);

        // Assert
        Assert.False(result);
        Assert.Equal(default, value);
    }

    [Fact]
    public void TryParse_WithTooManyValidChars_ShouldReturnFalse()
    {
        // Act
        var result = AsciiChar2.TryParse("abc"u8, default, out var value);

        // Assert
        Assert.False(result);
        Assert.Equal(default, value);
    }

    [Fact]
    public void Ctor_ByteSpan_WithNonAsciiByte_ShouldThrow()
    {
        // Arrange
        byte[] input = [0xFF, 0x41];

        // Act
        void Act() => _ = new AsciiChar2(input);

        // Assert
        _ = Assert.Throws<ArgumentOutOfRangeException>(Act);
    }
}
