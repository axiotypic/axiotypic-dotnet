// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic;

public class Char3Tests
{
    [Fact]
    public void Constructors_KeepTheCharactersInOrder()
    {
        Assert.Equal("a€b", new Char3('a', '€', 'b').ToString());
        Assert.Equal("a€b", new Char3(('a', '€', 'b')).ToString());
        Assert.Equal("a€b", new Char3("a€b").ToString());
        Assert.Equal("a€b", Char3.FromString("a€b"));
        Assert.Equal("a€b", Char3.FromSpan("a€b"));
        Assert.Equal(('a', '€', 'b'), Deconstructed(new Char3("a€b")));

        static (char, char, char) Deconstructed(Char3 value)
        {
            var (c0, c1, c2) = value;
            return (c0, c1, c2);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("abcd")]
    public void OtherLengths_AreRefused(string text)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new Char3(text));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => (Char3)text);
        _ = Assert.Throws<FormatException>(() => Char3.Parse(text, null));
        Assert.False(Char3.TryParse(text, null, out var value));
        Assert.Equal(default, value);
    }

    [Fact]
    public void Parse_Null_IsRefused()
    {
        _ = Assert.Throws<ArgumentNullException>(() => Char3.Parse(null!, null));
        Assert.False(Char3.TryParse(null, null, out _));
    }

    [Fact]
    public void Equality_ComparesEveryCharacter()
    {
        var value = new Char3("abc");

        Assert.True(value == Char3.Parse("abc", null));
        Assert.True(value.Equals((object)new Char3("abc")));
        Assert.Equal(value.GetHashCode(), new Char3("abc").GetHashCode());

        for (var i = 0; i < 3; i++)
        {
            var text = "abc".ToCharArray();
            text[i] = 'x';
            Assert.True(value != new Char3(text));
        }
    }

    [Fact]
    public void Casing_MapsASurrogatePairAtEitherEnd()
    {
        // Deseret capital and small letter long I.
        Assert.Equal("\U00010428a", new Char3("\U00010400A").ToLowerInvariant().ToString());
        Assert.Equal("A\U00010400", new Char3("a\U00010428").ToUpperInvariant().ToString());
    }

    [Fact]
    public void Casing_UsesTheSpecifiedCulture()
    {
        var value = new Char3("aBc");

        _ = Assert.Throws<ArgumentNullException>(() => value.ToUpper(null!));
        _ = Assert.Throws<ArgumentNullException>(() => value.ToLower(null!));
        Assert.Equal("ABC", value.ToUpperInvariant());
        Assert.Equal("abc", value.ToLowerInvariant());

        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        Assert.Equal("İİİ", new Char3("iii").ToUpper(turkish));
        Assert.Equal("ııı", new Char3("III").ToLower(turkish));
    }

    [Fact]
    public void TryFormat_NeedsRoomForTheWholeValue()
    {
        var value = new Char3("abc");
        var destination = new char[4];

        Assert.False(value.TryFormat(destination.AsSpan(0, 2), out var charsWritten, default, null));
        Assert.Equal(0, charsWritten);
        Assert.Equal(new char[4], destination);

        Assert.True(value.TryFormat(destination, out charsWritten, default, null));
        Assert.Equal(3, charsWritten);
        Assert.Equal("abc\0", new string(destination));
    }
}
