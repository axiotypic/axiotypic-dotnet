// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;
using System.Text.Json;
using Axiotypic.Globalization.Text.Json;
using Axiotypic.Testing;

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
        var json = """{"amount":123.45,"currency":"GBP"}""";

        var money = JsonSerializer.Deserialize<Money>(json);

        Assert.Equal(123.45m, money.Amount);
        Assert.Equal(CurrencyCode.BritishPound, money.CurrencyCode);
    }

    [Fact]
    public void Deserialize_FromSingleStringForm()
    {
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
    [InlineData("""{"Amount":"1.50","CURRENCY":"GBP"}""")]
    [InlineData("""{"\u0041\u004d\u004f\u0055\u004e\u0054":"1.50","\u0043\u0055\u0052\u0052\u0045\u004e\u0043\u0059":"GBP"}""")]
    [InlineData("""{"amounts":"1.50","Amount":"1.50","currencies":1,"Currency":"GBP"}""")]
    [InlineData("""{"a name that is much longer than either name that Money reads":"9","Amount":"1.50","Currency":"GBP"}""")]
    public void Deserialize_WithCaseInsensitiveNames(string json)
    {
        Assert.Equal(new Money(1.5m, CurrencyCode.BritishPound), JsonSerializer.Deserialize<Money>(json, JsonSerializerOptions.Web));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json));
    }

    [Fact]
    public void Deserialize_AcceptsTheLongestAmountWithEachCharacterEscaped()
    {
        var expected = new Money(-0.0000000000000000000000000001m, CurrencyCode.BritishPound);
        var amount = Escape(expected.Amount.ToString(CultureInfo.InvariantCulture));
        var json = $$"""{"amount":"{{amount}}","currency":"{{Escape("GBP")}}"}""";

        Assert.Equal(expected, JsonSerializer.Deserialize<Money>(json));
        Assert.Equal(expected, JsonSerializer.Deserialize<Money>($"\"{Escape("GBP ")}{amount}\""));

        static string Escape(string text)
        {
            return string.Concat(text.Select(character => $"\\u{(int)character:x4}"));
        }
    }

    [Fact]
    public void Deserialize_WithTextOverTheLimit_Throws()
    {
        var expected = new Money(1m, CurrencyCode.BritishPound);

        Assert.Equal(expected, JsonSerializer.Deserialize<Money>(ObjectForm(256)));
        Assert.Equal(expected, JsonSerializer.Deserialize<Money>(StringForm(256)));
        Assert.Equal(expected, JsonSerializer.Deserialize<Money>(StringForm(256), s_stringConverterOptions));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(ObjectForm(257)));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(StringForm(257)));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(StringForm(257), s_stringConverterOptions));

        // The length of a value that is split across segments comes from another property.
        Assert.Equal(expected, ReadFromOneByteSegments(ObjectForm(256)));
        _ = Assert.Throws<JsonException>(() => ReadFromOneByteSegments(ObjectForm(257)));

        Assert.Equal(expected, JsonSerializer.Deserialize<Money>(NumberForm(256)));
        Assert.Equal(expected, ReadFromOneByteSegments(NumberForm(256)));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(NumberForm(257)));
        _ = Assert.Throws<JsonException>(() => ReadFromOneByteSegments(NumberForm(257)));

        static string ObjectForm(int length)
        {
            return $$"""{"amount":"{{"1".PadLeft(length)}}","currency":"GBP"}""";
        }

        static string NumberForm(int length)
        {
            return $$"""{"amount":{{"1.".PadRight(length, '0')}},"currency":"GBP"}""";
        }

        static string StringForm(int length)
        {
            return $"\"GBP{"1".PadLeft(length - 3)}\"";
        }
    }

    [Theory]
    [InlineData("""{"amount":"@"}""")]
    [InlineData("""{"currency":"@"}""")]
    [InlineData("""{"@":0}""")]
    [InlineData("\"@\"")]
    public void Read_DoesNotCopyLongText(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var json = Encoding.UTF8.GetBytes(template.Replace("@", new string('1', 1 << 20), StringComparison.Ordinal));
        var before = AllocationCounter.Start();

        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(json);
            _ = reader.Read();
            return JsonObjectMoneyConverter.Default.Read(ref reader, typeof(Money), JsonSerializerOptions.Web);
        });

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1 << 17);
    }

    [Theory]
    [InlineData("""{"amount":"12.50","currency":"GBP"}""")]
    [InlineData("""{"currency":"gbp","amount":"1.250e1","note":"£"}""")]
    [InlineData("""{"amount":"12.\u00350","currency":"G\u0042P"}""")]
    [InlineData("""{"Amount":"12.50","note":"ignore me","curr\u0065ncy":"GBP"}""")]
    [InlineData("""{"amount":12.50,"Currency":"G\u0042P"}""")]
    [InlineData("\"GBP 12.50\"")]
    public void Read_FromOneSpanAndOneByteSegments(string json)
    {
        var expected = Money.BritishPound(12.50m);
        var contiguous = JsonSerializer.Deserialize<Money>(json, JsonSerializerOptions.Web);
        var segmented = ReadFromOneByteSegments(json);

        Assert.Equal(expected, contiguous);
        Assert.Equal(expected, segmented);
        Assert.Equal(expected.Amount.Scale, contiguous.Amount.Scale);
        Assert.Equal(expected.Amount.Scale, segmented.Amount.Scale);
    }

    [Theory]
    [InlineData("""{"amount":"\uD800","currency":"GBP"}""")]
    [InlineData("""{"amount":"1","currency":"G\uDC00P"}""")]
    [InlineData("""{"\uD800":0,"amount":"1","currency":"GBP"}""")]
    public void Read_MalformedUnicodeThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => ReadFromOneByteSegments(json));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json));
    }

    [Theory]
    [InlineData("""{"amount":"1","AM\u004fUNT":"2","currency":"GBP"}""")]
    [InlineData("""{"amount":"1","currency":"GBP","Curr\u0065ncy":"USD"}""")]
    public void Read_CaseInsensitiveNamesCannotRepeat(string json)
    {
        Assert.Equal(Money.BritishPound(1m), JsonSerializer.Deserialize<Money>(json));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(json, JsonSerializerOptions.Web));
        _ = Assert.Throws<JsonException>(() => ReadFromOneByteSegments(json));
    }

    [Theory]
    [InlineData("""{"amount":"?","currency":"GBP"}""")]
    [InlineData("""{"amount":"1","currency":"G?P"}""")]
    [InlineData("""{"amoun?":0,"amount":"1","currency":"GBP"}""")]
    [InlineData("""{"?":1,"amount":"1","currency":"GBP"}""")]
    public void Read_InvalidUtf8ThrowsJsonException(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var bytes = Encoding.UTF8.GetBytes(json);
        bytes[Array.IndexOf(bytes, (byte)'?')] = 0xFF;

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Money>(bytes, JsonSerializerOptions.Web));
    }

    private static Money ReadFromOneByteSegments(string json)
    {
        var segments = Encoding.UTF8.GetBytes(json).Select(value => new Segment([value])).ToArray();
        for (var i = 1; i < segments.Length; i++)
        {
            segments[i - 1].Append(segments[i]);
        }

        var reader = new Utf8JsonReader(new ReadOnlySequence<byte>(segments[0], 0, segments[^1], 1));
        _ = reader.Read();

        return JsonObjectMoneyConverter.Default.Read(ref reader, typeof(Money), JsonSerializerOptions.Web);
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(byte[] bytes)
        {
            Memory = bytes;
        }

        public void Append(Segment next)
        {
            next.RunningIndex = RunningIndex + Memory.Length;
            Next = next;
        }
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
    public void Serialize_NoCurrency_EmitsXxx()
    {
        var money = Money.Zero(CurrencyCode.NoCurrency);

        var json = JsonSerializer.Serialize(money);

        Assert.Equal("""{"amount":"0","currency":"XXX"}""", json);
    }
}
