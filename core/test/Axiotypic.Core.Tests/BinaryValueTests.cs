// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.Json;

namespace Axiotypic;

public class BinaryValueTests
{
    [Fact]
    public void FromEncodedString_OwnsTheBytesEvenIfTheEncodingReusesItsBuffer()
    {
        var encoding = new RetainingEncoding();
        var value = BinaryValue.FromEncodedString("abc", encoding);

        encoding.Buffer.AsSpan().Clear();

        Assert.True("abc"u8.SequenceEqual(value.AsSpan()));
    }

    private sealed class RetainingEncoding : UTF8Encoding
    {
        public byte[] Buffer { get; private set; } = [];

        public override byte[] GetBytes(string s)
        {
            Buffer = base.GetBytes(s);
            return Buffer;
        }
    }

    [Fact]
    public void Constructor_CopiesTheBytes()
    {
        byte[] bytes = [1, 2];
        var fromArray = new BinaryValue(bytes);
        var fromSpan = new BinaryValue(bytes.AsSpan());

        bytes[0] = 9;

        Assert.Equal([1, 2], fromArray.ToArray());
        Assert.Equal([1, 2], fromSpan.ToArray());
    }

    [Fact]
    public void Constructor_TreatsANullArrayAsEmpty()
    {
        Assert.Equal(BinaryValue.Empty, new BinaryValue((byte[])null!));
    }

