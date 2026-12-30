// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi;

/// <summary>
/// Combines a mapped type's limits with the constraints on one property. If two constraints need
/// the same keyword and neither can replace the other, both must hold. Emit the second in allOf.
/// </summary>
internal readonly record struct SchemaLimits(
    string? Pattern,
    int? MinLength,
    int? MaxLength,
    string? Minimum,
    string? Maximum,
    string? ExclusiveMinimum,
    string? ExclusiveMaximum,
    decimal? MultipleOf)
{
    internal OpenApiSchema? Additional { get; private init; }

    internal static SchemaLimits Of(OpenApiSchema schema)
    {
        return new(
            schema.Pattern,
            schema.MinLength,
            schema.MaxLength,
            schema.Minimum,
            schema.Maximum,
            schema.ExclusiveMinimum,
            schema.ExclusiveMaximum,
            schema.MultipleOf);
    }

    internal SchemaLimits Narrow(JsonSchemaType? type, OpenApiSchema property)
    {
        var result = this;
        OpenApiSchema? additional = null;
        if ((type & JsonSchemaType.String) != 0)
        {
            if (Pattern is not null && property.Pattern is { } pattern && pattern != Pattern)
            {
                additional = new() { Pattern = pattern };
            }

            result = result with
            {
                Pattern = Pattern ?? property.Pattern,
                MinLength = MinLength > property.MinLength ? MinLength : property.MinLength ?? MinLength,
                MaxLength = MaxLength < property.MaxLength ? MaxLength : property.MaxLength ?? MaxLength,
            };
        }

        if ((type & (JsonSchemaType.Integer | JsonSchemaType.Number)) != 0)
        {
            if (MultipleOf is not null && property.MultipleOf is { } multiple && multiple != MultipleOf)
            {
                (additional ??= new()).MultipleOf = multiple;
            }

            result = result with
            {
                Minimum = Bound(Minimum, property.Minimum, lower: true,
                    static (schema, value) => schema.Minimum = value),
                Maximum = Bound(Maximum, property.Maximum, lower: false,
                    static (schema, value) => schema.Maximum = value),
                ExclusiveMinimum = Bound(ExclusiveMinimum, property.ExclusiveMinimum, lower: true,
                    static (schema, value) => schema.ExclusiveMinimum = value),
                ExclusiveMaximum = Bound(ExclusiveMaximum, property.ExclusiveMaximum, lower: false,
                    static (schema, value) => schema.ExclusiveMaximum = value),
                MultipleOf = MultipleOf ?? property.MultipleOf,
            };
        }

        return result with { Additional = additional };

        string? Bound(string? mapped, string? annotated, bool lower, Action<OpenApiSchema, string> add)
        {
            if (mapped is null || annotated is null || mapped == annotated)
            {
                return mapped ?? annotated;
            }

            // JSON numbers can exceed decimal's range or round to the same value.
            if (decimal.TryParse(mapped, NumberStyles.Float, CultureInfo.InvariantCulture, out var first)
                && decimal.TryParse(annotated, NumberStyles.Float, CultureInfo.InvariantCulture, out var second)
                && first != second)
            {
                return (first > second) == lower ? mapped : annotated;
            }

            add(additional ??= new(), annotated);
            return mapped;
        }
    }
}
