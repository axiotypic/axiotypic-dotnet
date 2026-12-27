// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi;

/// <summary>
/// The schemas that the registered OpenAPI adapters publish for types and JSON converters.
/// </summary>
/// <remarks>
/// A mapped schema needs a <see cref="OpenApiSchema.Type"/>. It can also set the format, pattern, examples, enum, length
/// and numeric bounds, items, properties and required properties. Its description is added after the description that
/// the type or property already has. Other keywords are not used.
/// </remarks>
public sealed class ValueTypeSchemaOptions
{
    // Each document needs one transformer, even when several families share a converter. The registration
    // lives only as long as the application's OpenApiOptions.
    private static readonly ConditionalWeakTable<OpenApiOptions, ValueTypeSchemaOptions> s_documents = new();

    private readonly Dictionary<Type, Func<OpenApiSchema>> _types = [];
    private readonly Dictionary<Type, Func<Type, OpenApiSchema>> _converters = [];
    private readonly Dictionary<Type, Func<OpenApiSchema>> _fallbackConverters = [];
    private readonly HashSet<Type> _mappedTypes = [];

    private ValueTypeSchemaOptions()
    {
    }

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
        _ = _types.TryAdd(typeof(T), createSchema);
    }

    internal void AddConverter(Type converterType, Func<Type, OpenApiSchema> createSchema)
    {
        _ = _converters.TryAdd(converterType, createSchema);
    }

    // A family can describe a particular use of another family's converter when that adapter is absent.
    // An explicit mapping of the generic converter or its base class still takes precedence.
    internal void AddConverterFallback<TConverter>(Func<OpenApiSchema> createSchema)
        where TConverter : JsonConverter
    {
        _ = _fallbackConverters.TryAdd(typeof(TConverter), createSchema);
    }

    /// <summary>
    /// Sets the schema of a type, in place of any that this package has for it.
    /// </summary>
    /// <remarks>
    /// Register the underlying type once for both nullable and non-nullable properties and collection items.
    /// The schema is not used where the type is written by a known converter whose schema has another
    /// <see cref="OpenApiSchema.Type"/>.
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

        _types[type] = createSchema;
        _ = _mappedTypes.Add(type);
        return this;
    }

    /// <summary>
    /// Sets the schema of the values that a JSON converter writes, wherever a type or property names that converter.
    /// </summary>
    /// <param name="converterType">
    /// The converter's type. It can be an open generic type, such as <c>typeof(MyConverter&lt;&gt;)</c>, or a
    /// <see cref="JsonConverterFactory"/>, whose schema is used instead of one for the converter that it creates.
    /// Derived converters use the same schema unless they have their own.
    /// </param>
    /// <param name="createSchema">Creates the schema. Each call must return a new instance.</param>
    /// <returns>These options.</returns>
    /// <exception cref="ArgumentException"><paramref name="converterType"/> is not a <see cref="JsonConverter"/>.</exception>
    public ValueTypeSchemaOptions MapConverter(Type converterType, Func<OpenApiSchema> createSchema)
    {
        ArgumentNullException.ThrowIfNull(converterType);
        ArgumentNullException.ThrowIfNull(createSchema);

        if (!converterType.IsSubclassOf(typeof(JsonConverter)))
        {
            throw new ArgumentException($"'{converterType}' is not a JSON converter.", nameof(converterType));
        }

        _converters[converterType] = _ => createSchema();
        return this;
    }

    /// <summary>
    /// Creates the schema of a type. This package's own schemas describe what a known converter writes, so they do not
    /// apply when the application has replaced it with one that is not known.
    /// </summary>
    internal OpenApiSchema? CreateTypeSchema(Type type, bool isConverterKnown)
    {
        return (isConverterKnown || _mappedTypes.Contains(type)) && _types.TryGetValue(type, out var createSchema)
            ? Validate(createSchema(), type)
            : null;
    }

    internal OpenApiSchema? CreateConverterSchema(Type converterType, Type valueType)
    {
        for (var current = converterType; current is not null; current = current.BaseType)
        {
            if (_converters.TryGetValue(current, out var createSchema)
                || (current.IsGenericType && _converters.TryGetValue(current.GetGenericTypeDefinition(), out createSchema)))
            {
                return Validate(createSchema(valueType), current);
            }
        }

        return _fallbackConverters.TryGetValue(converterType, out var fallback) ? fallback() : null;
    }

    private static OpenApiSchema Validate(OpenApiSchema schema, Type mapped)
    {
        return schema is { Type: not null }
            ? schema
            : throw new InvalidOperationException($"The schema mapped for '{mapped}' has no type.");
    }
}
