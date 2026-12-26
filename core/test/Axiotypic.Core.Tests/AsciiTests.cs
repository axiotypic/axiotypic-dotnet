// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

public class AsciiTests
{
    [Fact]
    public void IsBetween_RejectsReversedBounds()
    {
        Assert.False(AsciiChar.IsBetween(65, 90, 65));
        Assert.False(AsciiChar.IsBetween(123, 90, 65));
        Assert.True(AsciiChar.IsBetween(65, 65, 65));
        Assert.True(AsciiChar.IsBetween(90, 65, 90));
    }

    [Fact]
    public void Classification_AgreesWithTheAsciiRulesForEveryByte()
    {
        for (var i = 0; i <= byte.MaxValue; i++)
        {
            var c = (char)i;
            var b = (byte)i;
            Assert.Equal(char.IsAsciiLetterUpper(c), AsciiChar.IsUpper(b));
            Assert.Equal(char.IsAsciiLetterUpper(c), AsciiChar.IsLetterUpper(c));
            Assert.Equal(char.IsAsciiLetterLower(c), AsciiChar.IsLower(b));
            Assert.Equal(char.IsAsciiLetterLower(c), AsciiChar.IsLetterLower(c));
            Assert.Equal(char.IsAsciiLetterOrDigit(c), AsciiChar.IsLetterOrDigit(b));
            Assert.Equal(char.IsAscii(c) && char.IsWhiteSpace(c), AsciiChar.IsWhiteSpace(b));
        }
    }

    [Fact]
    public void InvalidCharacters_NameTheCallersArgument()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("asciiUtf16Char", () => AsciiChar.FromChar('é'));
        _ = Assert.Throws<ArgumentOutOfRangeException>("c0", () => new AsciiChar2('é', 'a'));
        _ = Assert.Throws<ArgumentOutOfRangeException>("c1", () => new AsciiChar2((byte)1, (byte)128));
        _ = Assert.Throws<ArgumentOutOfRangeException>("c2", () => new AsciiChar3('a', 'b', 'é'));
        _ = Assert.Throws<ArgumentOutOfRangeException>("span", () => new AsciiChar2("aé"));
        _ = Assert.Throws<ArgumentOutOfRangeException>("span", () => new AsciiChar3("aéb"));
        _ = Assert.Throws<ArgumentOutOfRangeException>("value", () => new AsciiChar2(('é', 'a')));
        _ = Assert.Throws<ArgumentOutOfRangeException>("value", () => new AsciiChar3(('a', 'é', 'c')));
        _ = Assert.Throws<ArgumentOutOfRangeException>("value", () => AsciiChar2.FromString("éa"));
        _ = Assert.Throws<ArgumentOutOfRangeException>("value", () => AsciiChar3.FromString("a"));
        _ = Assert.Throws<ArgumentOutOfRangeException>("value", () => Char2.FromString("abc"));
        _ = Assert.Throws<ArgumentOutOfRangeException>("value", () => Char3.FromString("ab"));
    }

    [Fact]
    public void TryFormat_ReadsTheFormatBeforeWritingOverIt()
    {
        Span<char> destination = ['U', '?', '?'];
        Assert.True(new AsciiChar2("ab").TryFormat(destination, out var written, destination[..1], null));
        Assert.Equal(2, written);
        Assert.Equal("AB?", destination.ToString());

        destination[0] = 'L';
        Assert.True(new AsciiChar3("UXY").TryFormat(destination, out written, destination[..1], null));
        Assert.Equal(3, written);
        Assert.Equal("uxy", destination.ToString());
    }

    [Fact]
    public void TryFormat_RejectsInvalidFormatsEvenForShortBuffers()
    {
        Check(new AsciiChar('a'));
        Check(new AsciiChar2("ab"));
        Check(new AsciiChar3("abc"));

        static void Check<T>(T value) where T : ISpanFormattable, IUtf8SpanFormattable
        {
            _ = Assert.Throws<FormatException>(() => value.TryFormat(Span<char>.Empty, out _, "UU", null));
            _ = Assert.Throws<FormatException>(() => value.TryFormat(Span<byte>.Empty, out _, "X", null));
        }
    }

    [Theory]
    [InlineData('A', 'a')]
    [InlineData('Z', 'z')]
    [InlineData('.', '.')]
    [InlineData('1', '1')]
    public void ToLower(byte b, byte expected)
    {
        Assert.Equal(expected, AsciiChar.ToLower(b));
    }

    [Theory]
    [InlineData('a', 'A')]
    [InlineData('z', 'Z')]
    [InlineData('.', '.')]
    [InlineData('1', '1')]
    public void ToUpper(byte b, byte expected)
    {
        Assert.Equal(expected, AsciiChar.ToUpper(b));
    }
}
