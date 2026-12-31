// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.OpenApi;
using Axiotypic.Text.Json.Serialization;
using Axiotypic.Values.Text.Json.Serialization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Axiotypic.Values.OpenApi;

/// <summary>
/// Adds ASP.NET Core OpenAPI schemas for Values types, quantities and their JSON converters.
/// </summary>
public static class ValuesOpenApiExtensions
{
    private const string TrimmingJustification =
        "The type is part of the application's JSON contracts, whose metadata the serializer also needs.";

    /// <summary>
    /// Describes Values types, quantities and their JSON converters as the application writes them in JSON.
    /// </summary>
    /// <remarks>
    /// Set <see cref="OpenApiOptions.CreateSchemaReferenceId"/> before registering the first family.
    /// All families in a document share the same mappings.
    /// </remarks>
    /// <param name="options">The options of the document.</param>
    /// <param name="configure">Adds or replaces schemas after the defaults are registered.</param>
    /// <returns>The same document options.</returns>
    public static OpenApiOptions AddValuesSchemas(
        this OpenApiOptions options,
        Action<ValueTypeSchemaOptions>? configure = null)
    {
        var schemas = ValueTypeSchemaOptions.GetOrCreate(options);
        schemas.CreateFallbackSchema = static type => IsSpanSerializable(type) ? CreateText(type) : null;
        schemas.CreateEnum = CreateEnum;
        schemas.AddConverter(typeof(JsonUtf8SpanSerializableValueConverter<,>), CreateBoundedText);
        schemas.AddConverter(typeof(JsonSpanSerializableValueConverter<,>), CreateBoundedText);

        // Each value says how long it is, which can be longer than its type's usual maximum.
        schemas.AddConverter(typeof(CharWritingJsonConverter<>), CreateText);
        schemas.AddConverter(typeof(ByteWritingJsonConverter<>), CreateText);

        // These always write within their type's maximum.
        schemas.AddConverter(typeof(JsonStringAsciiCharNConverter<>), CreateBoundedText);
        schemas.AddConverter(typeof(JsonStringCharNConverter<>), CreateBoundedText);
        schemas.AddConverter(typeof(JsonStringLabelConverter), CreateBoundedText);

        // A converter derived from one of these can write more, such as a prefix, or accept empty text.
        schemas.AddExactConverter(typeof(JsonStringIdentifierConverter), CreateBoundedText);
        schemas.AddExactConverter(typeof(JsonStringTagConverter), static type =>
        {
            var schema = CreateBoundedText(type);
            schema.MinLength = Tag.MinLength;
            return schema;
        });

        schemas.AddConverter(typeof(JsonStringYearDateConverter), static _ => new()
        {
            Type = JsonSchemaType.Integer | JsonSchemaType.String,
            Description = "A full date is a yyyy-MM-dd string. A year alone is a number, except year 1, which is the string 0001. An empty value is an empty string or the legacy number 1.",
        });
        schemas.AddConverter(typeof(JsonStringMassConverter), static _ => Text(
            "mass",
            example: "76.5g",
            description: "An amount in grams followed by the unit abbreviation."));
        schemas.AddConverter(typeof(JsonStringLengthConverter), static _ => Text(
            "length",
            example: "12.5 mm",
            description: "An amount in millimeters followed by the unit abbreviation."));
        schemas.AddConverter(typeof(JsonStringVolumeConverter), static _ => Text(
            "volume",
            example: "2 L",
            description: "An amount followed by the unit abbreviation. A volume without units is an empty string."));
        schemas.AddConverter(typeof(JsonStringBinaryValueBase64Converter), static _ => Text("byte", description: "Base64-encoded binary data."));
        schemas.AddConverter(typeof(JsonStringBinaryValueHexConverter), static _ => Text("hex", description: "Hexadecimal-encoded binary data."));

        // Integers of 32 bits or fewer are int32. A uint64 can exceed int64, and neither float nor double describes
        // the precision of a decimal, so those two have no format.
        schemas.AddConverter(typeof(JsonSByteValueConverter<>), static _ => Number(JsonSchemaType.Integer, "int32"));
        schemas.AddConverter(typeof(JsonByteValueConverter<>), static _ => Number(JsonSchemaType.Integer, "int32"));
        schemas.AddConverter(typeof(JsonInt16ValueConverter<>), static _ => Number(JsonSchemaType.Integer, "int32"));
        schemas.AddConverter(typeof(JsonUInt16ValueConverter<>), static _ => Number(JsonSchemaType.Integer, "int32"));
        schemas.AddConverter(typeof(JsonInt32ValueConverter<>), static _ => Number(JsonSchemaType.Integer, "int32"));
        schemas.AddConverter(typeof(JsonUInt32ValueConverter<>), static _ => Number(JsonSchemaType.Integer, "int64"));
        schemas.AddConverter(typeof(JsonInt64ValueConverter<>), static _ => Number(JsonSchemaType.Integer, "int64"));
        schemas.AddConverter(typeof(JsonUInt64ValueConverter<>), static _ => Number(JsonSchemaType.Integer, null));
        schemas.AddConverter(typeof(JsonSingleValueConverter<>), static _ => Number(JsonSchemaType.Number, "float"));
        schemas.AddConverter(typeof(JsonDoubleValueConverter<>), static _ => Number(JsonSchemaType.Number, "double"));
        schemas.AddConverter(typeof(JsonDecimalValueConverter<>), static _ => Number(JsonSchemaType.Number, null));

        configure?.Invoke(schemas);
        return options;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    private static bool IsSpanSerializable(Type type)
    {
        return Array.Exists(type.GetInterfaces(), static implemented =>
            implemented.IsGenericType
            && (implemented.GetGenericTypeDefinition() == typeof(ISpanSerializable<>)
                || implemented.GetGenericTypeDefinition() == typeof(IUtf8SpanSerializable<>)));
    }

    // Serializes each value with the application's options, so that the list is exactly what the API writes. The options
    // can have no converter for the items of a collection, or another one than the collection uses.
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = TrimmingJustification)]
    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "The application serializes the type with the same options.")]
    private static List<JsonNode>? CreateEnum(Type type, Type converterType, JsonSerializerOptions options)
    {
        if (!Array.Exists(type.GetInterfaces(), static implemented =>
                implemented.IsGenericType && implemented.GetGenericTypeDefinition() == typeof(IEnumeratedValue<>))
            || type.GetProperty(nameof(IEnumeratedValue<>.All), BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                is not IEnumerable values
            || !options.TryGetTypeInfo(type, out var typeInfo)
            || typeInfo.Converter.GetType() != converterType)
        {
            return null;
        }

        return [.. values.Cast<object>().Select(value => JsonSerializer.SerializeToNode(value, type, options)).OfType<JsonNode>()];
    }

    /// <summary>
    /// Creates the schema of a value that is written as a string, with a format named after its type.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2067:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    private static OpenApiSchema CreateText(Type valueType)
    {
        // JSON Schema counts Unicode code points, which are as many as the code units only for ASCII. An
        // application's converter for a tag can write an empty string, so the minimum of a tag does not apply here.
        return Text(
            CreateFormatName(valueType.Name),
            minLength: IsAsciiValue(valueType) && valueType != typeof(Tag) ? GetStaticInt32(valueType, "MinLength") : null);
    }

    /// <summary>
    /// Creates the schema of a value that one of this library's converters writes as a string no longer than its type's
    /// maximum. An example is what that converter writes.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2067:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    private static OpenApiSchema CreateBoundedText(Type valueType)
    {
        var schema = CreateText(valueType);

        // Native AOT can remove the properties that reflection reads below, so name the limits of these two in code.
        if (valueType == typeof(Identifier))
        {
            schema.MaxLength = Identifier.MaxLength;
            schema.Examples = ["cat_YTRBuEVPtNac6vF"];
        }
        else if (valueType == typeof(Tag))
        {
            schema.MaxLength = Tag.MaxLength;
            schema.Examples = ["writing-card"];
        }
        else
        {
            // A value never has more code points than UTF-16 or UTF-8 code units, so either maximum is safe.
            schema.MaxLength = GetStaticInt32(valueType, nameof(ISpanSerializable<>.MaxSerializedCharLength))
                ?? GetStaticInt32(valueType, nameof(IUtf8SpanSerializable<>.MaxSerializedByteLength));
        }

        return schema;
    }

    /// <summary>
    /// Writes a type name in lowercase with hyphens. For example, <c>UriAsciiPath</c> becomes <c>uri-ascii-path</c>,
    /// and <c>XMLPath`1</c> becomes <c>xml-path</c>.
    /// </summary>
    private static string CreateFormatName(string typeName)
    {
        var arity = typeName.IndexOf('`', StringComparison.Ordinal);
        var name = arity < 0 ? typeName : typeName[..arity];
        var builder = new StringBuilder(name.Length + 4);

        for (var i = 0; i < name.Length; i++)
        {
            // A word starts at a capital after a small letter or digit, or at the last capital of an acronym.
            if (i > 0
                && char.IsUpper(name[i])
                && (!char.IsUpper(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                _ = builder.Append('-');
            }

            _ = builder.Append(char.ToLowerInvariant(name[i]));
        }

        return builder.ToString();
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    private static bool IsAsciiValue(Type type)
    {
        return Array.Exists(type.GetInterfaces(), static implemented =>
            implemented.IsGenericType
            && implemented.GetGenericTypeDefinition() == typeof(IValue<,>)
            && implemented.GetGenericArguments()[1] == typeof(AsciiString));
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = TrimmingJustification)]
    private static int? GetStaticInt32(Type type, string memberName)
    {
        return (type.GetProperty(memberName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
            ?? type.GetField(memberName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null)) as int?;
    }

    private static OpenApiSchema Text(
        string? format,
        string? example = null,
        int? minLength = null,
        string? description = null)
    {
        return new()
        {
            Type = JsonSchemaType.String,
            Format = format,
            Examples = example is null ? null : [JsonValue.Create(example)],
            MinLength = minLength,
            Description = description,
        };
    }

    private static OpenApiSchema Number(JsonSchemaType type, string? format)
    {
        return new() { Type = type, Format = format };
    }
}
