// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

public class Char2Tests
{
    [Fact]
    public void Constructors_KeepTheCharactersInOrder()
    {
        Assert.Equal("a€", new Char2('a', '€').ToString());
        Assert.Equal("a€", new Char2(('a', '€')).ToString());
        Assert.Equal("a€", new Char2("a€").ToString());
        Assert.Equal("a€", Char2.FromString("a€"));
        Assert.Equal("a€", Char2.FromSpan("a€"));
        Assert.Equal(('a', '€'), Deconstructed(new Char2("a€")));

        static (char, char) Deconstructed(Char2 value)
        {
            var (c0, c1) = value;
            return (c0, c1);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("abc")]
    public void OtherLengths_AreRefused(string text)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Char2(text));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => (Char2)text);
        _ = Assert.Throws<FormatException>(() => Char2.Parse(text, null));
        Assert.False(Char2.TryParse(text, null, out var value));
        Assert.Equal(default, value);
    }

    [Fact]
    public void Parse_Null_IsRefused()
    {
        _ = Assert.Throws<ArgumentNullException>(() => Char2.Parse(null!, null));
        Assert.False(Char2.TryParse(null, null, out _));
    }

    [Fact]
    public void Equality_ComparesEveryCharacter()
    {
        var value = new Char2("ab");

        Assert.True(value == Char2.Parse("ab", null));
        Assert.True(value.Equals((object)new Char2("ab")));
        Assert.Equal(value.GetHashCode(), new Char2("ab").GetHashCode());

        for (var i = 0; i < 2; i++)
        {
            var text = "ab".ToCharArray();
            text[i] = 'x';
            Assert.True(value != new Char2(text));
        }
    }

    [Fact]
    public void Casing_MapsASurrogatePairAsOneLetter()
    {
        // Deseret capital and small letter long I.
        Assert.Equal("\U00010428", new Char2("\U00010400").ToLowerInvariant().ToString());
        Assert.Equal("\U00010400", new Char2("\U00010428").ToUpperInvariant().ToString());
    }

    [Fact]
    public void Casing_UsesTheSpecifiedCulture()
    {
        var value = new Char2("aB");

        _ = Assert.Throws<ArgumentNullException>(() => value.ToUpper(null!));
        _ = Assert.Throws<ArgumentNullException>(() => value.ToLower(null!));
        Assert.Equal("AB", value.ToUpperInvariant());
        Assert.Equal("ab", value.ToLowerInvariant());

        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        Assert.Equal("İİ", new Char2("ii").ToUpper(turkish));
        Assert.Equal("ıı", new Char2("II").ToLower(turkish));
    }

    [Fact]
    public void TryFormat_NeedsRoomForTheWholeValue()
    {
        var value = new Char2("ab");
        var destination = new char[3];

        Assert.False(value.TryFormat(destination.AsSpan(0, 1), out var charsWritten, default, null));
        Assert.Equal(0, charsWritten);
        Assert.Equal(new char[3], destination);

        Assert.True(value.TryFormat(destination, out charsWritten, default, null));
        Assert.Equal(2, charsWritten);
        Assert.Equal("ab\0", new string(destination));
    }
}
