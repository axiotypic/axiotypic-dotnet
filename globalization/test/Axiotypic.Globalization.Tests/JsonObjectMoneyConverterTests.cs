// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;
using Axiotypic.Globalization.Text.Json;

namespace Axiotypic.Globalization.Tests;

public class JsonObjectMoneyConverterTests
{
    private static readonly JsonSerializerOptions s_stringConverterOptions = new()
    {
        Converters = { JsonStringMoneyConverter.Default }
    };

    [Fact]
    public void Serialize_EmitsObjectForm()
    {
        var money = new Money(123.45m, CurrencyCode.BritishPound);

        var json = JsonSerializer.Serialize(money);

        Assert.Equal("""{"amount":"123.45","currency":"GBP"}""", json);
    }

    [Fact]
    public void Serialize_PreservesTrailingZerosFromDecimalScale()
    {
        // GBP 1.50 should round-trip as "1.50" — decimal preserves scale and the
        // converter writes the decimal verbatim.
        var money = new Money(1.50m, CurrencyCode.BritishPound);

        var json = JsonSerializer.Serialize(money);

        Assert.Equal("""{"amount":"1.50","currency":"GBP"}""", json);
    }

    [Fact]
    public void Serialize_FormatsAmountUsingInvariantCulture()
    {
        var money = new Money(1234.56m, CurrencyCode.Euro);
        var russian = CultureInfo.GetCultureInfo("ru-RU"); // comma decimal separator

        var prevCulture = CultureInfo.CurrentCulture;
        var prevUiCulture = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = russian;
        CultureInfo.CurrentUICulture = russian;
        try
        {
            var json = JsonSerializer.Serialize(money);

            Assert.Equal("""{"amount":"1234.56","currency":"EUR"}""", json);
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
            CultureInfo.CurrentUICulture = prevUiCulture;
        }
    }

    [Theory]
    [MemberData(nameof(RoundTripCases))]
    public void RoundTrip_PreservesAmountAndCurrency(decimal amount, string currencyCode)
    {
        var money = new Money(amount, CurrencyCode.Parse(currencyCode, CultureInfo.InvariantCulture));

        var json = JsonSerializer.Serialize(money);
        var roundTripped = JsonSerializer.Deserialize<Money>(json);

        Assert.Equal(money, roundTripped);
        Assert.Equal(money.Amount, roundTripped.Amount);
    }

    public static TheoryData<decimal, string> RoundTripCases => new()
    {
        { 123.45m, "GBP" },
        { 1456.89m, "USD" },
        { 0m, "EUR" },
        { -0.01m, "USD" },
        { 123456789.123456789m, "USD" }, // full decimal precision
        { decimal.MaxValue, "USD" },
        { decimal.MinValue, "USD" },
    };

    [Fact]
    public void Deserialize_FromObjectForm_AmountAsString()
    {
        var json = """{"amount":"123.45","currency":"GBP"}""";

        var money = JsonSerializer.Deserialize<Money>(json);

        Assert.Equal(123.45m, money.Amount);
        Assert.Equal(CurrencyCode.BritishPound, money.CurrencyCode);
    }

    [Fact]
    public void Deserialize_FromObjectForm_AmountAsNumber()
    {
        // Lenient: accept JSON-number amounts on read even though we always emit strings.
        var json = """{"amount":123.45,"currency":"GBP"}""";

        var money = JsonSerializer.Deserialize<Money>(json);

        Assert.Equal(123.45m, money.Amount);
        Assert.Equal(CurrencyCode.BritishPound, money.CurrencyCode);
    }

    [Fact]
    public void Deserialize_FromSingleStringForm()
    {
        // Legacy "GBP 1234.56" payloads remain readable for in-flight messages
        // and cached payloads from before the cutover.
        var json = """ "GBP 1234.56" """;

        var money = JsonSerializer.Deserialize<Money>(json);

        Assert.Equal(1234.56m, money.Amount);
        Assert.Equal(CurrencyCode.BritishPound, money.CurrencyCode);
    }

