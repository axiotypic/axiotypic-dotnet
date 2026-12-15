// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.Primitives;

namespace Axiotypic.Values;

public class SpanExtensionsTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("/", "")]
    [InlineData("//", "")]
    [InlineData("a", "a")]
    [InlineData("/a", "a")]
    [InlineData("a/", "a")]
    [InlineData("/a/b/", "a/b")]
    [InlineData("//a//", "/a/")]
    public void TrimOnce_removes_at_most_one_from_each_end(string value, string expected)
    {
        Assert.Equal(expected, value.AsSpan().TrimOnce('/').ToString());
    }

    // Lengths either side of the 16-byte vector width, with the invalid character in each position.
    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(33)]
    public void ContainsOnly_checks_every_position(int length)
    {
        var letters = new string('Z', length);
        Assert.True(Ascii(letters).ContainsOnlyAsciiLetters());
        Assert.True(Ascii(letters).ContainsOnlyAsciiLettersOrDigits());

        for (var i = 0; i < length; i++)
        {
            var withDigit = letters.Remove(i, 1).Insert(i, "9");
            Assert.False(Ascii(withDigit).ContainsOnlyAsciiLetters());
            Assert.True(Ascii(withDigit).ContainsOnlyAsciiLettersOrDigits());

            var withSymbol = letters.Remove(i, 1).Insert(i, "[");
            Assert.False(Ascii(withSymbol).ContainsOnlyAsciiLetters());
            Assert.False(Ascii(withSymbol).ContainsOnlyAsciiLettersOrDigits());
        }
    }

    [Fact]
    public void An_empty_span_satisfies_every_check()
    {
        Assert.True(Ascii("").ContainsOnlyAsciiLetters());
        Assert.True(Ascii("").ContainsOnlyAsciiLettersOrDigits());
        Assert.True(ReadOnlySpan<char>.Empty.All(static _ => false));
    }

    [Fact]
    public void All_is_false_when_any_element_fails()
    {
        Assert.True("abc".AsSpan().All(char.IsAsciiLetter));
        Assert.False("ab1".AsSpan().All(char.IsAsciiLetter));
    }

    private static ReadOnlySpan<AsciiChar> Ascii(string value)
    {
        return AsciiString.Parse(value, CultureInfo.InvariantCulture).AsSpan();
    }
}
