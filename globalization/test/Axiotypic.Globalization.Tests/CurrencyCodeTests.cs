// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;

using Axiotypic.Values.Primitives;

namespace Axiotypic.Globalization.Tests;

public class CurrencyCodeTests
{
    [Fact]
    public void Default_empty_equals_no_currency()
    {
        var noCurrency = CurrencyCode.Parse("XXX", CultureInfo.InvariantCulture);

        Assert.Equal(CurrencyCode.NoCurrency, noCurrency);
        Assert.Equal(CurrencyCode.NoCurrency, CurrencyCode.NoCurrency);
    }

    [Fact]
    public void Default_ThrowsWhenRead()
    {
        var code = default(CurrencyCode);

        _ = Assert.Throws<InvalidOperationException>(() => code.ToString());
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(code));
        Assert.Equal(default, code);
        Assert.NotEqual(CurrencyCode.NoCurrency, code);
    }

    [Fact]
    public void ToString_WithNoCurrency_ShouldReturnXXX()
    {
        Assert.Equal("XXX", CurrencyCode.NoCurrency.ToString());
    }

    [Theory]
    [InlineData("GBP")]
    [InlineData("gbp")]
    [InlineData("Gbp")]
    public void TryParseMethods_WithSameValidValue_ShouldReturnSameResult(string input)
    {
        // Act
        var result = CurrencyCode.TryParse(input, CultureInfo.InvariantCulture, out var stringResult);
        var result2 = CurrencyCode.TryParse(input.AsSpan(), CultureInfo.InvariantCulture, out var spanResult);
        var result3 = CurrencyCode.TryParse(Encoding.UTF8.GetBytes(input), CultureInfo.InvariantCulture, out var bytesResult);

        // Assert
        Assert.True(result);
        Assert.True(result2);
        Assert.True(result3);
        Assert.Equal(stringResult, spanResult);
        Assert.Equal(stringResult, bytesResult);
    }

    [Fact]
    public void Parse_ParsesAllValidCodes()
    {
        foreach (var code in ValidCodes)
        {
            if (!CurrencyCode.TryParse(code, out _))
            {
                Assert.Fail($"Failed to parse {code}");
            }
        }
    }

    [Fact]
    public void Parse_ParsesValidCodes_FromLowerCase()
    {
        foreach (var code in ValidCodes)
        {
            var lower = code.ToLowerInvariant();
            if (!CurrencyCode.TryParse(lower, out _))
            {
                Assert.Fail($"Failed to parse {lower}");
            }
        }
    }

    [Theory]
    [InlineData("SLE", 925)]
    [InlineData("VED", 926)]
    [InlineData("XAD", 396)]
    [InlineData("XCG", 532)]
    [InlineData("ZWG", 924)]
    public void Parse_ParsesRecentlyAddedCodes(string code, int numericCode)
    {
        var parsed = CurrencyCode.Parse(code, CultureInfo.InvariantCulture);

        Assert.Equal(code, parsed.ToString());
        Assert.Equal(numericCode, parsed.TryGetCurrencyInfo()?.NumericCode);
    }

    [Fact]
    public void GetHashCode_ShouldReturnUniqueCode()
    {
        // Arrange
        var code = CurrencyCode.Parse("GBP", CultureInfo.InvariantCulture);
        var code2 = CurrencyCode.Parse("USD", CultureInfo.InvariantCulture);

        // Act
        var hash = code.GetHashCode();
        var hash2 = code2.GetHashCode();

        // Assert
        Assert.NotEqual(hash, hash2);
    }

    [Fact]
    public void Parse_WithNullString_ShouldThrowArgumentNull()
    {
        _ = Assert.Throws<ArgumentNullException>(() => CurrencyCode.Parse((string)null!, null));
    }

    [Fact]
    public void Parse_WithInvalidCode_ShouldThrowFormatException()
    {
        // Arrange
        const string code = "1234";

        // Act
        static void Parse()
        {
            _ = CurrencyCode.Parse(code, null);
        }

        // Assert
        _ = Assert.Throws<FormatException>(Parse);
    }

    [Fact]
    public void TryParse_WithEmptySpan_ShouldReturnFalseAndDefaultResult()
    {
        var success = CurrencyCode.TryParse(Span<char>.Empty, null, out var result);
        Assert.False(success);
        Assert.Equal(default, result);
    }

    [Fact]
    public void TryParse_WithNullString_ShouldReturnFalseAndDefaultResult()
    {
        var success = CurrencyCode.TryParse((string)null!, null, out var result);
        Assert.False(success);
        Assert.Equal(default, result);
    }

    [Fact]
    public void TryParse_WithEmptyString_ShouldReturnFalseAndDefaultResult()
    {
        var success = CurrencyCode.TryParse(string.Empty, null, out var result);
        Assert.False(success);
        Assert.Equal(default, result);
    }

    [Fact]
    public void TryParse_WithInvalidCode_ShouldReturnFalseAndDefault()
    {
        // Arrange
        const string code = "1234";

        // Act
        var success = CurrencyCode.TryParse(code, null, out var result);

        // Assert
        Assert.False(success);
        Assert.Equal(default, result);
    }

    [Fact]
    public void TryParse_WithNoCurrency_ShouldReturnTrue()
    {
        // Arrange
        const string code = "XXX";

        // Act
        var success = CurrencyCode.TryParse(code, null, out var result);

        // Assert
        Assert.True(success);
        Assert.Equal(CurrencyCode.NoCurrency, result);
    }

    [Fact]
    public void ToString_WithValidCode_ShouldReturnCorrectString()
    {
        // Arrange
        var code = CurrencyCode.Parse("GBP", CultureInfo.InvariantCulture);

        // Act
        var result = code.ToString();

        // Assert
        Assert.Equal("GBP", result);
    }

    [Fact]
    public void Compare_WithIdentical_ShouldReturn0()
    {
        // Arrange
        var code = CurrencyCode.Parse("GBP", CultureInfo.InvariantCulture);
        var code2 = CurrencyCode.Parse("GBP", CultureInfo.InvariantCulture);

        // Act
        var result = code.CompareTo(code2);

        // Assert
        Assert.Equal(0, result);
    }

    [Fact]
    public void Equals_WithNonCurrencyCode_ShouldReturnFalse()
    {
        // Arrange
        var code = CurrencyCode.Parse("GBP", CultureInfo.InvariantCulture);

        // Act
        var result = code.Equals("GBP");

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void Equals_WithEqual_ShouldReturnTrue()
    {
        // Arrange
        var code = CurrencyCode.Parse("GBP", CultureInfo.InvariantCulture);
        var code2 = CurrencyCode.Parse("GBP", CultureInfo.InvariantCulture);

        // Act
        var result = code.Equals(code2);

        // Assert
        Assert.True(result);
    }

    private static IEnumerable<string> ValidCodes => CurrencyInfoTests.AcceptedCodes;

    [Fact]
    public void Lowercase_values_are_valid_and_stored_in_uppercase()
    {
        var lower = new AsciiChar3("gbp");

        Assert.True(CurrencyCode.IsValidValue(lower));
        Assert.Equal("GBP", new CurrencyCode(lower).ToString());
    }
}
