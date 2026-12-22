// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Values.Primitives.Tests.Text.Json.Serialization;

public class JsonStringCharNConverterTests
{
    [Theory]
    [InlineData("ab")]
    [InlineData("\0\"")]
    [InlineData("é€")]
    [InlineData("😀")]
    public void Char2_round_trips_as_a_json_string(string text)
    {
        var json = JsonSerializer.Serialize(new Char2(text));

        Assert.Equal(JsonSerializer.Serialize(text), json);
        Assert.Equal(new Char2(text), JsonSerializer.Deserialize<Char2>(json));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("\0\"\\")]
    [InlineData("€€€")]
    [InlineData("a😀")]
    public void Char3_round_trips_as_a_json_string(string text)
    {
        var json = JsonSerializer.Serialize(new Char3(text));

        Assert.Equal(JsonSerializer.Serialize(text), json);
        Assert.Equal(new Char3(text), JsonSerializer.Deserialize<Char3>(json));
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"a\"")]
    [InlineData("\"abcd\"")]
    [InlineData("12")]
    [InlineData("null")]
    [InlineData("{}")]
    public void Rejects_other_lengths_and_tokens(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Char2>(json));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Char3>(json));
    }

    [Theory]
    [InlineData(new byte[] { (byte)'"', 0xff, 0xff, (byte)'"' })]
    [InlineData(new byte[] { (byte)'"', (byte)'\\', (byte)'u', (byte)'d', (byte)'8', (byte)'0', (byte)'0', (byte)'"' })]
    public void Invalid_encoding_throws_a_json_exception_from_the_converter(byte[] json)
    {
        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(json);
            Assert.True(reader.Read());
            _ = new JsonStringCharNConverter<Char2>().Read(ref reader, typeof(Char2), JsonSerializerOptions.Default);
        });

        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(json);
            Assert.True(reader.Read());
            _ = JsonStringCharSequenceConverter.Default.Read(ref reader, typeof(CharSequence), JsonSerializerOptions.Default);
        });
    }
}
