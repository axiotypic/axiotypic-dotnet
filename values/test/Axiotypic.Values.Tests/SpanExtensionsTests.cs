// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.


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
        Check(letters, onlyLetters: true, onlyLettersOrDigits: true);

        for (var i = 0; i < length; i++)
        {
            Check(letters.Remove(i, 1).Insert(i, "9"), onlyLetters: false, onlyLettersOrDigits: true);
            Check(letters.Remove(i, 1).Insert(i, "["), onlyLetters: false, onlyLettersOrDigits: false);
        }
    }

    [Fact]
    public void ContainsOnly_accepts_the_same_characters_as_char()
    {
        for (var c = '\0'; c < 128; c++)
        {
            Check(c.ToString(), char.IsAsciiLetter(c), char.IsAsciiLetterOrDigit(c));
        }
    }

    // A full-width A, an accented e, and a character whose low byte is the code of the letter A.
    [Theory]
    [InlineData("\uff21")]
    [InlineData("\u00e9")]
    [InlineData("\u0141")]
    public void ContainsOnly_rejects_letters_outside_ASCII(string value)
    {
        var utf8 = System.Text.Encoding.UTF8.GetBytes(value);

        Assert.False(value.AsSpan().ContainsOnlyAsciiLetters());
        Assert.False(value.AsSpan().ContainsOnlyAsciiLettersOrDigits());
        Assert.False(new ReadOnlySpan<byte>(utf8).ContainsOnlyAsciiLetters());
        Assert.False(new ReadOnlySpan<byte>(utf8).ContainsOnlyAsciiLettersOrDigits());
    }

    [Fact]
    public void An_empty_span_satisfies_every_check()
    {
        Check("", onlyLetters: true, onlyLettersOrDigits: true);
    }

    private static void Check(string value, bool onlyLetters, bool onlyLettersOrDigits)
    {
        Assert.Equal(onlyLetters, value.AsSpan().ContainsOnlyAsciiLetters());
        Assert.Equal(onlyLetters, Ascii(value).ContainsOnlyAsciiLetters());
        Assert.Equal(onlyLetters, Ascii(value).AsBytes().ContainsOnlyAsciiLetters());

        Assert.Equal(onlyLettersOrDigits, value.AsSpan().ContainsOnlyAsciiLettersOrDigits());
        Assert.Equal(onlyLettersOrDigits, Ascii(value).ContainsOnlyAsciiLettersOrDigits());
        Assert.Equal(onlyLettersOrDigits, Ascii(value).AsBytes().ContainsOnlyAsciiLettersOrDigits());
    }

    private static ReadOnlySpan<AsciiChar> Ascii(string value)
    {
        return AsciiString.Parse(value, CultureInfo.InvariantCulture).AsSpan();
    }
}
