// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text;
using System.Text.Json;
using Axiotypic.Text.Json.Serialization;

namespace Axiotypic.Tests.Text.Json.Serialization;

public class JsonStringBinaryValueHexConverterTests
{
    private static readonly JsonSerializerOptions s_options = new() { Converters = { JsonStringBinaryValueHexConverter.Default } };

    [Fact]
    public void RoundTrip_NonEmpty_PreservesBytes()
    {
        var value = new BinaryValue([0xDE, 0xAD, 0xBE, 0xEF]);
        var json = JsonSerializer.Serialize(value, s_options);
        Assert.Equal("\"deadbeef\"", json);

        var deserialized = JsonSerializer.Deserialize<BinaryValue>(json, s_options);
        Assert.Equal(value, deserialized);
    }

    [Theory]
    [InlineData("\"DEADBEEF\"")]
    [InlineData("\"DeAdbEeF\"")]
    public void Read_AcceptsEitherCase(string json)
    {
        Assert.Equal(new BinaryValue([0xDE, 0xAD, 0xBE, 0xEF]), JsonSerializer.Deserialize<BinaryValue>(json, s_options));
    }

    // The lengths are on both sides of 512 characters, the most that the converter decodes or writes on the stack.
    [Theory]
    [InlineData(1)]
    [InlineData(255)]
    [InlineData(256)]
    [InlineData(257)]
    [InlineData(5_000)]
    public void ReadAndWrite_KeepEveryByte(int length)
    {
        var bytes = new byte[length];
        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)(i * 7);
        }

        var hex = string.Concat(bytes.Select(static b => b.ToString("x2", CultureInfo.InvariantCulture)));

        Assert.Equal($"\"{hex}\"", JsonSerializer.Serialize(new BinaryValue(bytes), s_options));
        Assert.Equal(new BinaryValue(bytes), JsonSerializer.Deserialize<BinaryValue>($"\"{hex}\"", s_options));

        // The same text with its first digit as an escape, and in two pieces.
        var escaped = Encoding.UTF8.GetBytes($"\"\\u{(int)hex[0]:x4}{hex[1..]}\"");
        Assert.Equal(new BinaryValue(bytes), ReadInTwoPieces(escaped, escaped.Length));
        Assert.Equal(new BinaryValue(bytes), ReadInTwoPieces(escaped, escaped.Length / 2));
        Assert.Equal(new BinaryValue(bytes), ReadInTwoPieces(Encoding.UTF8.GetBytes($"\"{hex}\""), length));
    }

    [Fact]
    public void Read_InTwoPieces_GivesTheSameAsInOne()
    {
        var json = "\"dead\\u0062eef\""u8.ToArray();

        for (var split = 1; split < json.Length; split++)
        {
            Assert.Equal(new BinaryValue([0xDE, 0xAD, 0xBE, 0xEF]), ReadInTwoPieces(json, split));
        }
    }

    [Fact]
    public void Read_EmptyString_ReturnsEmpty()
    {
        var result = JsonSerializer.Deserialize<BinaryValue>("\"\"", s_options);
        Assert.Equal(BinaryValue.Empty, result);
    }

    [Fact]
    public void Write_Empty_ProducesEmptyString()
    {
        var json = JsonSerializer.Serialize(BinaryValue.Empty, s_options);
        Assert.Equal("\"\"", json);
    }

    [Fact]
    public void Read_NonStringToken_Throws()
    {
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<BinaryValue>("123", s_options));
    }

    [Theory]
    [InlineData("\"zz\"")]
    [InlineData("\"abc\"")]
    [InlineData("\"de ad\"")]
    [InlineData("\"d\"")]
    [InlineData("\"\u00e9\"")]
    [InlineData("\"\u00e90\"")]
    [InlineData("\"\\u00e90\"")]
    [InlineData("\"\\u0061\"")]
    [InlineData("\"\\u0061\\n\"")]
    public void Read_InvalidHex_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<BinaryValue>(json, s_options));

        var bytes = Encoding.UTF8.GetBytes(json);
        for (var split = 1; split <= bytes.Length; split++)
        {
            var error = Assert.Throws<JsonException>(() => ReadInTwoPieces(bytes, split));
            Assert.Equal("Expected BinaryValue encoded as Hex string.", error.Message);
        }
    }

    // Utf8JsonReader.GetString throws this exception for text that no string can hold. Each character is one byte here.
    [Theory]
    [InlineData("\"\u00ff0\"")]
    [InlineData("\"00\u00c3\"")]
    [InlineData("\"\\n\u00ff\"")]
    [InlineData("\"\\ud800\"")]
    public void Read_TextThatIsNotUnicode_ThrowsTheExceptionOfTheReader(string text)
    {
        var json = Encoding.Latin1.GetBytes(text);

        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<BinaryValue>(json, s_options));
        Assert.Equal("$", error.Path);
        _ = Assert.IsType<InvalidOperationException>(error.InnerException);

        for (var split = 1; split <= json.Length; split++)
        {
            _ = Assert.Throws<InvalidOperationException>(() => ReadInTwoPieces(json, split));
        }
    }

    [Fact]
    public void Read_Null_IsRefusedUnlessTheTypeIsNullable()
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<BinaryValue>("null", s_options));
        Assert.Null(JsonSerializer.Deserialize<BinaryValue?>("null", s_options));
    }

    [Fact]
    public void Read_OddLengthDoesNotAllocateAStringOrAnOutputArray()
    {
        var json = Encoding.UTF8.GetBytes($"\"{new string('a', 100_001)}\"");
        var allocated = AllocationCounter.Allocated(() => Assert.Throws<JsonException>(() =>
        {
            var reader = new Utf8JsonReader(json);
            _ = reader.Read();
            _ = JsonStringBinaryValueHexConverter.Default.Read(ref reader, typeof(BinaryValue), s_options);
        }));

        // Allow for the exception itself, well below the 50,000 bytes of an output array.
        Assert.InRange(allocated, 1, 10_000);
    }

    [Fact]
    public void ReadAndWrite_AllocateOnlyTheBytesOfTheValue()
    {
        const int length = 10_000;
        var json = Encoding.UTF8.GetBytes($"\"{new string('a', 2 * length)}\"");
        var output = new ArrayBufferWriter<byte>(2 * json.Length);
        using var writer = new Utf8JsonWriter(output, new() { SkipValidation = true });

        var allocated = AllocationCounter.Allocated(() =>
        {
            var reader = new Utf8JsonReader(json);
            _ = reader.Read();
            var value = JsonStringBinaryValueHexConverter.Default.Read(ref reader, typeof(BinaryValue), s_options);

            output.ResetWrittenCount();
            writer.Reset(output);
            JsonStringBinaryValueHexConverter.Default.Write(writer, value, s_options);
            writer.Flush();
            return value.AsMemory();
        });

        // The slack is for the objects of the test. A string of the digits would take 40,000 bytes.
        Assert.InRange(allocated, length, length + 1_000);
    }

    [Fact]
    public void Write_NullWriter_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => JsonStringBinaryValueHexConverter.Default.Write(null!, BinaryValue.Empty, s_options));
    }

    private static BinaryValue ReadInTwoPieces(byte[] json, int split)
    {
        var first = new Piece(json.AsMemory(0, split), 0);
        var last = first.Append(json.AsMemory(split));
        var reader = new Utf8JsonReader(new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));
        _ = reader.Read();
        return JsonStringBinaryValueHexConverter.Default.Read(ref reader, typeof(BinaryValue), s_options);
    }

    private sealed class Piece : ReadOnlySequenceSegment<byte>
    {
        public Piece(ReadOnlyMemory<byte> memory, long runningIndex)
        {
            Memory = memory;
            RunningIndex = runningIndex;
        }

        public Piece Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Piece(memory, RunningIndex + Memory.Length);
            Next = next;
            return next;
        }
    }
}
