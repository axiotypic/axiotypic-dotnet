// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers;
using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.DataFrames.Serialization;

public sealed class NumberValueJsonWriterHalfTests
{
    [Theory]
    [InlineData(0.0f)]
    [InlineData(1.5f)]
    [InlineData(65504.0f)]
    [InlineData(-65504.0f)]
    public void GenericNumberWriterWritesFiniteHalfAsANumber(float value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);

        NumberValueJsonWriter.WriteNumberValue(writer, (Half)value);
        writer.Flush();

        using var json = JsonDocument.Parse(buffer.WrittenMemory);
        Assert.Equal(JsonValueKind.Number, json.RootElement.ValueKind);
        Assert.Equal(value, json.RootElement.GetSingle());
    }

    [Theory]
    [InlineData(float.NaN, "NaN")]
    [InlineData(float.PositiveInfinity, "Infinity")]
    [InlineData(float.NegativeInfinity, "-Infinity")]
    public void NamedHalfValuesRequireExplicitOptIn(float value, string expected)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        _ = Assert.Throws<ArgumentException>(() => NumberValueJsonWriter.WriteNumberValue(writer, (Half)value));

        NumberValueJsonWriter.WriteNumberValue(writer, (Half)value, allowNamedFloatingPointLiterals: true);
        writer.Flush();

        using var json = JsonDocument.Parse(buffer.WrittenMemory);
        Assert.Equal(expected, json.RootElement.GetString());
    }
}
