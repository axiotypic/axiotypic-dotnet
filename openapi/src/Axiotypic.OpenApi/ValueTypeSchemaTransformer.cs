// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Axiotypic.Values;
using Axiotypic.Values.Primitives;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi;

/// <summary>
/// Replaces the schema of a value that has a JSON converter with one that describes what the converter writes. The
/// framework cannot see through a converter, so on its own it publishes a schema with no type.
/// </summary>
/// <remarks>
/// <para>
/// A property that names a known converter has a schema of its own, written in place, if that converter writes something
/// different from its type's converter. A property that names an unknown converter uses its type's schema.
/// </para>
/// <para>
/// A nullable value is marked nullable only where its schema is written in place. A component is shared by all its
/// uses, so it stays non-nullable, and the framework writes a nullable use as a choice of null or the component.
/// </para>
/// </remarks>
internal sealed class ValueTypeSchemaTransformer(ValueTypeSchemaOptions schemas) : IOpenApiSchemaTransformer
{
    // The framework's metadata for a schema that it will replace with a reference to a component: the component's ID,
    // the property's description, and whether to write a choice of null or the reference. The code that the framework
    // generates for XML comments reads the same ID.
    private const string ComponentIdKey = "x-schema-id";
    private const string ReferenceDescriptionKey = "x-ref-description";
    private const string NullableReferenceKey = "x-is-nullable-property";

    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        var type = context.JsonTypeInfo.Type;
        var valueType = Nullable.GetUnderlyingType(type) ?? type;

        var known = CreateSchema(context.JsonTypeInfo.Options, valueType);

