// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Values.Primitives.Tests.Text.Json.Serialization;

public class CharWritingJsonConverterTests
{
    private static readonly JsonSerializerOptions s_options = new() { Converters = { new LimitedConverter() } };

    [Theory]
    [InlineData("\"\"", "")]
    [InlineData("\"abc\"", "abc")]
    [InlineData("\"€€€\"", "€€€")]
    [InlineData("\"a😀\"", "a😀")]
    [InlineData("\"\\u20ac\\u20ac\\u20ac\"", "€€€")]
    public void Reads_up_to_the_limit_however_the_characters_are_encoded(string json, string expected)
    {
        Assert.Equal(expected, JsonSerializer.Deserialize<string>(json, s_options));
    }

    [Theory]
    [InlineData("\"abcd\"")]
    [InlineData("\"aaaaaaaaaa\"")]
    [InlineData("\"€€€€\"")]
    [InlineData("\"\\u0061bcd\"")]
    [InlineData("\"\\u0061\\u0061\\u0061\\u0061\"")]
    public void Refuses_a_longer_string(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<string>(json, s_options));
    }

    // Parses anything, so that only the limit can refuse a string.
    private sealed class LimitedConverter : CharWritingJsonConverter<string>
    {
        protected override int MaxCharCountToRead => 3;

        protected override int GetMaxCharCountToWrite(string value) => value.Length;

        protected override bool TryParse(ReadOnlySpan<char> data, [MaybeNullWhen(false)] out string value)
        {
            value = data.ToString();
            return true;
        }

        protected override bool TryFormat(string value, Span<char> data, out int charsWritten)
        {
            charsWritten = value.Length;
            return value.TryCopyTo(data);
        }
    }
}
