// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Web;

namespace Axiotypic.Values.Text.Json.Serialization;

/// <summary>
/// Checks UTF-8 values and dictionary keys, including quoted <see cref="Etag"/> values.
/// </summary>
public class JsonUtf8SpanSerializableValueConverterTests
{
    [Fact]
    public void Write_RejectsMalformedUtf8InAValueOrKey()
    {
        var value = InvalidUtf8Value.FromValue(1);
        var counts = new Dictionary<InvalidUtf8Value, int> { [value] = 1 };

        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(value));
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(counts));
    }

    [Fact]
    public void PropertyName_RoundTripsWithAndWithoutEscapes()
    {
        var counts = new Dictionary<Etag, int> { [new Etag("abc")] = 1, [new Etag("W/\"abc\"")] = 2 };
        foreach (var options in Encoders)
        {
            var json = JsonSerializer.Serialize(counts, options);
            Assert.Equal(counts, JsonSerializer.Deserialize<Dictionary<Etag, int>>(json, options));
        }
    }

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
    /// times the limit in raw bytes when each quote becomes a Unicode escape.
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

// A custom formatter can report success even when it writes an incomplete UTF-8 sequence.
[EquatableValue(Json = ValueJson.String, MaxSerializedCharLength = 11)]
internal readonly partial struct InvalidUtf8Value : IEquatableValue<InvalidUtf8Value, int>, IUtf8SpanSerializable<InvalidUtf8Value>
{
    public static int MaxSerializedByteLength => 11;

    public static bool IsValidValue(int value) => true;

    public bool TryFormat(Span<byte> destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        destination[0] = 0xc2;
        bytesWritten = 1;
        return true;
    }
}
