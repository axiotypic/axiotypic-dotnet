// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Notifications.Text.Json.Serialization;

namespace Axiotypic.Notifications.Tests;

public sealed class NotificationJsonConverterTests
{
    [Fact]
    public void A_string_value_cannot_stand_in_for_a_property_name()
    {
        _ = Assert.Throws<JsonException>(() => Read(JsonStringDiagnosticCodeConverter.Default, "\"CODE123456\""u8, true));
        _ = Assert.Throws<JsonException>(() => Read(new JsonStringNotificationLevelConverter(), "\"error\""u8, true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Direct_reads_report_malformed_Unicode_as_a_JSON_error(bool propertyName)
    {
        var unpairedSurrogate = propertyName ? "{\"\\ud800\":1}"u8.ToArray() : "\"\\ud800\""u8.ToArray();
        var invalidUtf8 = propertyName ? "{\"x\":1}"u8.ToArray() : "\"x\""u8.ToArray();
        invalidUtf8[propertyName ? 2 : 1] = 0xff;

        Check(unpairedSurrogate);
        Check(invalidUtf8);

        void Check(byte[] json)
        {
            _ = Assert.Throws<JsonException>(() => Read(JsonStringDiagnosticCodeConverter.Default, json, propertyName));
            _ = Assert.Throws<JsonException>(() => Read(new JsonStringNotificationLevelConverter(), json, propertyName));
        }
    }

    private static void Read<T>(JsonConverter<T> converter, ReadOnlySpan<byte> json, bool propertyName)
    {
        var reader = new Utf8JsonReader(json);
        Assert.True(reader.Read());
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            Assert.True(reader.Read());
        }

        if (propertyName)
        {
            _ = converter.ReadAsPropertyName(ref reader, typeof(T), JsonSerializerOptions.Default);
        }
        else
        {
            _ = converter.Read(ref reader, typeof(T), JsonSerializerOptions.Default);
        }
    }
}
