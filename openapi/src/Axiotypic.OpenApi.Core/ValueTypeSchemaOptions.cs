// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi;

/// <summary>
/// The schemas that the registered OpenAPI adapters publish for types and JSON converters.
/// </summary>
/// <remarks>
/// Finish configuration before generating documents. A factory can run repeatedly or concurrently. Each call must
/// return a new schema with a <see cref="OpenApiSchema.Type"/>. A missing schema or type causes an
/// <see cref="InvalidOperationException"/> during generation. Exceptions from the factory propagate to the caller.
/// The transformer copies the format, pattern, examples, enum, length and numeric limits, items, properties and
/// required properties. It appends the description to any description of the type or property.
/// </remarks>
public sealed class ValueTypeSchemaOptions
{
    // Each document needs one transformer, even when several families share a converter. The registration
    // lives only as long as the application's OpenApiOptions.
    private static readonly ConditionalWeakTable<OpenApiOptions, ValueTypeSchemaOptions> s_documents = new();

    private readonly Dictionary<Type, Mapping> _types = [];
    private readonly Dictionary<Type, Mapping> _converters = [];
    private readonly Dictionary<Type, Mapping> _fallbackConverters = [];

    private ValueTypeSchemaOptions()
    {
    }

    internal bool HasFactoryMappings { get; private set; }

    internal Func<Type, OpenApiSchema?>? CreateFallbackSchema { get; set; }

    internal Func<Type, Type, JsonSerializerOptions, List<JsonNode>?>? CreateEnum { get; set; }

    internal static ValueTypeSchemaOptions GetOrCreate(OpenApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return s_documents.GetValue(options, static document =>
        {
            var schemas = new ValueTypeSchemaOptions();
            var transformer = new ValueTypeSchemaTransformer(schemas);
            document.AddSchemaTransformer(transformer);

            // A collection with its own converter needs its items in place, even if a caller chose the component IDs.
            if (document.CreateSchemaReferenceId is { } createSchemaReferenceId)
            {
                document.CreateSchemaReferenceId = typeInfo =>
                    transformer.IsConvertedCollection(typeInfo) ? null : createSchemaReferenceId(typeInfo);
            }

            return schemas;
        });
    }

    // A later registration can add defaults, but must preserve the application's explicit mappings.
    internal void AddType<T>(Func<OpenApiSchema> createSchema)
    {
        _ = _types.TryAdd(typeof(T), new(_ => createSchema(), IsExplicit: false));
    }

    internal void AddConverter(Type converterType, Func<Type, OpenApiSchema> createSchema)
    {
        AddConverter(converterType, createSchema, constrain: null);
    }

    internal void AddConverter(
        Type converterType,
        Func<Type, OpenApiSchema> createSchema,
        Action<JsonPropertyInfo, OpenApiSchema>? constrain)
    {
        _ = _converters.TryAdd(converterType, new(createSchema, IsExplicit: false, constrain));
    }

    // Describes a converter but not those derived from it, which can write something else. They use the mapping of the
    // next base class. An application's own mapping of the converter does apply to derived ones.
    internal void AddExactConverter(Type converterType, Func<Type, OpenApiSchema> createSchema)
    {
        _ = _converters.TryAdd(converterType, new(createSchema, IsExplicit: false, IsExact: true));
    }

    // A family can describe a particular use of another family's converter when that adapter is absent.
    // An explicit mapping of the generic converter or its base class still takes precedence.
    internal void AddConverterFallback<TConverter>(Func<OpenApiSchema> createSchema)
        where TConverter : JsonConverter
    {
        _ = _fallbackConverters.TryAdd(typeof(TConverter), new(_ => createSchema(), IsExplicit: false));
    }

