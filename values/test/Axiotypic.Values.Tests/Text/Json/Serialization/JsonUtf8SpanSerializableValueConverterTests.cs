// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Web;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// Read-side tests for <see cref="JsonUtf8SpanSerializableValueConverter{TValue,T}"/>, exercised
/// through <see cref="Etag"/> - whose values carry the double quotes an encoder escapes.
/// </summary>
public class JsonUtf8SpanSerializableValueConverterTests
{
    [Theory]
    [InlineData("abc123")]
    [InlineData("\"abc123\"")]
    [InlineData("W/\"abc123\"")]
    public void SerializeDeserialize(string value)
    {
        var etag = new Etag(value);

        foreach (var options in Encoders)
        {
            var json = JsonSerializer.Serialize(etag, options);
            Assert.Equal(etag, JsonSerializer.Deserialize<Etag>(json, options));
        }
    }

    /// <summary>
    /// A value at the byte limit made entirely of a character the encoders escape, so the token is six
    /// times the limit in raw bytes. Reading used to reject it as too long.
    /// </summary>
    [Fact]
    public void Deserialize_AtByteLimit_EveryCharacterEscaped()
    {
        var etag = new Etag(new string('"', Etag.MaxLength));

        foreach (var options in Encoders)
        {
            var json = JsonSerializer.Serialize(etag, options);
            Assert.Equal(etag, JsonSerializer.Deserialize<Etag>(json, options));
        }
    }

    [Fact]
    public void Deserialize_ThrowsWhenValueExceedsByteLimit()
    {
        var json = $"\"{new string('a', Etag.MaxLength + 1)}\"";

        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<Etag>(json, TestJsonOptions.UnicodeRangesAll));
    }

    [Fact]
    public void Deserialize_ChecksDecodedLengthWhenOnlyOneCharacterIsEscaped()
    {
        var json = $"\"{new string('a', Etag.MaxLength)}\\u0062\"";
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Etag>(json));
    }

    private static JsonSerializerOptions[] Encoders =>
        [TestJsonOptions.UnicodeRangesAll, TestJsonOptions.RelaxedJsonEscaping];
}
