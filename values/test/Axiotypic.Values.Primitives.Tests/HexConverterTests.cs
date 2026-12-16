// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Values.Primitives;

public class HexConverterTests
{
    [Theory]
    [InlineData("X", BinaryStringEncoding.HexUpper, "00ABFF")]
    [InlineData("x", BinaryStringEncoding.HexLower, "00abff")]
    public void FormatAndDecodeInBothEncodings(string format, BinaryStringEncoding encoding, string expected)
    {
        var value = new BinaryValue([0x00, 0xab, 0xff]);
        Span<byte> bytes = stackalloc byte[6];
        Span<char> chars = stackalloc char[6];

        Assert.True(value.TryFormat(bytes, out var bytesWritten, format, null));
        Assert.True(value.TryFormat(chars, out var charsWritten, format, null));
        Assert.Equal(bytes.Length, bytesWritten);
        Assert.Equal(chars.Length, charsWritten);
        Assert.Equal(expected, Encoding.UTF8.GetString(bytes));
        Assert.Equal(expected, chars.ToString());
        Assert.Equal(expected, value.ToString(encoding));
        Assert.True(BinaryValue.TryFromEncodedBytes(bytes, encoding, out var decodedBytes));
        Assert.True(BinaryValue.TryFromEncodedChars(chars, encoding, out var decodedChars));
        Assert.Equal(value, decodedBytes);
        Assert.Equal(value, decodedChars);
    }

    [Theory]
    [InlineData("X")]
    [InlineData("x")]
    public void ShortDestinationsReportNoOutput(string format)
    {
        var value = new BinaryValue([0xab, 0xcd]);

        Assert.False(value.TryFormat(new byte[3], out var bytesWritten, format, null));
        Assert.False(value.TryFormat(new char[3], out var charsWritten, format, null));
        Assert.Equal(0, bytesWritten);
        Assert.Equal(0, charsWritten);
    }

    [Theory]
    [InlineData("ABC", BinaryStringEncoding.HexUpper)]
    [InlineData("abc", BinaryStringEncoding.HexLower)]
    [InlineData("0a", BinaryStringEncoding.HexUpper)]
    [InlineData("0A", BinaryStringEncoding.HexLower)]
    [InlineData("0G", BinaryStringEncoding.HexUpper)]
    [InlineData("0g", BinaryStringEncoding.HexLower)]
    public void RejectInvalidInputInBothEncodings(string text, BinaryStringEncoding encoding)
    {
        Assert.False(BinaryValue.TryFromEncodedBytes(Encoding.UTF8.GetBytes(text), encoding, out var bytes));
        Assert.False(BinaryValue.TryFromEncodedChars(text, encoding, out var chars));
        Assert.Equal(BinaryValue.Empty, bytes);
        Assert.Equal(BinaryValue.Empty, chars);
        _ = Assert.Throws<FormatException>(() => BinaryValue.FromEncodedString(text, encoding));
    }
}