    [Fact]
    public void GetRandomValue_RejectsNegativeLength()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>("length", () => BinaryValue.GetRandomValue(-1));
    }

    [Fact]
    public void TryFormat_Base64LeavesShortDestinationsUntouched()
    {
        var value = new BinaryValue("abcd"u8);
        Span<byte> buffer = [1, 2, 3, 4];

        Assert.False(value.TryFormat(buffer, out var written, "B", null));

        Assert.Equal(0, written);
        Assert.True(buffer.SequenceEqual((ReadOnlySpan<byte>)[1, 2, 3, 4]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("G")]
    [InlineData("B")]
    [InlineData("b")]
    [InlineData("x")]
    [InlineData("X")]
    public void EmptyValueFormatsIntoEmptyDestination(string format)
    {
        Assert.True(BinaryValue.Empty.TryFormat(Span<char>.Empty, out var chars, format, null));
        Assert.True(BinaryValue.Empty.TryFormat(Span<byte>.Empty, out var bytes, format, null));
        Assert.Equal(0, chars);
        Assert.Equal(0, bytes);
        Assert.Equal(string.Empty, BinaryValue.Empty.ToString(format, null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    public void RejectsUnknownEncodingEvenWhenEmpty(string text)
    {
        var value = BinaryValue.FromEncodedString(text);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => value.ToString((BinaryStringEncoding)123));
        _ = Assert.Throws<FormatException>(() => value.ToString("q", null));
        _ = Assert.Throws<FormatException>(() => value.TryFormat(new byte[8], out _, "xx", null));
        _ = Assert.Throws<FormatException>(() => value.TryFormat(new char[8], out _, "q", null));
    }

    [Fact]
    public void GeneralFormatGivesTheDefaultText()
    {
        var value = new BinaryValue([0xFF]);
        Span<char> chars = stackalloc char[4];
        Span<byte> bytes = stackalloc byte[4];

        Assert.Equal("/w==", value.ToString("G", null));
        Assert.Equal(value.ToString(), value.ToString("G", null));

        Assert.True(value.TryFormat(chars, out var written, "G", null));
        Assert.Equal(4, written);
        Assert.Equal("/w==", chars.ToString());

        Assert.True(value.TryFormat(bytes, out written, "G", null));
        Assert.Equal(4, written);
        Assert.True(bytes.SequenceEqual("/w=="u8));
    }

    [Theory]
    [InlineData("g")]
    [InlineData("GG")]
    public void RejectsVariantsOfTheGeneralFormat(string format)
    {
        var value = new BinaryValue([0xFF]);

        _ = Assert.Throws<FormatException>(() => value.ToString(format, null));
        _ = Assert.Throws<FormatException>(() => value.TryFormat(new char[8], out _, format, null));
        _ = Assert.Throws<FormatException>(() => value.TryFormat(new byte[8], out _, format, null));
    }

    [Fact]
    public void BitLength_CountsBits()
    {
        Assert.Equal(0, BinaryValue.Empty.BitLength);
        Assert.Equal(24, new BinaryValue([1, 2, 3]).BitLength);
    }

    [Fact]
    public void BitLength_BeyondInt32_Throws()
    {
        var value = BinaryValue.CreateUnsafe(new byte[1 << 28]);

        _ = Assert.Throws<OverflowException>(() => value.BitLength);
    }

    [Fact]
    public void GetHashCode_IsSeeded()
    {
        // These collide under unseeded 32-bit FNV-1a, so they stand for keys chosen to share a bucket.
        var first = new BinaryValue([0x28, 0xaa, 0x45, 0xcc]);
        var second = new BinaryValue([0x70, 0x18, 0x9d, 0xf2]);

        Assert.NotEqual(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void GetHashCode_IsEqualForEqualValues()
    {
        Assert.Equal(new BinaryValue([1, 2, 3]).GetHashCode(), new BinaryValue([1, 2, 3]).GetHashCode());
        Assert.Equal(default(BinaryValue).GetHashCode(), new BinaryValue([]).GetHashCode());
    }

    [Fact]
    public void GetRandomValue_UsesTheRequestedLength()
    {
        Assert.Equal(64, BinaryValue.GetRandomValue().Length);
        Assert.Equal(BinaryValue.Empty, BinaryValue.GetRandomValue(0));
        Assert.Equal(7, BinaryValue.GetRandomValue(7).Length);
    }

    [Fact]
    public void NamedEncodersAndDecodersAgreeOnOneByte()
    {
        var value = new BinaryValue([0xFF]);

        Assert.Equal("47", value.ToBase62EncodedString());
        Assert.Equal(value, BinaryValue.FromBase62("47"));
        Assert.Equal("/w==", value.ToBase64EncodedString());
        Assert.Equal("/w==", value.ToBase64String());
        Assert.Equal(value, BinaryValue.FromBase64("/w=="));
        Assert.Equal("ff", value.ToHexStringLower());
        Assert.Equal(value, BinaryValue.FromHexLower("ff"));
        Assert.Equal("FF", value.ToHexStringUpper());
        Assert.Equal(value, BinaryValue.FromHexUpper("FF"));
    }

    [Theory]
    [InlineData("", BinaryStringEncoding.Base64)]
    [InlineData("G", BinaryStringEncoding.Base64)]
    [InlineData("B", BinaryStringEncoding.Base64)]
    [InlineData("b", BinaryStringEncoding.Base62)]
    [InlineData("x", BinaryStringEncoding.HexLower)]
    [InlineData("X", BinaryStringEncoding.HexUpper)]
    public void RoundTrip_StringsCharactersAndUtf8(string format, BinaryStringEncoding encoding)
    {
        // Include every Base64 padding length and both stack and pooled buffers.
        ReadOnlySpan<int> lengths = [0, 1, 2, 3, 4, 63, 64, 65, 511, 512, 513, 762];
        foreach (var length in lengths)
        {
            var data = new byte[length];
            for (var i = 0; i < length; i++)
            {
                data[i] = (byte)((i * 37) + length);
            }

            var value = new BinaryValue(data);
            var text = value.ToString(encoding);
            Assert.Equal(text, value.ToString(format, null));
            Assert.Equal(value, BinaryValue.FromEncodedString(text, encoding));

            var chars = new char[text.Length];
            Assert.True(value.TryFormat(chars, out var charsWritten, format, null));
            Assert.Equal(text.Length, charsWritten);
            Assert.Equal(text, new string(chars));
            Assert.True(BinaryValue.TryFromEncodedChars(chars, encoding, out var fromChars));
            Assert.Equal(value, fromChars);

            var bytes = new byte[text.Length];
            Assert.True(value.TryFormat(bytes, out var bytesWritten, format, null));
            Assert.Equal(text.Length, bytesWritten);
            Assert.Equal(text, Encoding.UTF8.GetString(bytes));
            Assert.True(BinaryValue.TryFromEncodedBytes(bytes, encoding, out var fromBytes));
            Assert.Equal(value, fromBytes);
        }
    }

    [Fact]
    public void Base62_MaxEncodedLength_DoesNotUnderestimate()
    {
        var value = new BinaryValue([0xFF, 0xFF, 0xFF]);
        var requiredLength = Base62Converter.GetMaxEncodedLength(value.Length);
        var buffer = new char[requiredLength];

        var success = value.TryFormat(buffer, out var charsWritten, format: "b", provider: default);

        Assert.True(success);
        Assert.Equal(value, BinaryValue.FromBase62(buffer.AsSpan(0, charsWritten).ToString()));
    }

    [Fact]
    public void FromHexBytes_WithValidHex_ShouldReturnCorrectData_Lower()
    {
        // Arrange
        var hex = "48656c6c6f2c20576f726c6421"u8; // "Hello, World!"

        // Act
        var result = BinaryValue.TryFromEncodedBytes(hex, BinaryStringEncoding.HexLower, out var decoded);
        var decodedHex = decoded.ToString(BinaryStringEncoding.HexLower);

        // Assert
        Assert.True(result);
        Assert.Equal(Encoding.UTF8.GetString(hex), decodedHex);
        Assert.True("Hello, World!"u8.SequenceEqual(Convert.FromHexString(decoded.ToString(BinaryStringEncoding.HexLower))));
    }

    [Fact]
    public void FromHexBytes_WithValidHex_ShouldReturnCorrectData_Upper()
    {
        // Arrange
        var hex = "48656C6C6F2C20576F726C6421"u8; // "Hello, World!"

        // Act
        var result = BinaryValue.TryFromEncodedBytes(hex, BinaryStringEncoding.HexUpper, out var decoded);
        var decodedHex = decoded.ToString(BinaryStringEncoding.HexUpper);

        // Assert
        Assert.True(result);
        Assert.Equal(Encoding.UTF8.GetString(hex), decodedHex);
        Assert.True("Hello, World!"u8.SequenceEqual(Convert.FromHexString(decodedHex)));
    }

    [Theory]
    [InlineData("in/valid")]
    [InlineData("i~nvalid")]
    [InlineData("invalid*")]
    public void TryFromBase62EncodedString_fails_with_invalid_data(string encoded)
    {
        var succeeded = BinaryValue.TryFromBase62EncodedString(encoded, out _);
        Assert.False(succeeded);
    }

    [Theory]
    [InlineData("5h7Ao8e5qPCZNKJEoACLAvJ2bT6srtfrllMyoqdDrmBRhyxAQjyPBz5yz3NEJMAnSmTgFATqRUulAchYsMGm5q")]
    public void TryFromBase62EncodedString_succeeds_with_valid_data(string encoded)
    {
        var succeeded = BinaryValue.TryFromBase62EncodedString(encoded, out _);
        Assert.True(succeeded);
    }

    [Theory]
    [InlineData("5h7Ao8e5qPCZNKJEoACLAvJ2bT6srtfrllMyoqdDrmBRhyxAQjyPBz5yz3NEJMAnSmTgFATqRUulAchYsMGm5q")]
    public void TryFromEncodedString_succeeds_with_valid_data(string encoded)
    {
        var succeeded = BinaryValue.TryFromEncodedString(encoded, BinaryStringEncoding.Base62, out _);
        Assert.True(succeeded);
    }

    [Fact]
    public async Task Base62_decoding_refuses_input_longer_than_the_decoder_accepts_without_decoding_it()
    {
        // The length limit must reject this input before quadratic decoding begins.
        var encoded = new string('1', 4 * 1024 * 1024);
        var cancellationToken = TestContext.Current.CancellationToken;
        var timeout = TimeSpan.FromSeconds(30);

        Assert.False(await Task.Run(() => BinaryValue.TryFromEncodedString(encoded, BinaryStringEncoding.Base62, out _))
            .WaitAsync(timeout, cancellationToken));
        Assert.False(await Task.Run(() => BinaryValue.TryFromBase62EncodedString(encoded, out _))
            .WaitAsync(timeout, cancellationToken));
        Assert.False(await Task.Run(() => BinaryValue.TryFromEncodedBytes(
                System.Text.Encoding.ASCII.GetBytes(encoded), BinaryStringEncoding.Base62, out _))
            .WaitAsync(timeout, cancellationToken));
        _ = await Assert.ThrowsAsync<InvalidDataException>(
            () => Task.Run(() => BinaryValue.FromBase62(encoded)).WaitAsync(timeout, cancellationToken));
    }

    [Fact]
    public void TryFromEncodedBytes_decodes_base62_at_the_maximum_length()
    {
        var encoded = System.Text.Encoding.ASCII.GetBytes(new string('z', Base62Converter.MaxDecodeLength));

        Assert.True(BinaryValue.TryFromEncodedBytes(encoded, BinaryStringEncoding.Base62, out _));
        Assert.False(BinaryValue.TryFromEncodedBytes([.. encoded, (byte)'z'], BinaryStringEncoding.Base62, out _));
    }

    [Fact]
    public void TryFromEncodedBytes_RejectsInvalidBase62WithoutAllocating()
    {
        ReadOnlySpan<byte> invalid = [0x30, 0xFF];
        _ = BinaryValue.TryFromEncodedBytes(invalid, BinaryStringEncoding.Base62, out _);

        var before = AllocationCounter.Start();
        var success = BinaryValue.TryFromEncodedBytes(invalid, BinaryStringEncoding.Base62, out var value);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.False(success);
        Assert.Equal(BinaryValue.Empty, value);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void TryFromBase64String_WithValidData_ShouldReturnTrue()
    {
        Assert.True(BinaryValue.TryFromBase64EncodedString("/w==", out var decoded));
        Assert.Equal(new BinaryValue([0xFF]), decoded);
    }

    [Theory]
    [InlineData("3g=")]
    [InlineData("3")]
    [InlineData("3g==3g==")]
    [InlineData("3q2_")]
    [InlineData("3q2\u00e9")]
    public void FromBase64_WithInvalidData_ShouldFail(string encoded)
    {
        Assert.False(BinaryValue.TryFromBase64EncodedString(encoded, out var decoded));
        Assert.Equal(default, decoded);

        Assert.False(BinaryValue.TryFromEncodedBytes(Encoding.UTF8.GetBytes(encoded), BinaryStringEncoding.Base64, out decoded));
        Assert.Equal(default, decoded);

        _ = Assert.Throws<FormatException>(() => BinaryValue.FromBase64(encoded));
    }

    [Theory]
    [InlineData("ff", BinaryStringEncoding.HexLower)]
    [InlineData("FF", BinaryStringEncoding.HexUpper)]
    public void TryFromHexString_WithValidData_ShouldReturnTrue(string text, BinaryStringEncoding encoding)
    {
        Assert.True(BinaryValue.TryFromEncodedString(text, encoding, out var decoded));
        Assert.Equal(new BinaryValue([0xFF]), decoded);
    }

    [Fact]
    public void TryFromEncodedBytes_WithLowerHex_ShouldRejectUpperCase()
    {
        var result = BinaryValue.TryFromEncodedBytes("AB"u8, BinaryStringEncoding.HexLower, out var decoded);

        Assert.False(result);
        Assert.Equal(BinaryValue.Empty, decoded);
    }

    [Fact]
    public void TryFromEncodedBytes_WithUpperHex_ShouldRejectLowerCase()
    {
        var result = BinaryValue.TryFromEncodedBytes("ab"u8, BinaryStringEncoding.HexUpper, out var decoded);

        Assert.False(result);
        Assert.Equal(BinaryValue.Empty, decoded);
    }

    [Fact]
    public void TryFromEncodedString_WithOddLengthHex_ShouldReturnFalse()
    {
        var result = BinaryValue.TryFromEncodedString("a", BinaryStringEncoding.HexLower, out var decoded);

        Assert.False(result);
        Assert.Equal(BinaryValue.Empty, decoded);
    }

    [Fact]
    public void FromHexLower_WithUpperCaseHex_ShouldThrowFormatException()
    {
        _ = Assert.Throws<FormatException>(() => BinaryValue.FromHexLower("AB"));
    }

    [Fact]
    public void FromHexUpper_WithLowerCaseHex_ShouldThrowFormatException()
    {
        _ = Assert.Throws<FormatException>(() => BinaryValue.FromHexUpper("ab"));
    }

    [Fact]
    public void ToString_WithNoArguments_ShouldFormatAsBase64()
    {
        // Arrange
        const string base64 = "SGVsbG8gV29ybGQh"; // "Hello World!"
        var value = BinaryValue.FromEncodedString("Hello World!");

        // Act
        var result = value.ToString();

        // Assert
        Assert.Equal(base64, result);
    }

    [Fact]
    public void Serialize_ShouldFormatAsBase64()
    {
        // Arrange
        const string base64 = "SGVsbG8gV29ybGQh"; // "Hello World!"
        var value = BinaryValue.FromEncodedString("Hello World!");

        // Act
        var result = JsonSerializer.Serialize(value);

        // Assert
        Assert.Equal($"\"{base64}\"", result);
    }

    [Fact]
    public void JsonSerialize_ShouldBeRoundtrippable()
    {
        // Arrange
        var value = new BinaryValue([0, 1, 0xFE, 0xFF]);

        // Act
        var json = JsonSerializer.Serialize(value);
        var deserialized = JsonSerializer.Deserialize<BinaryValue>(json);

        // Assert
        Assert.Equal(value, deserialized);
    }

    [Fact]
    public void TryFormat_WithNoFormatString_ShouldFormatAsBase64()
    {
        // Arrange
        var value = BinaryValue.FromEncodedString("Hello World!");
        var buffer = new char[16];

        // Act
        var result = value.TryFormat(buffer, out var charsWritten, format: default, provider: default);

        // Assert
        Assert.True(result);
        Assert.Equal(16, charsWritten);
        Assert.True(buffer.AsSpan() is "SGVsbG8gV29ybGQh");
    }

    [Fact]
    public void ToString_WithNoFormat_ShouldFormatAsBase64()
    {
        var value = BinaryValue.FromEncodedString("Hello World!");
        Assert.Equal("SGVsbG8gV29ybGQh", value.ToString(null, null));
    }

    [Fact]
    public void GetRepeatableHashCode_ReturnsExpectedValue()
    {
        var value = BinaryValue.FromEncodedString("Hello World!");
        Assert.Equal(7439449919651422933u, value.GetRepeatableHashCode());
    }

    [Theory]
    [InlineData("G")]
    [InlineData("B")]
    [InlineData("b")]
    public void TryFormat_Base62OrBase64WithShortDestination_ReturnsFalse(string format)
    {
        var value = new BinaryValue([0, 0, 1, 2, 3, 255]);
        Span<byte> destination = stackalloc byte[2];
        Assert.False(value.TryFormat(destination, out var written, format, null));
        Assert.Equal(0, written);
    }
}
