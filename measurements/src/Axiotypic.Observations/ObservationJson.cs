// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Measurements;
using static Axiotypic.Measurements.JsonField;

namespace Axiotypic.Observations;

/// <summary>Exchanges typed batches and versioned observation datasets without inferring types from payload names.</summary>
public static partial class ObservationJson
{
    // This version covers row layout and the embedded version 1 definitions in a dataset.
    private const int Format = 1;

    private const int FlushLength = 1 << 16;

    private static void CheckFormat(JsonField root)
    {
        if (root.Required("format").Int32() != Format)
        {
            throw Error("$.format", "Unsupported observation format.");
        }
    }

    /// <summary>Writes one batch in its stored representation, leaving the destination open.</summary>
    /// <exception cref="NotSupportedException">A domain or stored type has no portable codec.</exception>
    /// <exception cref="JsonException">A text field contains an unpaired surrogate.</exception>
    public static void WriteBatch<T>(Stream destination, ObservationBatch<T> batch) where T : notnull
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(batch);
        CatalogJson.CheckPortable(batch.Definition);
        CheckContexts(batch);
        using var writer = new Utf8JsonWriter(destination);
        WriteBatch(writer, batch, standalone: true);
    }

    /// <summary>Reads one batch against an existing catalog, resolving the exact ID and stored type.</summary>
    /// <exception cref="JsonException">The document is invalid, incompatible or exceeds a reader limit.</exception>
    /// <exception cref="NotSupportedException">A domain or stored type has no portable codec.</exception>
    public static ObservationBatch<T> ReadBatch<T>(Stream source, VariableCatalog catalog, ObservationJsonLimits limits)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(limits);
        var codec = Codec<T>();
        using var document = ReadDocument(source, limits.MaxBytes, limits.MaxDepth);
        var batch = new JsonField(document.RootElement, "$");
        batch.CheckObject("format", "definition", "rows");
        CheckFormat(batch);
        var id = ReadReference(batch);
        if (!catalog.TryResolve<T>(id, out var definition, out var issue))
        {
            throw Error("$.definition", issue.Code);
        }

        // The document holds none of the text of the definition, so do not check that here.
        if (definition.DomainKind == DomainKind.Custom)
        {
            throw new NotSupportedException("UnsupportedDomain. The values of a custom domain cannot be read.");
        }

        return ReadRows(batch.Required("rows"), definition, codec.ReadScalar, limits.MaxRows);
    }

    private static void CheckContexts<T>(ObservationBatch<T> batch) where T : notnull
    {
        foreach (var row in batch)
        {
            var context = row.Context;
            CheckText(context.CaseKey);
            CheckText(context.RecordKey);
            CheckText(context.SourceKey);
            CheckText(context.TargetKey);
            CheckText(context.ProcedureKey);
        }
    }

    private static DefinitionId ReadReference(JsonField batch)
    {
        var reference = batch.Required("definition");
        reference.CheckObject("key", "revision");
        int revision = reference.Required("revision").Int32();
        if (revision < 1)
        {
            throw Error(reference.Path + ".revision", "A positive revision is required.");
        }

        return new DefinitionId(reference.Required("key").Nonblank(), revision);
    }

    private static ObservationBatch<T> ReadRows<T>(JsonField rows, VariableDefinition<T> definition,
        Func<JsonField, T> read, int maxRows) where T : notnull
    {
        int count = rows.Count(maxRows);
        return new ObservationBatch<T>(definition, EnumerateRows(rows, definition, read), count);
    }

    private static IEnumerable<Observation<T>> EnumerateRows<T>(JsonField rows, VariableDefinition<T> definition,
        Func<JsonField, T> read) where T : notnull
    {
        var row = new JsonRecord("case", "record", "source", "target", "procedure", "effective",
            "resultAt", "recordedAt", "value", "missing");
        foreach (var item in rows.Items())
        {
            row.Read(item);
            var value = row.Optional("value");
            var missing = row.Optional("missing");
            if (value.HasValue == missing.HasValue)
            {
                throw Error(item.Path, "Expected exactly one of value or missing.");
            }

            var context = new ObservationContext(row.Required("case").Nonblank(), row.Optional("record")?.Nonblank(),
                ReadEffective(row.Optional("effective")), row.Optional("source")?.Nonblank(),
                row.Optional("target")?.Nonblank(), row.Optional("procedure")?.Nonblank(),
                ReadOptionalTime(row.Optional("resultAt")), ReadOptionalTime(row.Optional("recordedAt")));
            if (missing is { } reason)
            {
                yield return Observation.Missing(definition, context, ReadReason(reason));
                continue;
            }

            var field = value!.Value;
            T stored = read(field);
            if (!Observation.TryRecordStored(definition, context, stored, out var observation, out var issue))
            {
                throw Error(field.Path, issue.Code);
            }

            yield return observation;
        }
    }

    private static MissingReason ReadReason(JsonField reason) => reason.Text() switch
    {
        "unknown" => MissingReason.Unknown,
        "declined" => MissingReason.Declined,
        "notApplicable" => MissingReason.NotApplicable,
        "notCollected" => MissingReason.NotCollected,
        _ => throw Error(reason.Path, "Unknown missing reason."),
    };

    private static EffectiveTime? ReadEffective(JsonField? effective)
    {
        if (effective is not { } field)
        {
            return null;
        }

        if (field.Optional("instant") is { } instant)
        {
            field.CheckObject("instant");
            return EffectiveTime.At(ReadTime(instant));
        }

        field.CheckObject("start", "end");
        var start = ReadTime(field.Required("start"));
        var end = ReadTime(field.Required("end"));
        if (end <= start)
        {
            throw Error(field.Path + ".end", "The interval must end after its start.");
        }

        return EffectiveTime.During(start, end);
    }

    private static DateTimeOffset? ReadOptionalTime(JsonField? field) => field is { } time ? ReadTime(time) : null;

    private static DateTimeOffset ReadTime(JsonField field)
    {
        // Require an explicit offset and at most seven fractional digits. The platform
        // reader otherwise assumes a local offset or silently drops sub-tick precision.
        var text = field.RawText();
        int length = text.Length > 0 && text[^1] == 'Z' ? text.Length - 1
            : text.Length >= 6 && text[^6] is (byte)'+' or (byte)'-' ? text.Length - 6 : -1;
        if ((length != 19 && (length < 21 || length > 27 || text[19] != '.')) ||
            !field.Value.TryGetDateTimeOffset(out var time))
        {
            throw Error(field.Path, "Expected a timestamp with seconds, an explicit offset and at most seven fractional digits.");
        }

        return time;
    }

    private static void WriteBatch<T>(Utf8JsonWriter writer, ObservationBatch<T> batch, bool standalone)
        where T : notnull
    {
        writer.WriteStartObject();
        if (standalone) writer.WriteNumber("format", Format);
        writer.WriteStartObject("definition");
        writer.WriteString("key", batch.Definition.Id.Key);
        writer.WriteNumber("revision", batch.Definition.Id.Revision);
        writer.WriteEndObject();
        writer.WriteStartArray("rows");
        foreach (var row in batch)
        {
            writer.WriteStartObject();
            var context = row.Context;
            writer.WriteString("case", context.CaseKey);
            if (context.RecordKey != null) writer.WriteString("record", context.RecordKey);
            if (context.SourceKey != null) writer.WriteString("source", context.SourceKey);
            if (context.TargetKey != null) writer.WriteString("target", context.TargetKey);
            if (context.ProcedureKey != null) writer.WriteString("procedure", context.ProcedureKey);
            if (context.Effective is { } effective)
            {
                writer.WriteStartObject("effective");
                if (effective.End is { } end)
                {
                    writer.WriteString("start", effective.Start);
                    writer.WriteString("end", end);
                }
                else
                {
                    writer.WriteString("instant", effective.Start);
                }

                writer.WriteEndObject();
            }

            if (context.ResultAt is { } resultAt) writer.WriteString("resultAt", resultAt);
            if (context.RecordedAt is { } recordedAt) writer.WriteString("recordedAt", recordedAt);
            if (row.TryGetValue(out var value))
            {
                WriteValue(writer, "value", value);
            }
            else
            {
                writer.WriteString("missing", row.Reason switch
                {
                    MissingReason.Unknown => "unknown",
                    MissingReason.Declined => "declined",
                    MissingReason.NotApplicable => "notApplicable",
                    MissingReason.NotCollected => "notCollected",
                    _ => throw new InvalidOperationException("Missing reason required."),
                });
            }

            writer.WriteEndObject();
            // The writer otherwise holds the whole document in memory until the end.
            if (writer.BytesPending > FlushLength) writer.Flush();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
