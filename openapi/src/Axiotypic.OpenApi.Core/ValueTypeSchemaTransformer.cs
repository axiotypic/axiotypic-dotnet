// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Mapping = Axiotypic.OpenApi.ValueTypeSchemaOptions.Mapping;

namespace Axiotypic.OpenApi;

/// <summary>
/// Describes the JSON written by mapped converters. Keep shared schemas non-nullable and let the
/// framework express a nullable reference as a choice between null and the component.
/// </summary>
/// <remarks>
/// A property with a different converter or stricter limits can need its own schema. If the converter
/// has no mapping, preserve the framework's schema for that property.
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

        var typeInfo = context.JsonTypeInfo;
        var underlying = Nullable.GetUnderlyingType(typeInfo.Type);
        var valueType = underlying ?? typeInfo.Type;
        var isNullable = underlying is not null || IsNullableReference(context.JsonPropertyInfo);

        // A converter for Nullable<T> can write a different JSON type from the one for T.
        var (effective, mapping) = ResolveConverter(typeInfo, underlying);
        if (effective.Type != valueType)
        {
            WriteInPlace(schema);
        }

        var converterType = effective.Converter.GetType();
        var known = CreateSchema(effective.Options, effective.Type, converterType, mapping,
            isConverted: effective.Kind == JsonTypeInfoKind.None);
        var propertyConverter = FindPropertyConverter(context, valueType, converterType);
        var own = propertyConverter is null ? null : schemas.FindConverter(propertyConverter)?.Create(valueType);

        if (own is not null && (known is null || !AreEqual(own, known)))
        {
            WriteInPlace(schema);
            Apply(schema, own, isNullable);
        }
        else if (known is not null && propertyConverter is not null && own is null)
        {
            // Keep what the framework knows, including enum names. The type's mapping can be wrong
            // even when both converters write strings.
            WriteInPlace(schema);
            SetNullable(schema, isNullable);
        }
        else if (known is not null)
        {
            if (Limits.Narrow(known, schema) != Limits.Of(known))
            {
                WriteInPlace(schema);
            }

            Apply(schema, known, isNullable && !IsComponent(schema));
        }
        else if (!TryApplyConvertedCollection(schema, context))
        {
            AddMissingElement(schema, typeInfo);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Returns whether the type is a collection whose own converter writes an array of known values.
    /// </summary>
    public bool IsConvertedCollection(JsonTypeInfo typeInfo)
    {
        return FindItem(typeInfo) is ({ } item, { } converter)
            && (schemas.FindConverter(converter) is not null || schemas.HasTypeMapping(item) || CreateFallback(item, converter) is not null);
    }

    // The framework treats a property that can be set to null, but not read as null, as nullable too.
    private static bool IsNullableReference(JsonPropertyInfo? property)
    {
        return property is not null
            && !property.PropertyType.IsValueType
            && (property.IsGetNullable || (property.IsSetNullable && property.Set is not null));
    }

    private Type? FindPropertyConverter(OpenApiSchemaTransformerContext context, Type valueType, Type defaultConverter)
    {
        if (GetPropertyConverter(context.JsonPropertyInfo, valueType) is not { } converter)
        {
            return null;
        }

        // A factory mapping takes precedence over the converter it creates.
        if (converter is JsonConverterFactory factory)
        {
            if (schemas.HasFactoryMappings && schemas.FindConverter(factory.GetType()) is not null)
            {
                return factory.GetType();
            }

            var type = context.JsonTypeInfo.Type;
            converter = factory.CreateConverter(factory.CanConvert(type) ? type : valueType, context.JsonTypeInfo.Options) ?? converter;
        }

        return converter.GetType() == defaultConverter ? null : converter.GetType();
    }

    private static JsonConverter? GetPropertyConverter(JsonPropertyInfo? property, Type valueType)
    {
        if (property?.CustomConverter is not { } converter)
        {
            return null;
        }

        // The serializer wraps the converter of a nullable value in an internal type. The attribute names the original.
        return property.PropertyType != valueType && converter is not JsonConverterFactory && !converter.CanConvert(valueType)
            && property.AttributeProvider?.GetCustomAttributes(typeof(JsonConverterAttribute), inherit: false)
                is [JsonConverterAttribute { ConverterType: { } declaredType }, ..]
            && declaredType != converter.GetType()
                ? Activator.CreateInstance(declaredType) as JsonConverter
                : converter;
    }

    private (JsonTypeInfo TypeInfo, Mapping? Mapping) ResolveConverter(JsonTypeInfo typeInfo, Type? underlying)
    {
        var mapping = FindConverter(typeInfo);
        if (mapping is not null || underlying is null || FindConfiguredConverter(typeInfo) is not null)
        {
            return (typeInfo, mapping);
        }

        var value = typeInfo.Options.GetTypeInfo(underlying);
        return (value, FindConverter(value));
    }

    private Mapping? FindConverter(JsonTypeInfo typeInfo)
    {
        if (schemas.HasFactoryMappings && FindFactory(typeInfo) is { } factory)
        {
            return factory;
        }

        return schemas.FindConverter(typeInfo.Converter.GetType());
    }

    private static JsonConverter? FindConfiguredConverter(JsonTypeInfo typeInfo)
    {
        foreach (var converter in typeInfo.Options.Converters)
        {
            if (converter.CanConvert(typeInfo.Type))
            {
                return converter;
            }
        }

        return null;
    }

    // The metadata contains the converter a factory created. Look up the factory in serializer order.
    private Mapping? FindFactory(JsonTypeInfo typeInfo)
    {
        var type = typeInfo.Type;
        var declared = FindConfiguredConverter(typeInfo);

        if (declared is null
            && type.GetCustomAttribute<JsonConverterAttribute>(inherit: false) is { ConverterType: { } declaredType }
            && declaredType.IsSubclassOf(typeof(JsonConverterFactory))
            && schemas.FindConverter(declaredType) is not null)
        {
            declared = Activator.CreateInstance(declaredType) as JsonConverter;
        }

        // The metadata can have a converter from elsewhere, so check that this factory creates the same one.
        return declared is JsonConverterFactory factory
            && schemas.FindConverter(factory.GetType()) is { } schema
            && factory.CreateConverter(type, typeInfo.Options)?.GetType() == typeInfo.Converter.GetType()
                ? schema
                : null;
    }

    private static bool AreEqual(OpenApiSchema first, OpenApiSchema second)
    {
        return first.Type == second.Type && first.Format == second.Format && Write(first) == Write(second);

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

    private OpenApiSchema? CreateSchema(
        JsonSerializerOptions options,
        Type valueType,
        Type converterType,
        Mapping? converter,
        bool isConverted)
    {
        var schema = schemas.CreateSchema(valueType, converter);

        if (schema is null && isConverted)
        {
            schema = CreateFallback(valueType, converterType);
        }

        // A list of every value makes the pattern and length limits redundant.
        if (schema is { Enum: null } && schemas.CreateEnum?.Invoke(valueType, converterType, options) is { } values)
        {
            schema.Enum = values;
            schema.Pattern = null;
            schema.MinLength = null;
            schema.MaxLength = null;
        }

        return schema;
    }

    private OpenApiSchema? CreateFallback(Type type, Type converterType)
    {
        // Formatting a value as text says nothing about an application's replacement converter.
        return schemas.CreateFallbackSchema?.Invoke(type) is { } fallback
            && type.GetCustomAttribute<JsonConverterAttribute>(inherit: false)?.ConverterType == converterType
                ? fallback
                : null;
    }

    private bool HasMapping(JsonTypeInfo info)
    {
        var (effective, mapping) = ResolveConverter(info, Nullable.GetUnderlyingType(info.Type));
        return mapping is not null || schemas.HasTypeMapping(effective.Type)
            || (effective.Kind == JsonTypeInfoKind.None && CreateFallback(effective.Type, effective.Converter.GetType()) is not null)
            || IsConvertedCollection(effective);
    }

    // ASP.NET Core omits an unconstrained child, then visits each child after its parent. Give it a place
    // to apply the mapping once. A converted collection with no element metadata needs its items up front.
    private void AddMissingElement(OpenApiSchema schema, JsonTypeInfo typeInfo)
    {
        if (typeInfo.ElementType is not { } elementType || schema.Type is not { } type)
        {
            return;
        }

        var array = type.HasFlag(JsonSchemaType.Array) && schema.Items is null;
        var dictionary = typeInfo.Kind == JsonTypeInfoKind.Dictionary && type.HasFlag(JsonSchemaType.Object)
            && schema.AdditionalPropertiesAllowed && schema.AdditionalProperties is null;
        if ((!array && !dictionary) || !HasMapping(typeInfo.Options.GetTypeInfo(elementType)))
        {
            return;
        }

        if (array)
        {
            schema.Items = new OpenApiSchema();
        }
        else
        {
            schema.AdditionalProperties = new OpenApiSchema();
        }
    }

    // A collection with a converter of its own has no type, because the framework cannot see through the converter.
    private bool TryApplyConvertedCollection(OpenApiSchema schema, OpenApiSchemaTransformerContext context)
    {
        var typeInfo = context.JsonTypeInfo;
        if (schema.Type is not null || FindItem(typeInfo) is not ({ } item, { } converter)
            || CreateSchema(typeInfo.Options, item, converter, schemas.FindConverter(converter), isConverted: true) is not { } known)
        {
            return false;
        }

        schema.Type = IsNullableReference(context.JsonPropertyInfo)
            ? JsonSchemaType.Array | JsonSchemaType.Null
            : JsonSchemaType.Array;
        var items = new OpenApiSchema();
        Apply(items, known, isNullable: Nullable.GetUnderlyingType(item) is not null);
        schema.Items = items;

        return true;
    }

    // A collection converter that takes its items and their converter as type arguments writes the items one by one. One
    // that writes the whole collection as a single string has no such arguments. The application need not have metadata
    // for the items, because the serializer does not need it.
    private static (Type? ItemType, Type? ConverterType) FindItem(JsonTypeInfo typeInfo)
    {
        var converterType = typeInfo.Converter.GetType();
        if (typeInfo.Kind != JsonTypeInfoKind.None || !converterType.IsGenericType || !typeof(IEnumerable).IsAssignableFrom(typeInfo.Type))
        {
            return default;
        }

        var arguments = converterType.GetGenericArguments();

        foreach (var argument in arguments)
        {
            if (GetConvertedType(argument) is { } itemType
                && itemType != typeInfo.Type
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

        schema.Type = known.Type;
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

        SetNullable(schema, isNullable);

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

    private static void SetNullable(OpenApiSchema schema, bool isNullable)
    {
        if (!isNullable)
        {
            return;
        }

        schema.Type |= JsonSchemaType.Null;

        // A list of values applies to null too, whatever the type says.
        if (schema.Enum is { } values && !values.Any(static value => value.IsJsonNullSentinel()))
        {
            schema.Enum = [.. values, JsonNullSentinel.JsonNull];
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
