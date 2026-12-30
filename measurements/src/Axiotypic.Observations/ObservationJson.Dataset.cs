// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Measurements;
using static Axiotypic.Measurements.JsonField;

namespace Axiotypic.Observations;

public static partial class ObservationJson
{
    // Dispatch only through these closed generic instantiations, including under Native AOT.
    private static readonly Dictionary<Type, IBatchCodec> Codecs = new()
    {
        [typeof(bool)] = new BatchCodec<bool>(field => field.Boolean()),
        [typeof(byte)] = new BatchCodec<byte>(field => field.Byte()),
        [typeof(int)] = new BatchCodec<int>(field => field.Int32()),
        [typeof(ulong)] = new BatchCodec<ulong>(field => field.UInt64()),
        [typeof(decimal)] = new BatchCodec<decimal>(field => field.Decimal()),
        [typeof(string)] = new BatchCodec<string>(field => field.Text()),
    };

    /// <summary>Reads a version 1 envelope. The row limit covers all batches together.</summary>
    /// <remarks>Byte and depth limits apply to the entire document. The stream remains open.</remarks>
    /// <exception cref="JsonException">The document is invalid or exceeds a reader limit.</exception>
    public static ObservationDataset ReadDataset(Stream source, ObservationDatasetLimits limits)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(limits);

        using var document = ReadDocument(source, limits.MaxBytes, limits.MaxDepth);
        var root = new JsonField(document.RootElement, "$");
        root.CheckObject("format", "definitions", "batches");
        CheckFormat(root);

        var catalog = CatalogJson.ReadDefinitions(root.Required("definitions").Value,
            limits.MaxDefinitions, limits.MaxCategories);
        var array = root.Required("batches");
        var batches = new IObservationBatch[array.Count(limits.MaxBatches)];
        int index = 0;
        int remaining = limits.MaxRows;
        foreach (var field in array.Items())
        {
            field.CheckObject("definition", "rows");
            var id = ReadReference(field);
            if (!catalog.TryGetDefinition(id, out var definition))
            {
                throw Error(field.Path + ".definition", "UnknownDefinition.");
            }

            var batch = Codec(definition.ValueType).Read(field.Required("rows"), definition, remaining);
            remaining -= batch.Count;
            batches[index++] = batch;
        }

        return new ObservationDataset(catalog, batches);
    }

    /// <summary>Writes the entire dataset as a version 1 envelope and leaves the stream open.</summary>
    /// <exception cref="JsonException">A text field contains an unpaired surrogate.</exception>
    public static void WriteDataset(Stream destination, ObservationDataset dataset)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(dataset);
        foreach (var batch in dataset.Batches)
        {
            Codec(batch.Definition.ValueType).CheckContexts(batch);
        }

        using var writer = new Utf8JsonWriter(destination);
        writer.WriteStartObject();
        writer.WriteNumber("format", Format);
        writer.WritePropertyName("definitions");
        CatalogJson.WriteDefinitionsCore(writer, dataset.Catalog, flush: true);
        writer.WriteStartArray("batches");
        foreach (var batch in dataset.Batches)
        {
            Codec(batch.Definition.ValueType).Write(writer, batch);
            FlushIfNeeded(writer);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    internal static bool IsPortableBatch(IObservationBatch batch)
    {
        // Check the closed set of batch types before reading properties supplied by an unknown implementation.
        foreach (var codec in Codecs.Values)
        {
            if (codec.Accepts(batch)) return true;
        }

        return false;
    }

    private static IBatchCodec Codec(Type type) => Codecs.TryGetValue(type, out var codec)
        ? codec : throw new NotSupportedException("UnsupportedDomain. No portable codec exists for the stored type.");

    private static BatchCodec<T> Codec<T>() where T : notnull => (BatchCodec<T>)Codec(typeof(T));

    private interface IBatchCodec
    {
        bool Accepts(IObservationBatch batch);
        void CheckContexts(IObservationBatch batch);
        IObservationBatch Read(JsonField rows, IVariableDefinition definition, int maxRows);
        void Write(Utf8JsonWriter writer, IObservationBatch batch);
    }

    private sealed class BatchCodec<T>(Func<JsonField, T> read) : IBatchCodec where T : notnull
    {
        public Func<JsonField, T> ReadScalar { get; } = read;

        public bool Accepts(IObservationBatch batch) => batch is ObservationBatch<T>;

        public void CheckContexts(IObservationBatch batch) => ObservationJson.CheckContexts((ObservationBatch<T>)batch);

        public IObservationBatch Read(JsonField rows, IVariableDefinition definition, int maxRows) =>
            ReadRows(rows, (VariableDefinition<T>)definition, ReadScalar, maxRows);

        public void Write(Utf8JsonWriter writer, IObservationBatch batch) =>
            WriteBatch(writer, (ObservationBatch<T>)batch, standalone: false);
    }
}
