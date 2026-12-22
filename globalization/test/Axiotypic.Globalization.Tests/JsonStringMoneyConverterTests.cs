// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Globalization.Text.Json;

namespace Axiotypic.Globalization.Tests;

public class JsonStringMoneyConverterTests
{
    // The default Money JSON shape is now the object form (see JsonObjectMoneyConverter).
    // These tests cover the legacy single-token form, which remains available as an
    // opt-in by registering JsonStringMoneyConverter explicitly via JsonSerializerOptions.
    private static readonly JsonSerializerOptions s_options = new()
    {
        Converters = { JsonStringMoneyConverter.Default }
    };

    [Theory]
    [MemberData(nameof(MoneyData))]
    public void Deserialize(string data, string currencyCode, decimal amount)
    {
        var expected = new Money(amount, CurrencyCode.Parse(currencyCode, CultureInfo.InvariantCulture));

        var result = JsonSerializer.Deserialize<Money>(data, s_options);

        Assert.Equal(expected, result);
    }

    public static TheoryData<string, string, decimal> MoneyData => new()
    {
        { @"""GBP 123.45""", "GBP", 123.45m },
        { @"""USD 1456.89""", "USD", 1456.89m },
        { @$"""USD {decimal.MaxValue}""", "USD", decimal.MaxValue },
        { @$"""USD {decimal.MinValue}""", "USD", decimal.MinValue }
    };

    public static TheoryData<string, decimal> MoneyData2 => new()
    {
        { "GBP", 123.45m },
        { "USD", 1456.89m },
        { "USD", decimal.MaxValue },
        { "USD", decimal.MinValue },
    };

    [Theory]
    [MemberData(nameof(MoneyData2))]
    public void Serialize_Deserialize(string currencyCode, decimal amount)
    {
        var money = new Money(amount, CurrencyCode.Parse(currencyCode, CultureInfo.InvariantCulture));

        var json = JsonSerializer.Serialize(money, s_options);

        var serialized = JsonSerializer.Deserialize<Money>(json, s_options);

        Assert.Equal(money.CurrencyCode, serialized.CurrencyCode);
        Assert.Equal(money.Amount, serialized.Amount);
    }

    [Theory]
    [InlineData("""{"amount":"12.345","currency":"GBP"}""")]
    [InlineData("""{"currency":"GBP","amount":12.345}""")]
    public void Deserialize_FromObjectForm(string json)
    {
        Assert.Equal(new Money(12.345m, CurrencyCode.BritishPound), JsonSerializer.Deserialize<Money>(json, s_options));
    }

    [Fact]
    public void Deserialize_ReadsWhatTheDefaultConverterWrites()
    {
        Money[] values = [new(12.345m, CurrencyCode.BritishPound), default, new(-1m, CurrencyCode.Euro)];

        Assert.Equal(values, JsonSerializer.Deserialize<Money[]>(JsonSerializer.Serialize(values), s_options));
        Assert.Equal(values, JsonSerializer.Deserialize<Money[]>(JsonSerializer.Serialize(values, s_options)));
    }

    [Theory]
    [InlineData("EUR 12,50")]
    [InlineData("GBP 1,,2")]
    [InlineData("GBP 1,234.56")]
    [InlineData("12,50")]
    public void Deserialize_WithThousandsSeparators_Throws(string text)
    {
        var json = JsonSerializer.Serialize(text);

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json, s_options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json));
    }

    [Theory]
    [InlineData("12")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"amount":"12,50","currency":"EUR"}""")]
    public void Deserialize_FromAnotherForm_Throws(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json, s_options));
    }

    [Fact]
    public void Serialize_ShouldNotLosePrecision()
    {
        // Arrange
        var money = new Money(123456789.123456789m, CurrencyCode.UsDollar);

        // Act
        var json = JsonSerializer.Serialize(money, s_options);
        var deserialized = JsonSerializer.Deserialize<Money>(json, s_options);

        // Assert
        Assert.Equal(money, deserialized);
    }

    [Fact]
    public void Serialize_ShouldFormatUsingInvariant()
    {
        // Arrange
        var money = new Money(123456789.123456789m, CurrencyCode.UsDollar);
        var russianCulture = CultureInfo.GetCultureInfo("ru-RU"); // Russian uses comma as decimal separator

        var tmp = CultureInfo.CurrentCulture;
        var tmp2 = CultureInfo.CurrentUICulture;

        CultureInfo.CurrentCulture = russianCulture;
        CultureInfo.CurrentUICulture = russianCulture;

        // Act
        var json = JsonSerializer.Serialize(money, s_options);

        // Assert
        Assert.Equal(@"""USD 123456789.123456789""", json);

        // Cleanup
        CultureInfo.CurrentCulture = tmp;
        CultureInfo.CurrentUICulture = tmp2;
    }

    [Fact]
    public void Deserialize_WithNumberTooLarge_Throws()
    {
        void Act() => JsonSerializer.Deserialize<Money>(@$"""USD {decimal.MaxValue}0""", s_options);
        _ = Assert.Throws<JsonException>(Act);
    }

    [Fact]
    public void Deserialize_WithNumberTooSmall_Throws()
    {
        void Act() => JsonSerializer.Deserialize<Money>(@$"""USD {decimal.MinValue}0""", s_options);
        _ = Assert.Throws<JsonException>(Act);
    }
}
