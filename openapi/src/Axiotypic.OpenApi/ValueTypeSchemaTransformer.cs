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
/// different from its type's converter. A property that names an unknown converter uses the framework's schema if the
/// framework can tell what the converter writes, and otherwise its type's schema.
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

        var isNullable = valueType != type || IsNullableReference(context.JsonPropertyInfo);

        var known = CreateSchema(context.JsonTypeInfo.Options, valueType);

        if (CreatePropertySchema(context, valueType) is { } own && !(known is not null && AreEqual(own, known)))
        {
            WriteInPlace(schema);
            Apply(schema, own, isNullable);
        }
        else if (known is not null
            && context.JsonPropertyInfo is { CustomConverter: not null }
            && schema.Type is { } written
            && (written & known.Type) == 0)
        {
            // The framework knows what some of its own converters write, such as JsonNumberEnumConverter.
            WriteInPlace(schema);
            schema.Type = isNullable ? written | JsonSchemaType.Null : written;
        }
        else if (known is not null)
        {
            // Every use of a type shares its component, so one property's stricter limits cannot go there.
            if (Limits.Narrow(known, schema) != Limits.Of(known))
            {
                WriteInPlace(schema);
            }

            Apply(schema, known, isNullable: isNullable && !IsComponent(schema));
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

    // The framework treats a property that can be set to null, but not read as null, as nullable too.
    private static bool IsNullableReference(JsonPropertyInfo? property)
    {
        return property is not null
            && !property.PropertyType.IsValueType
            && (property.IsGetNullable || (property.IsSetNullable && property.Set is not null));
    }

    private OpenApiSchema? CreatePropertySchema(OpenApiSchemaTransformerContext context, Type valueType)
    {
        if (GetPropertyConverter(context.JsonPropertyInfo, valueType) is not { } converter)
        {
            return null;
        }

        var options = context.JsonTypeInfo.Options;

        // A property can name a converter factory, but its type has the converter that the factory created. Create the
        // property's converter too, so that the two can be compared.
        if (converter is JsonConverterFactory factory)
        {
            if (schemas.CreateConverterSchema(factory.GetType(), valueType) is { } mapped)
            {
                return mapped;
            }

            converter = factory.CreateConverter(valueType, options) ?? converter;
        }

        return converter.GetType() == options.GetTypeInfo(valueType).Converter.GetType()
            ? null
            : schemas.CreateConverterSchema(converter.GetType(), valueType);
    }

    private static JsonConverter? GetPropertyConverter(JsonPropertyInfo? property, Type valueType)
    {
        if (property?.CustomConverter is not { } converter)
        {
            return null;
        }

        // The serializer wraps the converter of a nullable value in an internal type. The attribute names the original.
        return !converter.CanConvert(valueType)
            && property.AttributeProvider?.GetCustomAttributes(typeof(JsonConverterAttribute), inherit: false)
                is [JsonConverterAttribute { ConverterType: { } declaredType }, ..]
                ? Activator.CreateInstance(declaredType) as JsonConverter
                : converter;
    }

    // A type has the converter that a factory created, so find the factory where the serializer does.
    private OpenApiSchema? CreateFactorySchema(JsonTypeInfo typeInfo)
    {
        var type = typeInfo.Type;
        var declared = typeInfo.Options.Converters.FirstOrDefault(converter => converter.CanConvert(type));

        if (declared is null
            && type.GetCustomAttribute<JsonConverterAttribute>(inherit: false) is { ConverterType: { } declaredType }
            && declaredType.IsSubclassOf(typeof(JsonConverterFactory)))
        {
            declared = Activator.CreateInstance(declaredType) as JsonConverter;
        }

        // The metadata can have a converter from elsewhere, so check that this factory creates the same one.
        return declared is JsonConverterFactory factory
            && schemas.CreateConverterSchema(factory.GetType(), type) is { } schema
            && factory.CreateConverter(type, typeInfo.Options)?.GetType() == typeInfo.Converter.GetType()
                ? schema
                : null;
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
        var converterType = typeInfo.Converter.GetType();

        return CreateSchema(
            options,
            valueType,
            converterType,
            CreateFactorySchema(typeInfo) ?? schemas.CreateConverterSchema(converterType, valueType),
            isConverted: typeInfo.Kind == JsonTypeInfoKind.None);
    }

    private OpenApiSchema? CreateSchema(
        JsonSerializerOptions options,
        Type valueType,
        Type converterType,
        OpenApiSchema? converterSchema,
        bool isConverted)
    {
        var schema = converterSchema;

        // The application can give a type another converter, so use the type's own schema only if it fits what the
        // converter is known to write.
        if (schemas.CreateTypeSchema(valueType, isConverterKnown: schema is not null) is { } typeSchema
            && (schema is null || schema.Type == typeSchema.Type))
        {
            schema = typeSchema;
        }

        // A type that formats itself as text, with a converter that is not known, is probably written as a string.
        // Without a converter it is written as an object, which the framework already describes.
        if (schema is null && isConverted && IsSpanSerializable(valueType))
        {
            schema = ValueTypeSchemas.CreateText(valueType);
        }

        // A list of every value makes the pattern and length limits redundant.
        if (schema is { Enum: null } && CreateEnum(valueType, converterType, options) is { } values)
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

        schema.Type = IsNullableReference(context.JsonPropertyInfo)
            ? JsonSchemaType.Array | JsonSchemaType.Null
            : JsonSchemaType.Array;
        schema.Items = CreateItems(known, isNullable: false);

        return true;
    }

    private OpenApiSchema? CreateConvertedItemSchema(JsonTypeInfo typeInfo)
    {
        return typeInfo.Kind == JsonTypeInfoKind.None
            && FindItem(typeInfo.Converter.GetType(), typeInfo.Type) is ({ } itemType, { } converterType)
                ? CreateSchema(
                    typeInfo.Options,
                    itemType,
                    converterType,
                    schemas.CreateConverterSchema(converterType, itemType),
                    isConverted: true)
                : null;
    }

    // A collection converter that takes its items and their converter as type arguments writes the items one by one. One
    // that writes the whole collection as a single string has no such arguments. The application need not have metadata
    // for the items, because the serializer does not need it.
    private static (Type? ItemType, Type? ConverterType) FindItem(Type converterType, Type collectionType)
    {
        if (!converterType.IsGenericType || !typeof(IEnumerable).IsAssignableFrom(collectionType))
        {
            return default;
        }

        var arguments = converterType.GetGenericArguments();

        foreach (var argument in arguments)
        {
            if (GetConvertedType(argument) is { } itemType
                && itemType != collectionType
                && Array.IndexOf(arguments, itemType) >= 0)
            {
                return (itemType, argument);
            }
        }

        return default;
    }

    private static Type? GetConvertedType(Type converterType)
    {
        for (var current = converterType; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(JsonConverter<>))
            {
                return current.GetGenericArguments()[0];
            }
        }

        return null;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = ValueTypeSchemas.TrimmingJustification)]
    private static bool IsSpanSerializable(Type type)
    {
        return Array.Exists(type.GetInterfaces(), static implemented =>
            implemented.IsGenericType
            && (implemented.GetGenericTypeDefinition() == typeof(ISpanSerializable<>)
                || implemented.GetGenericTypeDefinition() == typeof(IUtf8SpanSerializable<>)));
    }

    // Serializes each value with the application's options, so that the list is exactly what the API writes. The options
    // can have no converter for the items of a collection, or another one than the collection uses.
    [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = ValueTypeSchemas.TrimmingJustification)]
    [UnconditionalSuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = ValueTypeSchemas.TrimmingJustification)]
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

    private static OpenApiSchema CreateItems(OpenApiSchema known, bool isNullable)
    {
        var items = new OpenApiSchema();
        Apply(items, known, isNullable);
        return items;
    }

    // Keywords from data annotations and documentation comments still apply if the value has the type they were written
    // for. They do not if, for example, a date-time string is now a number of seconds.
    private static bool CanKeepKeywords(OpenApiSchema schema, OpenApiSchema known)
    {
        return known.Type != JsonSchemaType.Object
            && (schema.Type is not { } previous || (previous & ~JsonSchemaType.Null) == known.Type);
    }

    private static void Apply(OpenApiSchema schema, OpenApiSchema known, bool isNullable)
    {
        var keep = CanKeepKeywords(schema, known);
        var limits = Limits.Narrow(known, schema);

        schema.Type = isNullable ? known.Type | JsonSchemaType.Null : known.Type;
        schema.Format = known.Format;
        schema.Examples = known.Examples ?? (keep ? schema.Examples : null);
        schema.Enum = known.Enum ?? (keep ? schema.Enum : null);
        schema.Pattern = limits.Pattern;
        schema.MinLength = limits.MinLength;
        schema.MaxLength = limits.MaxLength;
        schema.Minimum = limits.Minimum;
        schema.Maximum = limits.Maximum;
        schema.ExclusiveMinimum = limits.ExclusiveMinimum;
        schema.ExclusiveMaximum = limits.ExclusiveMaximum;
        schema.MultipleOf = limits.MultipleOf;

        // A list of values applies to null too, whatever the type says.
        if (isNullable && schema.Enum is { } values && !values.Any(static value => value.IsJsonNullSentinel()))
        {
            schema.Enum = [.. values, JsonNullSentinel.JsonNull];
        }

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

    private readonly record struct Limits(
        string? Pattern,
        int? MinLength,
        int? MaxLength,
        string? Minimum,
        string? Maximum,
        string? ExclusiveMinimum,
        string? ExclusiveMaximum,
        decimal? MultipleOf)
    {
        public static Limits Of(OpenApiSchema schema)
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

        /// <summary>
        /// Gets the limits of a known schema with any stricter ones that an annotation has set.
        /// </summary>
        public static Limits Narrow(OpenApiSchema known, OpenApiSchema annotated)
        {
            var limits = Of(known);

            if (!CanKeepKeywords(annotated, known))
            {
                return limits;
            }

            if ((known.Type & JsonSchemaType.String) != 0)
            {
                limits = limits with
                {
                    Pattern = known.Pattern ?? annotated.Pattern,
                    MinLength = Highest(known.MinLength, annotated.MinLength),
                    MaxLength = Lowest(known.MaxLength, annotated.MaxLength),
                };
            }

            if ((known.Type & (JsonSchemaType.Integer | JsonSchemaType.Number)) != 0)
            {
                limits = limits with
                {
                    Minimum = Highest(known.Minimum, annotated.Minimum),
                    Maximum = Lowest(known.Maximum, annotated.Maximum),
                    ExclusiveMinimum = Highest(known.ExclusiveMinimum, annotated.ExclusiveMinimum),
                    ExclusiveMaximum = Lowest(known.ExclusiveMaximum, annotated.ExclusiveMaximum),
                    MultipleOf = known.MultipleOf ?? annotated.MultipleOf,
                };
            }

            return limits;
        }

        private static int? Highest(int? first, int? second)
        {
            return first > second ? first : second ?? first;
        }

        private static int? Lowest(int? first, int? second)
        {
            return first < second ? first : second ?? first;
        }

        private static string? Highest(string? first, string? second)
        {
            return Compare(first, second) < 0 ? second : first ?? second;
        }

        private static string? Lowest(string? first, string? second)
        {
            return Compare(first, second) > 0 ? second : first ?? second;
        }

        private static int Compare(string? first, string? second)
        {
            return decimal.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out var firstNumber)
                && decimal.TryParse(second, NumberStyles.Float, CultureInfo.InvariantCulture, out var secondNumber)
                    ? firstNumber.CompareTo(secondNumber)
                    : 0;
        }
    }
}
