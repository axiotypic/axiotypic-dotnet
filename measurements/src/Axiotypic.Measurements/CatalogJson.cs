// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Units;
using static Axiotypic.Measurements.JsonField;

namespace Axiotypic.Measurements;

/// <summary>Reads and writes version 1 catalog-only JSON using a closed set of portable types.</summary>
public static partial class CatalogJson
{
    private const int Format = 1;

    private static string ScaleTag(MeasurementScale scale) => scale switch
    {
        MeasurementScale.Nominal => "nominal",
        MeasurementScale.Ordinal => "ordinal",
        MeasurementScale.Interval => "interval",
        MeasurementScale.Ratio => "ratio",
        MeasurementScale.Absolute => "absolute",
        _ => throw new ArgumentOutOfRangeException(nameof(scale)),
    };

    private static string KindTag(QuantityKind kind) => kind switch
    {
        QuantityKind.Duration => "duration",
        QuantityKind.Length => "length",
        QuantityKind.Mass => "mass",
        QuantityKind.Count => "count",
        QuantityKind.Fraction => "fraction",
        QuantityKind.Temperature => "temperature",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static string TypeTag(Type type)
    {
        if (type == typeof(string)) return "string";
        if (type == typeof(bool)) return "boolean";
        if (type == typeof(byte)) return "byte";
        if (type == typeof(int)) return "int32";
        if (type == typeof(ulong)) return "uint64";
        if (type == typeof(decimal)) return "decimal";
        throw new NotSupportedException("UnsupportedDomain. The stored type has no portable catalog codec.");
    }

    /// <summary>Writes an explicit catalog export, leaving the destination stream open.</summary>
    /// <exception cref="NotSupportedException">A domain or stored type has no portable codec.</exception>
    /// <exception cref="JsonException">A text field contains an unpaired surrogate.</exception>
    public static void Write(Stream destination, VariableCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(catalog);
        CheckPortable(catalog);
        using var writer = new Utf8JsonWriter(destination);
        writer.WriteStartObject();
        writer.WriteNumber("format", Format);
        writer.WritePropertyName("definitions");
        WriteDefinitionsCore(writer, catalog, flush: true);
        writer.WriteEndObject();
    }

    /// <summary>Checks all definitions before exporting any part of a containing document.</summary>
    /// <exception cref="NotSupportedException">A definition has no portable codec.</exception>
    /// <exception cref="JsonException">A text field contains an unpaired surrogate.</exception>
    public static void CheckPortable(VariableCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        // Reject unsupported schemas before emitting any part of the file.
        foreach (var definition in catalog.Definitions)
        {
            CheckPortable(definition);
        }
    }

    /// <summary>Checks a definition for use in version 1 portable documents.</summary>
    /// <exception cref="NotSupportedException">The definition has no portable codec.</exception>
    /// <exception cref="JsonException">A text field contains an unpaired surrogate.</exception>
    public static void CheckPortable(IVariableDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (definition.DomainKind == DomainKind.Custom)
        {
            throw new NotSupportedException("UnsupportedDomain. Custom domains cannot be exported.");
        }

        if (definition is not ICatalogEntry)
        {
            throw new NotSupportedException("UnsupportedDefinition. Only a definition created by Variable can be exported.");
        }

        _ = TypeTag(definition.ValueType);
        CheckText(definition.Id.Key);
        var metadata = definition.Metadata;
        CheckText(metadata.PropertyKey);
        CheckText(metadata.PopulationKey);
        CheckText(metadata.Label);
        CheckText(metadata.Description);
        foreach (var category in definition.DescribeDomain().Categories)
        {
            CheckText(category.Key);
            CheckText(category.Code as string);
            CheckText(category.Label);
        }
    }

    /// <summary>Writes a version 1 array of definitions as a JSON value, leaving the writer open.</summary>
    /// <remarks>The caller supplies the property name when embedding the array in an object and controls when to flush.</remarks>
    /// <exception cref="NotSupportedException">A definition has no portable codec.</exception>
    /// <exception cref="JsonException">A text field contains an unpaired surrogate.</exception>
    public static void WriteDefinitions(Utf8JsonWriter writer, VariableCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(catalog);
        CheckPortable(catalog);
        WriteDefinitionsCore(writer, catalog, flush: false);
    }

    // The catalog has passed CheckPortable or came from the version 1 reader.
    internal static void WriteDefinitionsCore(Utf8JsonWriter writer, VariableCatalog catalog, bool flush)
    {
        writer.WriteStartArray();
        foreach (var definition in catalog.Definitions)
        {
            WriteDefinition(writer, definition, flush);
            if (flush) FlushIfNeeded(writer);
        }

        writer.WriteEndArray();
    }

    private static void WriteDefinition(Utf8JsonWriter writer, IVariableDefinition definition, bool flush)
    {
        writer.WriteStartObject();
        writer.WriteString("key", definition.Id.Key);
        writer.WriteNumber("revision", definition.Id.Revision);
        writer.WriteString("scale", ScaleTag(definition.Scale));
        writer.WriteString("valueType", TypeTag(definition.ValueType));
        writer.WriteStartObject("domain");
        var domain = definition.DescribeDomain();
        if (domain.Kind == DomainKind.Numeric)
        {
            writer.WriteString("kind", "numeric");
            WriteValue(writer, "minimum", domain.Minimum!);
            WriteValue(writer, "maximum", domain.Maximum!);
        }
        else
        {
            writer.WriteString("kind", "categorical");
            writer.WriteStartArray("categories");
            foreach (var category in domain.Categories)
            {
                writer.WriteStartObject();
                writer.WriteString("key", category.Key);
                WriteValue(writer, "code", category.Code);
                writer.WriteString("label", category.Label);
                writer.WriteEndObject();
                if (flush) FlushIfNeeded(writer);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
        if (definition.StorageUnit is { } unit)
        {
            writer.WriteString("quantityKind", KindTag(unit.Kind));
            writer.WriteString("unit", unit.Code.Text);
        }

        var metadata = definition.Metadata;
        if (metadata.PropertyKey != null || metadata.PopulationKey != null || metadata.Label != null || metadata.Description != null)
        {
            writer.WriteStartObject("metadata");
            if (metadata.PropertyKey != null) writer.WriteString("propertyKey", metadata.PropertyKey);
            if (metadata.PopulationKey != null) writer.WriteString("populationKey", metadata.PopulationKey);
            if (metadata.Label != null) writer.WriteString("label", metadata.Label);
            if (metadata.Description != null) writer.WriteString("description", metadata.Description);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }
}
