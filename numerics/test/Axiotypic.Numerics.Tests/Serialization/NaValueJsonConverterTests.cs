// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

public class NaValueJsonConverterTests
{
    private static readonly DateTime s_day = new(2026, 11, 13, 1, 2, 3, DateTimeKind.Utc);

    private static void AssertRoundTrip<T>(T value, string json, JsonSerializerOptions options)
        where T : IEquatable<T>
    {
        Assert.Equal(json, JsonSerializer.Serialize(value, options));
        Assert.Equal(value, JsonSerializer.Deserialize<T>(json, options));
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void EverySeriesElementType_RoundTripsAsItsPlainValueOrNull(string optionsName)
    {
        var options = CoverageJson.Options(optionsName);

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

        // Only the caller's context can supply a type that no series holds.
        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize<NaValue<Guid>>(Guid.Empty, options));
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

[JsonSerializable(typeof(NaValueJsonRecord))]
[JsonSerializable(typeof(NaValue<Guid>))]
internal sealed partial class NaValueJsonContext : JsonSerializerContext;