    /// <summary>
    /// Replaces the default schema for a type.
    /// </summary>
    /// <remarks>
    /// Register the underlying type once for both nullable and non-nullable properties and collection items.
    /// This mapping takes precedence over a mapping for the type's converter if their JSON types agree.
    /// A property that specifies a different converter can have its own schema.
    /// </remarks>
    /// <typeparam name="T">The type, which is not a <see cref="Nullable{T}"/>.</typeparam>
    /// <param name="createSchema">Creates the schema. Each call must return a new instance.</param>
    /// <returns>These options.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="createSchema"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is a nullable value type.</exception>
    public ValueTypeSchemaOptions MapType<T>(Func<OpenApiSchema> createSchema)
    {
        ArgumentNullException.ThrowIfNull(createSchema);

        var type = typeof(T);
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            var call = underlying.IsGenericType
                ? $"MapType<T>(createSchema) with '{underlying}' as T"
                : $"MapType<{underlying.Name}>(createSchema)";
            throw new ArgumentException($"MapType does not accept nullable value types. Use {call}.");
        }

        _types[type] = new(_ => createSchema(), IsExplicit: true);
        return this;
    }

    /// <summary>
    /// Describes the JSON a converter writes. This does not register the converter with the serializer.
    /// </summary>
    /// <param name="converterType">
    /// The converter's type. It can be an open generic type, such as <c>typeof(MyConverter&lt;&gt;)</c>, or a
    /// <see cref="JsonConverterFactory"/>, whose schema is used instead of one for the converter that it creates.
    /// Derived converters use the same schema unless they have their own.
    /// </param>
    /// <param name="createSchema">Creates the schema. Each call must return a new instance.</param>
    /// <returns>These options.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="converterType"/> or <paramref name="createSchema"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="converterType"/> is not a <see cref="JsonConverter"/>.</exception>
    public ValueTypeSchemaOptions MapConverter(Type converterType, Func<OpenApiSchema> createSchema)
    {
        ArgumentNullException.ThrowIfNull(converterType);
        ArgumentNullException.ThrowIfNull(createSchema);

        if (!converterType.IsSubclassOf(typeof(JsonConverter)))
        {
            throw new ArgumentException($"'{converterType}' is not a JSON converter.", nameof(converterType));
        }

        _converters[converterType] = new(_ => createSchema(), IsExplicit: true);
        HasFactoryMappings |= typeof(JsonConverterFactory).IsAssignableFrom(converterType);
        return this;
    }

    internal bool HasTypeMapping(Type type)
    {
        return _types.TryGetValue(type, out var mapping) && mapping.IsExplicit;
    }

    internal (OpenApiSchema? Schema, bool IsExplicit) CreateSchema(Type type, Mapping? converter)
    {
        var schema = converter?.Create(type);

        // Adapter defaults describe the original converter. Only an explicit type mapping can override
        // an application converter, and even then it must match the JSON type the converter writes.
        if (_types.TryGetValue(type, out var mapping) && (mapping.IsExplicit || converter is { IsExplicit: false }))
        {
            var typed = mapping.Create(type);
            if (schema is null || schema.Type == typed.Type)
            {
                return (typed, mapping.IsExplicit);
            }
        }

        return (schema, converter is { IsExplicit: true });
    }

    internal Mapping? FindConverter(Type converterType)
    {
        for (var current = converterType; current is not null; current = current.BaseType)
        {
            if ((_converters.TryGetValue(current, out var mapping)
                    || (current.IsGenericType && _converters.TryGetValue(current.GetGenericTypeDefinition(), out mapping)))
                && (!mapping.IsExact || current == converterType))
            {
                return mapping;
            }
        }

        return _fallbackConverters.TryGetValue(converterType, out var fallback) ? fallback : null;
    }

    internal sealed record Mapping(
        Func<Type, OpenApiSchema> Factory,
        bool IsExplicit,
        Action<JsonPropertyInfo, OpenApiSchema>? Constrain = null,
        bool IsExact = false)
    {
        internal OpenApiSchema Create(Type type)
        {
            return Factory(type) is { Type: not null } schema
                ? schema
                : throw new InvalidOperationException($"The schema mapped for '{type}' has no type.");
        }
    }
}
