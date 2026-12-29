// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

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

    [Fact]
    public void Constructors_KeepTheCharactersInOrder()
    {
        var a = (AsciiChar)'a';
        var b = (AsciiChar)'b';

        Assert.Equal("ab", new AsciiChar2(a, b).ToString());
        Assert.Equal("ab", new AsciiChar2((a, b)).ToString());
        Assert.Equal("ab", new AsciiChar2([a, b]).ToString());
        Assert.Equal("ab", new AsciiChar2('a', 'b').ToString());
        Assert.Equal("ab", new AsciiChar2(('a', 'b')).ToString());
        Assert.Equal("ab", new AsciiChar2("ab").ToString());
        Assert.Equal("ab", new AsciiChar2((byte)'a', (byte)'b').ToString());
        Assert.Equal("ab", new AsciiChar2(((byte)'a', (byte)'b')).ToString());
        Assert.Equal("ab", new AsciiChar2("ab"u8).ToString());
        Assert.Equal(new Char2('a', 'b'), new AsciiChar2(a, b).ToChar2());

        var (c0, c1) = new AsciiChar2(a, b);
        Assert.Equal((a, b), (c0, c1));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("abc")]
    [InlineData("a\u0080")]
    [InlineData("\u0161b")]
    public void InvalidText_IsRefused(string text)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new AsciiChar2(text));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => (AsciiChar2)text);
        _ = Assert.Throws<FormatException>(() => AsciiChar2.Parse(text, null));
    }

    [Theory]
    [InlineData(null, "a_")]
    [InlineData("", "a_")]
    [InlineData("U", "A_")]
    [InlineData("u", "A_")]
    [InlineData("L", "a_")]
    [InlineData("l", "a_")]
    public void Format_ChangesTheCase(string? format, string expected)
    {
        var value = new AsciiChar2("a_");
        var chars = new char[3];
        var bytes = new byte[3];

        Assert.Equal(expected, value.ToString(format, null));

        Assert.True(value.TryFormat(chars, out var written, format, null));
        Assert.Equal(2, written);
        Assert.Equal(expected + "\0", new string(chars));

        Assert.True(value.TryFormat(bytes, out written, format, null));
        Assert.Equal(2, written);
        Assert.Equal(expected + "\0", System.Text.Encoding.ASCII.GetString(bytes));

        Assert.False(value.TryFormat(chars.AsSpan(0, 1), out written, format, null));
        Assert.Equal(0, written);
        Assert.False(value.TryFormat(bytes.AsSpan(0, 1), out written, format, null));
        Assert.Equal(0, written);

        _ = Assert.Throws<FormatException>(() => value.ToString("x", null));
    }

    [Theory]
    [InlineData("G")]
    [InlineData("g")]
    public void GeneralFormat_KeepsTheOriginalCase(string format)
    {
        var value = new AsciiChar2("aB");
        Span<char> chars = stackalloc char[2];
        Span<byte> bytes = stackalloc byte[2];

        Assert.Equal("aB", value.ToString(format, null));

        Assert.True(value.TryFormat(chars, out var written, format, null));
        Assert.Equal(2, written);
        Assert.Equal("aB", chars.ToString());

        Assert.True(value.TryFormat(bytes, out written, format, null));
        Assert.Equal(2, written);
        Assert.True(bytes.SequenceEqual("aB"u8));
    }

    [Fact]
    public void Casing_ChangesLettersOnly()
    {
        Assert.Equal("Z{", new AsciiChar2("z{").ToUpper().ToString());
        Assert.Equal("z[", new AsciiChar2("Z[").ToLower().ToString());
        Assert.Equal("AB", new AsciiChar2("aB").ToStringUpper());
        Assert.Equal("ab", new AsciiChar2("aB").ToStringLower());
    }

    [Fact]
    public void GetHashCode_DiffersForEveryPairOfCharacters()
    {
        var hashes = new HashSet<int>();

        for (var i = 0; i < 128 * 128; i++)
        {
            Assert.True(hashes.Add(new AsciiChar2((char)(i / 128), (char)(i % 128)).GetHashCode()));
        }
    }

    [Theory]
    [InlineData("ab", "ab", 0, 0)]
    [InlineData("ab", "ac", -1, -1)]
    [InlineData("bb", "ac", 1, 1)]
    [InlineData("ab", "AB", 1, 0)]
    [InlineData("a_", "aB", 1, -1)]
    public void Comparison_IsOrdinal(string x, string y, int expected, int expectedIgnoringCase)
    {
        var left = new AsciiChar2(x);
        var right = new AsciiChar2(y);

        Assert.Equal(expected, Math.Sign(left.CompareTo(right)));
        Assert.Equal(expectedIgnoringCase, Math.Sign(left.CompareToIgnoreCase(right)));
        Assert.Equal(expected < 0, left < right);
        Assert.Equal(expected <= 0, left <= right);
        Assert.Equal(expected > 0, left > right);
        Assert.Equal(expected >= 0, left >= right);
        Assert.Equal(expected == 0, left == right);
        Assert.Equal(expected != 0, left != right);
        Assert.Equal(expected == 0, left.Equals((object)right));
    }

    [Fact]
    public void Equals_NullString_ReturnsFalse()
    {
        var value = (AsciiChar2)"ab";

        Assert.False(value.Equals((string?)null));
        Assert.False(value.EqualsIgnoreCase((string?)null));
        Assert.True(value.Equals("ab"));
        Assert.True(value.EqualsIgnoreCase("AB"));
    }
}
