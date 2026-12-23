// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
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

    [Theory]
    [InlineData("", """{"":1}""")]
    [InlineData("abc", """{"abc":1}""")]
    [InlineData("a€b", """{"a\u20ACb":1}""")]
    public void Writes_a_property_name(string name, string expected)
    {
        // System.Text.Json can write a string key without this converter, but not a CharSequence.
        Assert.Equal(expected, JsonSerializer.Serialize(new Dictionary<CharSequence, int> { [name] = 1 }));
    }

    [Theory]
    [InlineData("""{"":1}""", "")]
    [InlineData("""{"a€b":1}""", "a€b")]
    [InlineData("""{"\u0061\u20ac\u0062":1}""", "a€b")]
    public void Reads_a_property_name_wherever_the_input_is_split(string json, string expected)
    {
        var bytes = Encoding.UTF8.GetBytes(json);

        for (var split = 0; split <= bytes.Length; split++)
        {
            var first = new Segment(bytes.AsMemory(0, split));
            var last = first.Append(bytes.AsMemory(split));
            var reader = new Utf8JsonReader(new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));

            var result = JsonSerializer.Deserialize<Dictionary<CharSequence, int>>(ref reader)!;

            Assert.Equal(expected, Assert.Single(result).Key.ToString());
        }
    }

    [Theory]
    [InlineData("""{"abcd":1}""")]
    [InlineData("""{"\u0061bcd":1}""")]
    [InlineData("""{"\ud800":1}""")]
    public void Refuses_a_property_name_that_is_too_long_or_badly_encoded(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Dictionary<string, int>>(json, s_options));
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

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory) => Memory = memory;

        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var segment = new Segment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = segment;
            return segment;
        }
    }
}
