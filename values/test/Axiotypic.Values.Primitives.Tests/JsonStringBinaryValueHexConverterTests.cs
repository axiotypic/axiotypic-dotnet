// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Primitives.Text.Json.Serialization;

namespace Axiotypic.Values.Primitives.Tests.Text.Json.Serialization;

public class JsonStringBinaryValueHexConverterTests
{
    private static readonly JsonSerializerOptions s_options = new() { Converters = { JsonStringBinaryValueHexConverter.Default } };

    [Fact]
    public void RoundTrip_NonEmpty_PreservesBytes()
    {
        var value = new BinaryValue([0xDE, 0xAD, 0xBE, 0xEF]);
        var json = JsonSerializer.Serialize(value, s_options);
        Assert.Equal("\"deadbeef\"", json);

        var deserialised = JsonSerializer.Deserialize<BinaryValue>(json, s_options);
        Assert.Equal(value, deserialised);
    }

    [Theory]
    [InlineData("\"DEADBEEF\"")]
    [InlineData("\"DeAdbEeF\"")]
    public void Read_AcceptsEitherCase(string json)
    {
        Assert.Equal(new BinaryValue([0xDE, 0xAD, 0xBE, 0xEF]), JsonSerializer.Deserialize<BinaryValue>(json, s_options));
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
    public void Read_InvalidHex_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<BinaryValue>(json, s_options));
    }

    [Fact]
    public void Write_NullWriter_Throws()
    {
        _ = Assert.Throws<ArgumentNullException>(
            () => JsonStringBinaryValueHexConverter.Default.Write(null!, BinaryValue.Empty, s_options));
    }
}
