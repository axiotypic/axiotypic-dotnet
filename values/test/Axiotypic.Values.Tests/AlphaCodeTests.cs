// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Values;

public sealed class AlphaCodeTests
{
    [Theory]
    [InlineData("abc", "abc", true)]
    [InlineData("abc", "xyz", false)]
    [InlineData("abc", "ABC", false)]
    public void EqualsTest(string c1, string c2, bool eq)
    {
        var code1 = AlphaCode.Parse(c1, null);
        var code2 = AlphaCode.Parse(c2, null);
        if (eq)
        {
            Assert.Equal(code1, code2);
        }
        else
        {
            Assert.NotEqual(code1, code2);
        }
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("ABC")]
    public void ToStringTest(string code)
    {
        var str = AlphaCode.Parse(code, null).ToString();
        Assert.Equal(code, str);
    }

    [Fact]
    public void Parse_WithCodeLongerThanMaxLength_ShouldThrowFormatException()
    {
        // Arrange
        var code = new string('a', AlphaCode.MaxLength + 1);

        // Assert
        _ = Assert.Throws<FormatException>(() => AlphaCode.Parse(code, null));
    }

    [Fact]
    public void Parse_WithCodeContainingInvalidCharacters_ShouldThrowFormatException()
    {
        // Arrange
        const string code = "abc!";

        // Assert
        _ = Assert.Throws<FormatException>(() => AlphaCode.Parse(code, null));
    }

    [Fact]
    public void Parse_WithNonAsciiChar_ShouldThrowFormatException()
    {
        // Arrange
        const string code = "abc\u00A9";

        // Act
        _ = Assert.Throws<FormatException>(() => AlphaCode.Parse(code.AsSpan(), null));
    }

    [Fact]
    public void TryParse_WithValidCode_ShouldReturnTrue()
    {
        // Arrange
        const string code = "abcde";

        // Act
        var result = AlphaCode.TryParse(code.AsSpan(), null, out var actual);

        // Assert
        Assert.True(result);
        Assert.Equal(code, actual.ToString());
    }

    [Fact]
    public void TryParse_WithNonAsciiLetterChar_ShouldReturnFalse()
    {
        // Arrange
        const string code = "1abcde";

        // Act
        Assert.False(AlphaCode.TryParse(code.AsSpan(), null, out _));
    }

    [Fact]
    public void TryFormat_WithValidCode_ShouldReturnTrue()
    {
        // Arrange
        const string value = "abcdef";
        var code = (AlphaCode)value;
        Span<char> buffer = stackalloc char[value.Length];

        // Act
        var result = code.TryFormat(buffer, out var charsWritten, null, null);

        // Assert
        Assert.True(result);
        Assert.Equal(6, charsWritten);
        Assert.Equal(value, new(buffer));
    }

    [Fact]
    public void TryFormat_WithInsufficientBuffer_ShouldReturnFalse()
    {
        // Arrange
        const string value = "abcdef";
        var code = (AlphaCode)value;
        Span<char> buffer = stackalloc char[value.Length - 1];

        // Act
        var result = code.TryFormat(buffer, out var charsWritten, null, null);

        // Assert
        Assert.False(result);
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void Span_ShouldReturnSpan()
    {
        // Arrange
        const string codeStr = "abcde";
        var code = (AlphaCode)codeStr;

        // Act
        var span = code.ToCharArray().AsSpan();

        // Assert
        Assert.Equal(codeStr, span.ToString());
    }

    [Fact]
    public void EqualValuesAreEqual()
    {
        var v1 = AlphaCode.Parse("AA", null);
        var v2 = (AlphaCode)v1.ToString();
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void EqualValuesAsObjectsAreEqual()
    {
        var v1 = (object)AlphaCode.Parse("AA", null);
        var v2 = (object)(AlphaCode)v1.ToString()!;
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void SerializeDeserialize()
    {
        const string value = "abcde";

        var code = AlphaCode.Parse(value, CultureInfo.InvariantCulture);

        var json = JsonSerializer.Serialize(code, TestJsonOptions.RelaxedJsonEscaping);
        var result = JsonSerializer.Deserialize<AlphaCode>(json, TestJsonOptions.RelaxedJsonEscaping);

        Assert.Equal(value, result.ToString());
    }

    [Theory]
    [InlineData("\"123\"")]
    [InlineData("\"!abc\"")]
    public void Deserialize_WithInvalidCode_Throws(string code)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AlphaCode>(code, TestJsonOptions.RelaxedJsonEscaping));
    }

    [Fact]
    public void Constructor_And_Utf8TryParse_RejectOverlongInput()
    {
        var overlong = new string('a', AlphaCode.MaxLength + 1);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new AlphaCode(overlong));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => new AlphaCode(overlong.AsSpan()));
        Assert.False(AlphaCode.TryParse(System.Text.Encoding.ASCII.GetBytes(overlong), null, out _));
    }
}
