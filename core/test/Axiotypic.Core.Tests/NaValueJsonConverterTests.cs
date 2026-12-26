// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Text.Json.Serialization;

public class NaValueJsonConverterTests
{
    private static readonly DateTime s_day = new(2026, 11, 13, 1, 2, 3, DateTimeKind.Utc);

    private static void AssertRoundTrip<T>(T value, string json, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        Assert.Equal(json, JsonSerializer.Serialize(value, options));
        Assert.Equal(value, JsonSerializer.Deserialize<T>(json, options));
    }

    [Fact]
    public void CommonTypes_RoundTripAsThePlainValueOrNull()
    {
        var options = JsonSerializerOptions.Default;

        AssertRoundTrip<NaValue<bool>>(false, "false", options);
        AssertRoundTrip(NaValue<bool>.Na, "null", options);
        AssertRoundTrip<NaValue<char>>('x', "\"x\"", options);
        AssertRoundTrip(NaValue<char>.Na, "null", options);
        AssertRoundTrip<NaValue<string>>("NA", "\"NA\"", options);
        AssertRoundTrip<NaValue<string>>("", "\"\"", options);
        AssertRoundTrip(NaValue<string>.Na, "null", options);
        AssertRoundTrip<NaValue<DateTime>>(s_day, "\"2026-11-13T01:02:03Z\"", options);
        AssertRoundTrip(NaValue<DateTime>.Na, "null", options);
        AssertRoundTrip<NaValue<DateTimeOffset>>(
            new DateTimeOffset(s_day.Ticks, TimeSpan.FromHours(2)), "\"2026-11-13T01:02:03+02:00\"", options);
        AssertRoundTrip(NaValue<DateTimeOffset>.Na, "null", options);
    }

    [Fact]
    public void AnyOtherType_RoundTripsThroughItsOwnConverter()
    {
        AssertRoundTrip<NaValue<int>>(5, "5", JsonSerializerOptions.Default);
        AssertRoundTrip(NaValue<int>.Na, "null", JsonSerializerOptions.Default);
        AssertRoundTrip<NaValue<DateOnly>>(new DateOnly(2026, 11, 13), "\"2026-11-13\"", JsonSerializerOptions.Default);
        AssertRoundTrip<NaValue<Guid>>(
            Guid.Empty, "\"00000000-0000-0000-0000-000000000000\"", JsonSerializerOptions.Default);
    }

    [Fact]
    public void TheOptions_ApplyToTheValue()
    {
        var text = new JsonSerializerOptions { NumberHandling = JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString };
        AssertRoundTrip<NaValue<int>>(5, "\"5\"", text);

        var custom = new JsonSerializerOptions { Converters = { new YesNoConverter() } };
        AssertRoundTrip<NaValue<bool>>(true, "\"yes\"", custom);
        AssertRoundTrip(NaValue<bool>.Na, "null", custom);
    }

    [Fact]
    public void AContextWithoutTheValueType_UsesTheCallersConvertersAndNumberHandling()
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = NaValueJsonContext.Default,
            Converters = { new YesNoConverter() },
            NumberHandling = JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString
        };

        AssertRoundTrip<NaValue<bool>>(true, "\"yes\"", options);
        AssertRoundTrip<NaValue<int>>(42, "\"42\"", options);
    }

    [Fact]
    public void ADirectRead_RespectsLaterChangesToNumberHandling()
    {
        // A separate context prevents the serializer from sharing metadata with other tests.
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = new NaValueJsonContext(),
            NumberHandling = JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowReadingFromString
        };
        var converter = new NaValueJsonConverter<int>();
        var reader = new Utf8JsonReader("\"42\""u8);
        Assert.True(reader.Read());
        Assert.Equal(42, converter.Read(ref reader, typeof(NaValue<int>), options).Value);

        options.NumberHandling = JsonNumberHandling.Strict;
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NaValue<int>>("\"42\"", options));
        AssertRoundTrip<NaValue<int>>(42, "42", options);
    }

    [Fact]
    public void AContextWithoutTheValueType_RoundTripsProperties()
    {
        var options = NaValueJsonContext.Default.Options;
        Assert.False(options.TryGetTypeInfo<bool>(out _));

        AssertRoundTrip(
            new NaValueJsonRecord("a", true, NaValue<DateTime>.Na, null),
            """{"Text":"a","Flag":true,"Day":null,"Extra":null}""",
            options);
        AssertRoundTrip(
            new NaValueJsonRecord(NaValue<string>.Na, NaValue<bool>.Na, s_day, 'c'),
            """{"Text":null,"Flag":null,"Day":"2026-11-13T01:02:03Z","Extra":"c"}""",
            options);

        // Only the caller's context can supply a type that is not one of the common ones.
        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize<NaValue<Guid>>(Guid.Empty, options));
    }

    [Fact]
    public void AContextWithoutTheNumberTypes_RoundTripsProperties()
    {
        var options = NaValueJsonContext.Default.Options;
        Assert.False(options.TryGetTypeInfo<int>(out _));
        Assert.False(options.TryGetTypeInfo<DateTime64>(out _));

        AssertRoundTrip<NaValue<int>>(42, "42", options);
        AssertRoundTrip<NaValue<DateTime64>>(new DateTime64(1000), "1000", options);
        AssertRoundTrip(
            new NaValueNumbersJsonRecord(1, 2, 3, 4, 5, 6, 7, 8, (Half)0.5, 1.5f, 2.5, 3.50m, new DateTime64(9)),
            """{"A":1,"B":2,"C":3,"D":4,"E":5,"F":6,"G":7,"H":8,"I":0.5,"J":1.5,"K":2.5,"L":3.50,"M":9}""",
            options);
        AssertRoundTrip(
            default(NaValueNumbersJsonRecord),
            """{"A":null,"B":null,"C":null,"D":null,"E":null,"F":null,"G":null,"H":null,"I":null,"J":null,"K":null,"L":null,"M":null}""",
            options);
        AssertRoundTrip(
            default(NaValueNumbersJsonRecord) with { I = Half.NegativeInfinity, J = float.PositiveInfinity, K = double.NaN },
            """{"A":null,"B":null,"C":null,"D":null,"E":null,"F":null,"G":null,"H":null,"I":"-Infinity","J":"Infinity","K":"NaN","L":null,"M":null}""",
            options);
    }

    [Theory]
    [InlineData("\"true\"")]
    [InlineData("1")]
    [InlineData("{\"HasValue\":true,\"Value\":true,\"IsNa\":false}")]
    public void AValueOfAnotherType_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NaValue<bool>>(json));
    }

    private sealed class YesNoConverter : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            return reader.GetString() == "yes";
        }

        public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value ? "yes" : "no");
        }
    }
}

internal sealed record NaValueJsonRecord(
    NaValue<string> Text,
    NaValue<bool> Flag,
    NaValue<DateTime> Day,
    NaValue<char>? Extra);

internal readonly record struct NaValueNumbersJsonRecord(
    NaValue<sbyte> A,
    NaValue<byte> B,
    NaValue<short> C,
    NaValue<ushort> D,
    NaValue<int> E,
    NaValue<uint> F,
    NaValue<long> G,
    NaValue<ulong> H,
    NaValue<Half> I,
    NaValue<float> J,
    NaValue<double> K,
    NaValue<decimal> L,
    NaValue<DateTime64> M);

[JsonSerializable(typeof(NaValueJsonRecord))]
[JsonSerializable(typeof(NaValueNumbersJsonRecord))]
[JsonSerializable(typeof(NaValue<Guid>))]
internal sealed partial class NaValueJsonContext : JsonSerializerContext;
