// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Runtime.Helpers;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic.Tests.Text.Json.Serialization;

public class JsonStringAsciiCharNConverterTests
{
    [Fact]
    public void Larger_values_round_trip_through_the_pooled_buffer()
    {
        var text = new string('a', WideAscii.MaxSerializedByteLength);
        var value = new WideAscii(AsciiString.Parse(text, CultureInfo.InvariantCulture));

        Assert.Equal(value, JsonSerializer.Deserialize<WideAscii>(JsonSerializer.Serialize(value)));
        Assert.Equal(value, JsonSerializer.Deserialize<WideAscii>("\"\\u0061" + text[1..] + "\""));
    }

    [Theory]
    [InlineData("a")]
    [InlineData("\\u0061")]
    public void Rejects_oversized_values_before_the_underlying_parser(string prefix)
    {
        var json = "\"" + prefix + new string('b', WideAscii.MaxSerializedByteLength) + "\"";
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WideAscii>(json));
    }

    [Theory]
    [InlineData("\"A", "B\"")]
    [InlineData("\"\\u00", "41B\"")]
    public void Reads_segmented_input(string first, string second)
    {
        var start = new Segment(first);
        var end = start.Append(second);
        var sequence = new ReadOnlySequence<byte>(start, 0, end, end.Memory.Length);
        var reader = new Utf8JsonReader(sequence);
        Assert.True(reader.Read());
        Assert.True(reader.HasValueSequence);

        var converter = new JsonStringAsciiCharNConverter<AsciiChar2>();
        Assert.Equal(new AsciiChar2('A', 'B'), converter.Read(ref reader, typeof(AsciiChar2), JsonSerializerOptions.Default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Invalid_utf8_split_across_segments_throws_a_json_exception(bool fixedLength)
    {
        var start = new Segment("\"A");
        var end = start.Append(new byte[] { 0xff, (byte)'"' });
        var sequence = new ReadOnlySequence<byte>(start, 0, end, end.Memory.Length);
        _ = Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(sequence);
            Assert.True(reader.Read());
            Assert.True(reader.HasValueSequence);
            if (fixedLength)
            {
                var converter = new JsonStringAsciiCharNConverter<AsciiChar2>();
                _ = converter.Read(ref reader, typeof(AsciiChar2), JsonSerializerOptions.Default);
            }
            else
            {
                _ = JsonStringAsciiStringConverter.Default.Read(ref reader, typeof(AsciiString), JsonSerializerOptions.Default);
            }
        });
    }

    [Fact]
    public void Converter_RejectsInvalidUtf8EvenWhenTheParserAcceptsAnyByte()
    {
        var options = new JsonSerializerOptions { Converters = { new RawByteConverter() } };
        byte[] json = [(byte)'"', 0xff, (byte)'"'];

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<byte>(json, options));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Serialize(byte.MaxValue, options));
        Assert.Equal((byte)'A', JsonSerializer.Deserialize<byte>("\"A\"", options));
        Assert.Equal("\"A\"", JsonSerializer.Serialize((byte)'A', options));
    }

    private sealed class RawByteConverter : ByteWritingJsonConverter<byte>
    {
        protected override int GetMaxByteCountToWrite(byte value) => 1;

        protected override bool TryParse(ReadOnlySpan<byte> data, out byte value)
        {
            value = data.Length == 1 ? data[0] : default;
            return data.Length == 1;
        }

        protected override bool TryFormat(byte value, Span<byte> data, out int bytesWritten)
        {
            data[0] = value;
            bytesWritten = 1;
            return true;
        }
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(string text) : this(System.Text.Encoding.UTF8.GetBytes(text)) { }

        private Segment(byte[] bytes) => Memory = bytes;

        public Segment Append(string text) => Append(System.Text.Encoding.UTF8.GetBytes(text));

        public Segment Append(byte[] bytes)
        {
            var segment = new Segment(bytes) { RunningIndex = RunningIndex + Memory.Length };
            Next = segment;
            return segment;
        }
    }

    [JsonConverter(typeof(JsonStringAsciiCharNConverter<WideAscii>))]
    private readonly record struct WideAscii(AsciiString Value) : IUtf8SpanSerializable<WideAscii>
    {
        public static int MaxSerializedByteLength => MemoryThresholds.StackallocByteThreshold + 1;

        public static WideAscii Parse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider)
            => new(AsciiString.Parse(utf8Text, provider));

        public static bool TryParse(ReadOnlySpan<byte> utf8Text, IFormatProvider? provider, out WideAscii result)
        {
            var success = AsciiString.TryParse(utf8Text, provider, out var ascii);
            result = new(ascii);
            return success;
        }

        public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
            => Value.TryFormat(utf8Destination, out bytesWritten, format, provider);
    }
}
