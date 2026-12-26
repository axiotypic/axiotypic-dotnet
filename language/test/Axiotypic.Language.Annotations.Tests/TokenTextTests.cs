// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

public class TokenTextTests
{
    [Theory]
    [InlineData("the")]
    [InlineData("don't")]
    [InlineData("ice-cream")]
    [InlineData(",")]
    [InlineData(".")]
    public void SerializeDeserialize(string value)
    {
        var token = TokenText.Parse(value, CultureInfo.InvariantCulture);
        AssertJson.Roundtrip(token);
    }

    [Fact]
    public void Length_ReflectsValue()
    {
        var token = (TokenText)"hello";
        Assert.Equal(5, token.Length);
    }

    [Fact]
    public void Equals_TokenText_IgnoresCaseWhenRequested()
    {
        var lower = (TokenText)"hello";
        var upper = (TokenText)"HELLO";

        Assert.False(lower.Equals(upper, StringComparison.Ordinal));
        Assert.True(lower.Equals(upper, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Equals_String_IgnoresCaseWhenRequested()
    {
        var token = (TokenText)"hello";

        Assert.True(token.Equals("hello", StringComparison.Ordinal));
        Assert.False(token.Equals("HELLO", StringComparison.Ordinal));
        Assert.True(token.Equals("HELLO", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void IsValidValue_RejectsEmpty()
    {
        Assert.False(TokenText.IsValidValue(default));
    }

    [Fact]
    public void ConstructorsNameTheWordForInvalidLengths()
    {
        foreach (var word in new[] { "", new string('a', TokenText.MaxSerializedCharLength + 1) })
        {
            Assert.Throws<ArgumentOutOfRangeException>("word", () => new TokenText(word));
            Assert.Throws<ArgumentOutOfRangeException>("word", () => new TokenText(word.AsMemory()));
        }
    }

    [Fact]
    public void ConstructorCopiesTheSuppliedMemory()
    {
        var word = "hello".ToCharArray();
        var token = new TokenText(word.AsMemory());

        word[0] = 'b';

        Assert.Equal("hello", token.ToString());
    }

    [Fact]
    public void AcceptsUpTo1024Characters()
    {
        var longest = new string('=', 1024);
        var token = TokenText.Parse(longest, CultureInfo.InvariantCulture);
        Assert.Equal(longest, token.ToString());
        AssertJson.Roundtrip(token);
        Assert.False(TokenText.TryParse(longest + "=", CultureInfo.InvariantCulture, out _));
    }
}
