// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Values.Primitives.Tests.Text.Json.Serialization;

public class JsonStringBinaryValueBase64ConverterTests
{
    private static readonly JsonSerializerOptions s_options = new() { Converters = { JsonStringBinaryValueBase64Converter.Default } };

    [Theory]
    [InlineData(new byte[0], "\"\"")]
    [InlineData(new byte[] { 0xDE }, "\"3g==\"")]
    [InlineData(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }, "\"3q2+7w==\"")]
    public void RoundTrip_PreservesBytes(byte[] bytes, string json)
    {
        var value = new BinaryValue(bytes);

        Assert.Equal(json, JsonSerializer.Serialize(value, s_options));
        Assert.Equal(value, JsonSerializer.Deserialize<BinaryValue>(json, s_options));
    }

    [Theory]
    [InlineData("\"3g=\"")]
    [InlineData("\"3\"")]
    [InlineData("\"3g==3g==\"")]
    [InlineData("\"3q2_\"")]
    [InlineData("123")]
    [InlineData("null")]
    public void Read_InvalidValue_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<BinaryValue>(json, s_options));
    }

    [Fact]
    public void Write_NullWriter_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => JsonStringBinaryValueBase64Converter.Default.Write(null!, BinaryValue.Empty, s_options));
    }
}
