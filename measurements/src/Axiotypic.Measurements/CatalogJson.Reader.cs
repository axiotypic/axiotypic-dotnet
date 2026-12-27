// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Text.Json;
using Axiotypic.Values.Units;
using static Axiotypic.Measurements.JsonField;

namespace Axiotypic.Measurements;

public static partial class CatalogJson
{
    /// <summary>Reads one complete UTF-8 catalog within the specified limits, leaving the stream open.</summary>
    /// <exception cref="JsonException">The input is invalid, unsupported, conflicting or exceeds a reader limit.</exception>
    public static VariableCatalog Read(Stream source, CatalogJsonLimits limits)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(limits);
        using var document = JsonField.ReadDocument(source, limits.MaxBytes, limits.MaxDepth);
        var root = new JsonField(document.RootElement, "$");
        root.CheckObject("format", "definitions");
        if (root.Required("format").Int32() != Format)
        {
            throw Error("$.format", "Unsupported catalog format.");
        }

        return ReadDefinitions(root.Required("definitions").Value, limits.MaxDefinitions, limits.MaxCategories);
    }

    /// <summary>Reads a version 1 definitions array from a containing JSON document.</summary>
    /// <remarks>
    /// The caller bounds bytes and depth when parsing the document. Both counts cover the entire array. The path of an error
    /// starts with <c>$.definitions</c>, whatever the containing document calls the array.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A count limit is negative.</exception>
    /// <exception cref="JsonException">The definitions are invalid, conflicting or exceed a count limit.</exception>
    public static VariableCatalog ReadDefinitions(JsonElement element, int maxDefinitions, int maxCategories)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxDefinitions);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCategories);
        var array = new JsonField(element, "$.definitions");
        int length = array.Count(maxDefinitions);
        var definitions = new IVariableDefinition[length];
        int remainingCategories = maxCategories;
        int i = 0;
        foreach (var item in array.Items())
        {
            try
            {
                definitions[i++] = ReadDefinition(item, ref remainingCategories);
            }
            catch (ArgumentException ex)
            {
                // The factories check relationships between fields after the reader has checked each token.
                string path = ex.ParamName switch
                {
                    "scale" => item.Path + ".scale",
                    "maximum" => item.Path + ".domain.maximum",
                    "categories" => item.Path + ".domain.categories",
                    _ => item.Path,
                };
                throw Error(path, "Invalid definition.", ex);
            }
        }

        try
        {
            return VariableCatalog.Create(definitions);
        }
        catch (DefinitionConflictException ex)
        {
            throw Error(FormattableString.Invariant($"$.definitions[{ex.Index}].{ex.Report.Differences[0].Path}"),
                "DefinitionConflict.", ex);
        }
    }

    private static IVariableDefinition ReadDefinition(JsonField item, ref int remainingCategories)
    {
        item.CheckObject("key", "revision", "scale", "valueType", "domain", "quantityKind", "unit", "metadata");
        var id = item.ReadId();
        var scaleField = item.Required("scale");
        var scale = scaleField.Text() switch
        {
            "nominal" => MeasurementScale.Nominal,
            "ordinal" => MeasurementScale.Ordinal,
            "interval" => MeasurementScale.Interval,
            "ratio" => MeasurementScale.Ratio,
            "absolute" => MeasurementScale.Absolute,
            _ => throw Error(scaleField.Path, "Unknown measurement scale."),
        };
        VariableMetadata? metadata = null;
        if (item.Optional("metadata") is { } meta)
        {
            meta.CheckObject("propertyKey", "populationKey", "label", "description");
            metadata = new VariableMetadata(meta.Optional("propertyKey")?.Text(), meta.Optional("populationKey")?.Text(),
                meta.Optional("label")?.Text(), meta.Optional("description")?.Text());
        }

        var domain = item.Required("domain");
        var kind = domain.Required("kind");
        var type = item.Required("valueType");
        string tag = type.Text();
        var unit = ReadUnit(item);
        switch (kind.Text())
        {
            case "numeric":
                domain.CheckObject("kind", "minimum", "maximum");
                if (unit != null)
                {
                    if (tag != "decimal")
                    {
                        throw Error(type.Path, "A quantity must store decimal values.");
                    }

                    return Variable.Quantity(id, scale, unit, Bounds(domain, f => f.Decimal()), metadata);
                }

                return tag switch
                {
                    "byte" => Variable.Numeric(id, scale, Bounds(domain, f => f.Byte()), metadata),
                    "int32" => Variable.Numeric(id, scale, Bounds(domain, f => f.Int32()), metadata),
                    "uint64" => Variable.Numeric(id, scale, Bounds(domain, f => f.UInt64()), metadata),
                    "decimal" => Variable.Numeric(id, scale, Bounds(domain, f => f.Decimal()), metadata),
                    _ => throw Error(type.Path, "Unsupported numeric type."),
                };
            case "categorical":
                domain.CheckObject("kind", "categories");
                if (unit != null)
                {
                    throw Error(item.Path + ".unit", "Categories cannot have a storage unit.");
                }

                var categories = domain.Required("categories");
                int count = categories.Count(remainingCategories);
                remainingCategories -= count;
                return tag switch
                {
                    "boolean" => Categories(categories, f => f.Boolean()),
                    "string" => Categories(categories, f => f.Text()),
                    "byte" => Categories(categories, f => f.Byte()),
                    "int32" => Categories(categories, f => f.Int32()),
                    "uint64" => Categories(categories, f => f.UInt64()),
                    "decimal" => Categories(categories, f => f.Decimal()),
                    _ => throw Error(type.Path, "Unsupported category type."),
                };
            default:
                throw Error(kind.Path, "UnsupportedDomain.");
        }

        IVariableDefinition Categories<T>(JsonField entries, Func<JsonField, T> read) where T : notnull
        {
            var choices = new Category<T>[entries.Value.GetArrayLength()];
            var entry = new JsonRecord("key", "code", "label");
            int index = 0;
            foreach (var category in entries.Items())
            {
                entry.Read(category);
                choices[index++] = new Category<T>(entry.Required("key").Nonblank(),
                    read(entry.Required("code")), entry.Required("label").Nonblank());
            }

            return Variable.Categorical(id, scale, choices, metadata);
        }
    }

    private static NumericDomain<T> Bounds<T>(JsonField domain, Func<JsonField, T> read) where T : notnull, INumber<T> =>
        new(read(domain.Required("minimum")), read(domain.Required("maximum")));

    private static UnitDefinition? ReadUnit(JsonField item)
    {
        if (item.Optional("quantityKind") is null && item.Optional("unit") is null)
        {
            return null;
        }

        var kind = item.Required("quantityKind");
        var quantityKind = kind.Text() switch
        {
            "duration" => QuantityKind.Duration,
            "length" => QuantityKind.Length,
            "mass" => QuantityKind.Mass,
            "count" => QuantityKind.Count,
            "fraction" => QuantityKind.Fraction,
            "temperature" => QuantityKind.Temperature,
            _ => throw Error(kind.Path, "Unknown quantity kind."),
        };
        var unit = item.Required("unit");
        if (!UnitCode.TryParse(unit.Text(), out var code) ||
            !UnitCatalog.Default.TryResolve(quantityKind, code, out var resolved, out _))
        {
            throw Error(unit.Path, "Unsupported or incompatible unit.");
        }

        return resolved;
    }
}