    [Fact]
    public void Deserialize_PropertyOrderIndependent()
    {
        var json = """{"currency":"USD","amount":"99.99"}""";

        var money = JsonSerializer.Deserialize<Money>(json);

        Assert.Equal(99.99m, money.Amount);
        Assert.Equal(CurrencyCode.UsDollar, money.CurrencyCode);
    }

    [Fact]
    public void Deserialize_IgnoresUnknownProperties()
    {
        var json = """{"amount":"10.00","currency":"USD","note":"ignore me"}""";

        var money = JsonSerializer.Deserialize<Money>(json);

        Assert.Equal(10m, money.Amount);
        Assert.Equal(CurrencyCode.UsDollar, money.CurrencyCode);
    }

    // The serializer reads a stream in blocks, so its reader is not on the last block when it reaches the first values.
    [Fact]
    public void Deserialize_FromStreamInBlocks_IgnoresUnknownProperties()
    {
        var (json, expected) = CreateManyWithUnknownProperties();
        using var stream = new MemoryStream(json);

        Assert.Equal(expected, JsonSerializer.Deserialize<Money[]>(stream));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeserializeAsync_FromStreamInBlocks_IgnoresUnknownProperties(bool stringConverter)
    {
        var (json, expected) = CreateManyWithUnknownProperties();
        using var stream = new MemoryStream(json);

        var actual = await JsonSerializer.DeserializeAsync<Money[]>(
            stream,
            stringConverter ? s_stringConverterOptions : null,
            TestContext.Current.CancellationToken);

        Assert.Equal(expected, actual);
    }

    private static (byte[] Json, Money[] Expected) CreateManyWithUnknownProperties()
    {
        const string item = """{"note":{"text":["ignore me"]},"amount":"10.00","currency":"USD","other":1}""";
        var expected = Enumerable.Repeat(new Money(10m, CurrencyCode.UsDollar), 1_000).ToArray();

        return (Encoding.UTF8.GetBytes($"[{string.Join(',', Enumerable.Repeat(item, expected.Length))}]"), expected);
    }

    [Theory]
    [InlineData("""{"amount":"10.00"}""")]                        // missing currency
    [InlineData("""{"currency":"USD"}""")]                        // missing amount
    [InlineData("""{}""")]                                          // empty object
    [InlineData("""{"amount":"not-a-number","currency":"USD"}""")] // bad amount string
    [InlineData("""{"amount":"12,50","currency":"EUR"}""")]       // thousands/comma separator rejected
    [InlineData("""{"amount":"1,234.56","currency":"USD"}""")]    // thousands separator rejected
    [InlineData("""{"amount":"10.00","currency":"ZZ"}""")]        // bad currency
    [InlineData("""{"amount":"10.00","currency":""}""")]          // empty currency with non-zero amount
    [InlineData("""{"amount":""")]                                // truncated after amount property
    [InlineData("""{"currency":""")]                              // truncated after currency property
    [InlineData("""{"amount":"10","amount":"20","currency":"USD"}""")]
    [InlineData("""{"amount":0,"amount":0,"currency":""}""")]
    [InlineData("""{"currency":"USD","currency":"GBP","amount":"10"}""")]
    [InlineData("""{"currency":"","currency":"","amount":0}""")]
    [InlineData("123")]                                             // bare number
    [InlineData("[]")]                                              // wrong shape
    public void Deserialize_InvalidPayload_Throws(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json));
    }

    [Fact]
    public void SerializeAndDeserialize_DefaultMoney_RoundTripsCleanly()
    {
        var money = default(Money);

        var json = JsonSerializer.Serialize(money);
        Assert.Equal("""{"amount":"0","currency":""}""", json);

        var roundTripped = JsonSerializer.Deserialize<Money>(json);
        Assert.True(roundTripped.IsDefault);
        Assert.Equal(default, roundTripped);
    }

    [Fact]
    public void Serialize_NonZeroWithDefaultCurrency_Throws()
    {
        var invalid = new Money(10m, default(CurrencyCode));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(invalid));
    }

    [Fact]
    public void Serialize_NoCurrency_EmitsXxx()
    {
        var money = Money.Zero; // CurrencyCode.NoCurrency = "XXX"

        var json = JsonSerializer.Serialize(money);

        Assert.Equal("""{"amount":"0","currency":"XXX"}""", json);
    }
}
