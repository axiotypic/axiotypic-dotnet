// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;

namespace Axiotypic.Globalization.Tests;

public class CurrencyCodeTests
{
    [Fact]
    public void NoCurrencyRoundTripsAsXXX()
    {
        var noCurrency = CurrencyCode.Parse("XXX", CultureInfo.InvariantCulture);

        Assert.Equal(CurrencyCode.NoCurrency, noCurrency);
        Assert.NotEqual(default, noCurrency);
        Assert.Equal("XXX", noCurrency.ToString());
        Assert.True(CurrencyCode.TryParse("XXX", null, out var result));
        Assert.Equal(noCurrency, result);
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

    [Theory]
    [InlineData("GBP")]
    [InlineData("gbp")]
    [InlineData("Gbp")]
    public void TryParseMethods_WithSameValidValue_ShouldReturnSameResult(string input)
    {
        Assert.True(CurrencyCode.TryParse(input, CultureInfo.InvariantCulture, out var stringResult));
        Assert.True(CurrencyCode.TryParse(input.AsSpan(), CultureInfo.InvariantCulture, out var spanResult));
        Assert.True(CurrencyCode.TryParse(Encoding.UTF8.GetBytes(input), CultureInfo.InvariantCulture, out var bytesResult));
        Assert.Equal(CurrencyCode.BritishPound, stringResult);
        Assert.Equal(stringResult, spanResult);
        Assert.Equal(stringResult, bytesResult);
    }

    [Fact]
    public void TryParseNormalizesEveryAcceptedCode()
    {
        foreach (var code in CurrencyInfoTests.AcceptedCodes)
        {
            Assert.True(CurrencyCode.TryParse(code, out var upper), code);
            Assert.True(CurrencyCode.TryParse(code.ToLowerInvariant(), out var lower), code);
            Assert.Equal(code, upper.ToString());
            Assert.Equal(upper, lower);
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
    public void ACodeParsedInEitherCaseComparesEqualAndHasTheSameHash()
    {
        var lower = CurrencyCode.ParseInvariant("gbp");
        var upper = CurrencyCode.ParseInvariant("GBP");

        Assert.Equal(upper, lower);
        Assert.Equal(0, upper.CompareTo(lower));
        Assert.Equal(upper.GetHashCode(), lower.GetHashCode());
        Assert.NotEqual(upper, CurrencyCode.UsDollar);
        Assert.False(upper.Equals("GBP"));
    }

    [Fact]
    public void Parse_WithNullString_ShouldThrowArgumentNull()
    {
        _ = Assert.Throws<ArgumentNullException>(() => CurrencyCode.Parse((string)null!, null));
    }

    [Theory]
    [InlineData("1234")]
    [InlineData("ZZZ")]
    [InlineData("U$D")]
    public void Parse_WithInvalidCode_ShouldThrowFormatException(string code)
    {
        Assert.Throws<FormatException>(() => CurrencyCode.Parse(code, null));
    }

    [Fact]
    public void TryParse_WithEmptySpan_ShouldReturnFalseAndDefaultResult()
    {
        var success = CurrencyCode.TryParse(Span<char>.Empty, null, out var result);
        Assert.False(success);
        Assert.Equal(default, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234")]
    [InlineData("ZZZ")]
    [InlineData("U$D")]
    public void TryParse_WithInvalidCode_ShouldReturnFalseAndDefault(string? code)
    {
        Assert.False(CurrencyCode.TryParse(code, null, out var result));
        Assert.Equal(default, result);
    }

    [Fact]
    public void Lowercase_values_are_valid_and_stored_in_uppercase()
    {
        var lower = new AsciiChar3("gbp");

        Assert.True(CurrencyCode.IsValidValue(lower));
        Assert.Equal("GBP", new CurrencyCode(lower).ToString());
    }
}