        if (CreatePropertySchema(context, valueType) is { } own && !(known is not null && AreEqual(own, known)))
        {
            WriteInPlace(schema);
            Apply(schema, own, isNullable: valueType != type);
        }
        else if (known is not null)
        {
            Apply(schema, known, isNullable: valueType != type && !IsComponent(schema));
        }
        else if (!TryApplyConvertedCollection(schema, context))
        {
            AddMissingItems(schema, context);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Returns whether the type is a collection whose own converter writes an array of known values.
    /// </summary>
    public bool IsConvertedCollection(JsonTypeInfo typeInfo)
    {
        return CreateConvertedItemSchema(typeInfo) is not null;
    }

    private OpenApiSchema? CreatePropertySchema(OpenApiSchemaTransformerContext context, Type valueType)
    {
        if (GetPropertyConverterType(context.JsonPropertyInfo, valueType) is not { } converterType)
        {
            return null;
        }

        var options = context.JsonTypeInfo.Options;

        // A property can name a converter factory, but its type has the converter that the factory created. Create the
        // property's converter too, so that the two can be compared.
        if (typeof(JsonConverterFactory).IsAssignableFrom(converterType)
            && Activator.CreateInstance(converterType) is JsonConverterFactory factory
            && factory.CreateConverter(valueType, options) is { } created)
        {
            converterType = created.GetType();
        }

        return converterType == options.GetTypeInfo(valueType).Converter.GetType()
            ? null
            : schemas.CreateConverterSchema(converterType, valueType);
    }

    [return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    [UnconditionalSuppressMessage("Trimming", "IL2073:UnrecognizedReflectionPattern", Justification = ValueTypeSchemas.TrimmingJustification)]
    private static Type? GetPropertyConverterType(JsonPropertyInfo? property, Type valueType)
    {
        if (property?.CustomConverter is not { } converter)
        {
            return null;
        }

        // The serializer wraps the converter of a nullable value in an internal type. The attribute names the original.
        return !converter.CanConvert(valueType)
            && property.AttributeProvider?.GetCustomAttributes(typeof(JsonConverterAttribute), inherit: false)
                is [JsonConverterAttribute { ConverterType: { } declaredType }, ..]
                ? declaredType
                : converter.GetType();
    }

    private static bool AreEqual(OpenApiSchema first, OpenApiSchema second)
    {
        return Write(first) == Write(second);

        static string Write(OpenApiSchema schema)
        {
            using var writer = new StringWriter(CultureInfo.InvariantCulture);
            schema.SerializeAsV31(new OpenApiJsonWriter(writer));
            return writer.ToString();
        }
    }

    private static bool IsComponent(OpenApiSchema schema)
    {
        return schema.Metadata is { } metadata
            && metadata.TryGetValue(ComponentIdKey, out var id)
            && id is string { Length: > 0 };
    }

    private static void WriteInPlace(OpenApiSchema schema)
    {
        if (!IsComponent(schema) || schema.Metadata is not { } metadata)
        {
            return;
        }

        _ = metadata.Remove(ComponentIdKey);
        _ = metadata.Remove(NullableReferenceKey);

        if (metadata.Remove(ReferenceDescriptionKey, out var description))
        {
            schema.Description = description as string;
        }
    }

    private OpenApiSchema? CreateSchema(JsonSerializerOptions options, Type valueType)
    {
        var typeInfo = options.GetTypeInfo(valueType);
        var schema = schemas.CreateConverterSchema(typeInfo.Converter.GetType(), valueType);

        // The application can give a type another converter, so use the type's own schema only if it fits what the
        // converter is known to write.
        if (schemas.CreateTypeSchema(valueType) is { } typeSchema
            && (schema is null || schema.Type == typeSchema.Type))
        {
            schema = typeSchema;
        }

        // A type that formats itself as text, with a converter that is not known, is probably written as a string.
        // Without a converter it is written as an object, which the framework already describes.
        if (schema is null && typeInfo.Kind == JsonTypeInfoKind.None && IsSpanSerializable(valueType))
        {
            schema = ValueTypeSchemas.CreateText(valueType);
        }

        // A list of every value makes the pattern and length limits redundant.
        if (schema is { Enum: null } && CreateEnum(valueType, options) is { } values)
        {
            schema.Enum = values;
            schema.Pattern = null;
            schema.MinLength = null;
            schema.MaxLength = null;
        }

        return schema;
    }

    // The framework writes an array of converted values without saying what the items are.
    private void AddMissingItems(OpenApiSchema schema, OpenApiSchemaTransformerContext context)
    {
        if (schema.Items is not null
            || schema.Type is not { } type
            || !type.HasFlag(JsonSchemaType.Array)
            || context.JsonTypeInfo.ElementType is not { } elementType)
        {
            return;
        }

        var valueType = Nullable.GetUnderlyingType(elementType) ?? elementType;

        if (CreateSchema(context.JsonTypeInfo.Options, valueType) is { } known)
        {
            schema.Items = CreateItems(known, isNullable: valueType != elementType);
        }
    }

    // A collection with a converter of its own has no type, because the framework cannot see through the converter.
    private bool TryApplyConvertedCollection(OpenApiSchema schema, OpenApiSchemaTransformerContext context)
    {
        if (schema.Type is not null || CreateConvertedItemSchema(context.JsonTypeInfo) is not { } known)
        {
            return false;
        }

        schema.Type = context.JsonPropertyInfo is { IsGetNullable: true }
            ? JsonSchemaType.Array | JsonSchemaType.Null
            : JsonSchemaType.Array;
        schema.Items = CreateItems(known, isNullable: false);

        return true;
    }

    private OpenApiSchema? CreateConvertedItemSchema(JsonTypeInfo typeInfo)
    {
        return typeInfo.Kind == JsonTypeInfoKind.None
            && GetItemType(typeInfo.Converter.GetType(), typeInfo.Type, typeInfo.Options) is { } itemType
                ? CreateSchema(typeInfo.Options, itemType)
                : null;
    }

    // A collection converter that takes its items' own converter as a type argument writes the items one by one. One
    // that writes the whole collection as a single string has no such argument.
    private static Type? GetItemType(Type converterType, Type collectionType, JsonSerializerOptions options)
    {
        if (!converterType.IsGenericType || !typeof(IEnumerable).IsAssignableFrom(collectionType))
        {
            return null;
        }

        var arguments = converterType.GetGenericArguments();

        return Array.Find(arguments, argument =>
            argument != collectionType
            && !typeof(JsonConverter).IsAssignableFrom(argument)
            && Array.IndexOf(arguments, options.GetTypeInfo(argument).Converter.GetType()) >= 0);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = ValueTypeSchemas.TrimmingJustification)]
    private static bool IsSpanSerializable(Type type)
    {
        return Array.Exists(type.GetInterfaces(), static implemented =>
            implemented.IsGenericType
            && (implemented.GetGenericTypeDefinition() == typeof(ISpanSerializable<>)
                || implemented.GetGenericTypeDefinition() == typeof(IUtf8SpanSerializable<>)));
    }

    // Serializes each value with the application's options, so that the list is exactly what the API writes.
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = ValueTypeSchemas.TrimmingJustification)]
    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = ValueTypeSchemas.TrimmingJustification)]
    [UnconditionalSuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "The application serializes the type with the same options.")]
    private static List<JsonNode>? CreateEnum(Type type, JsonSerializerOptions options)
    {
        if (!Array.Exists(type.GetInterfaces(), static implemented =>
                implemented.IsGenericType && implemented.GetGenericTypeDefinition() == typeof(IEnumeratedValue<>))
            || type.GetProperty(nameof(IEnumeratedValue<>.All), BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
                is not IEnumerable values)
        {
            return null;
        }

        return [.. values.Cast<object>().Select(value => JsonSerializer.SerializeToNode(value, type, options)).OfType<JsonNode>()];
    }

    private static OpenApiSchema CreateItems(OpenApiSchema known, bool isNullable)
    {
        var items = new OpenApiSchema();
        Apply(items, known, isNullable);
        return items;
    }

    private static void Apply(OpenApiSchema schema, OpenApiSchema known, bool isNullable)
    {
        // Keywords from data annotations and documentation comments still apply if the value has the type they were
        // written for. They do not if, for example, a date-time string is now a number of seconds.
        var keep = known.Type != JsonSchemaType.Object
            && (schema.Type is not { } previous || (previous & ~JsonSchemaType.Null) == known.Type);
        var keepText = keep && (known.Type & JsonSchemaType.String) != 0;
        var keepNumber = keep && (known.Type & (JsonSchemaType.Integer | JsonSchemaType.Number)) != 0;

        schema.Type = isNullable ? known.Type | JsonSchemaType.Null : known.Type;
        schema.Format = known.Format;
        schema.Examples = known.Examples ?? (keep ? schema.Examples : null);
        schema.Enum = known.Enum ?? (keep ? schema.Enum : null);
        schema.Pattern = known.Pattern ?? (keepText ? schema.Pattern : null);
        schema.MinLength = known.MinLength ?? (keepText ? schema.MinLength : null);
        schema.MaxLength = known.MaxLength ?? (keepText ? schema.MaxLength : null);
        schema.Minimum = known.Minimum ?? (keepNumber ? schema.Minimum : null);
        schema.Maximum = known.Maximum ?? (keepNumber ? schema.Maximum : null);
        schema.ExclusiveMinimum = known.ExclusiveMinimum ?? (keepNumber ? schema.ExclusiveMinimum : null);
        schema.ExclusiveMaximum = known.ExclusiveMaximum ?? (keepNumber ? schema.ExclusiveMaximum : null);
        schema.MultipleOf = known.MultipleOf ?? (keepNumber ? schema.MultipleOf : null);

        // What is left describes the members of the .NET type.
        schema.Items = known.Items;
        schema.Properties = known.Properties;
        schema.Required = known.Required;
        schema.AllOf = null;
        schema.OneOf = null;
        schema.AnyOf = null;

        if (known.Description is { Length: > 0 } description)
        {
            // A description of several lines can end in a list or code block, which text on the same line would join.
            schema.Description = schema.Description switch
            {
                { Length: > 0 } existing when existing.Contains('\n', StringComparison.Ordinal) => $"{existing}\n\n{description}",
                { Length: > 0 } existing => $"{existing} {description}",
                _ => description,
            };
        }
    }
}
