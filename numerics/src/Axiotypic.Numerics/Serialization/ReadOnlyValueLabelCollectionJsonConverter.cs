// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Numerics.Serialization;

/// <summary>
/// JSON converter for the type-erased <see cref="ReadOnlyValueLabelCollection"/>.
/// Reads a snapshot using the embedded data-type tag; writes through <see cref="ValueLabelCollectionJsonWriter"/>.
/// </summary>
public class ReadOnlyValueLabelCollectionJsonConverter : JsonConverter<ReadOnlyValueLabelCollection>
{
    /// <inheritdoc />
    public override ReadOnlyValueLabelCollection Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var labels = ValueLabelCollectionJsonReader.ReadLabels(ref reader)
            ?? throw new JsonException("Label data type and values must be specified.");
        return labels switch
        {
            ValueLabelCollection<double> values => values.AsReadOnly(),
            ValueLabelCollection<float> values => values.AsReadOnly(),
            ValueLabelCollection<Half> values => values.AsReadOnly(),
            ValueLabelCollection<long> values => values.AsReadOnly(),
            ValueLabelCollection<ulong> values => values.AsReadOnly(),
            ValueLabelCollection<int> values => values.AsReadOnly(),
            ValueLabelCollection<uint> values => values.AsReadOnly(),
            ValueLabelCollection<short> values => values.AsReadOnly(),
            ValueLabelCollection<ushort> values => values.AsReadOnly(),
            ValueLabelCollection<sbyte> values => values.AsReadOnly(),
            ValueLabelCollection<byte> values => values.AsReadOnly(),
            ValueLabelCollection<DateTime64> values => values.AsReadOnly(),
            ValueLabelCollection<DateTime> values => values.AsReadOnly(),
            ValueLabelCollection<DateTimeOffset> values => values.AsReadOnly(),
            ValueLabelCollection<bool> values => values.AsReadOnly(),
            ValueLabelCollection<char> values => values.AsReadOnly(),
            ValueLabelCollection<string> values => values.AsReadOnly(),
            ValueLabelCollection<NaFloat<double>> values => values.AsReadOnly(),
            ValueLabelCollection<NaFloat<float>> values => values.AsReadOnly(),
            ValueLabelCollection<NaFloat<Half>> values => values.AsReadOnly(),
            ValueLabelCollection<NaInt<long>> values => values.AsReadOnly(),
            ValueLabelCollection<NaInt<ulong>> values => values.AsReadOnly(),
            ValueLabelCollection<NaInt<int>> values => values.AsReadOnly(),
            ValueLabelCollection<NaInt<uint>> values => values.AsReadOnly(),
            ValueLabelCollection<NaInt<short>> values => values.AsReadOnly(),
            ValueLabelCollection<NaInt<ushort>> values => values.AsReadOnly(),
            ValueLabelCollection<NaInt<sbyte>> values => values.AsReadOnly(),
            ValueLabelCollection<NaInt<byte>> values => values.AsReadOnly(),
            ValueLabelCollection<NaInt<DateTime64>> values => values.AsReadOnly(),
            ValueLabelCollection<NaValue<DateTime>> values => values.AsReadOnly(),
            ValueLabelCollection<NaValue<DateTimeOffset>> values => values.AsReadOnly(),
            ValueLabelCollection<NaValue<bool>> values => values.AsReadOnly(),
            ValueLabelCollection<NaValue<char>> values => values.AsReadOnly(),
            ValueLabelCollection<NaValue<string>> values => values.AsReadOnly(),
            _ => throw new JsonException("Unsupported label value type."),
        };
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, ReadOnlyValueLabelCollection value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        ValueLabelCollectionJsonWriter.WriteCollection(writer, value, options);
    }
}
