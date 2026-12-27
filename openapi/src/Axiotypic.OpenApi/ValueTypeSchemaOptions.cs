// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using CommunityToolkit.Diagnostics;
using Microsoft.OpenApi;

namespace Axiotypic.OpenApi;

/// <summary>
/// The schemas that <see cref="OpenApiOptionsExtensions.AddValueTypeSchemas"/> publishes for types and JSON converters.
/// </summary>
/// <remarks>
/// A mapped schema needs a <see cref="OpenApiSchema.Type"/>. It can also set the format, pattern, examples, enum, length
/// and numeric bounds, items, properties and required properties. Its description is added after the description that
/// the type or property already has. Other keywords are not used.
/// </remarks>
public sealed class ValueTypeSchemaOptions
{
    private readonly Dictionary<Type, Func<OpenApiSchema>> _types = ValueTypeSchemas.CreateTypes();
    private readonly Dictionary<Type, Func<Type, OpenApiSchema>> _converters = ValueTypeSchemas.CreateConverters();
    private readonly HashSet<Type> _mappedTypes = [];

    internal ValueTypeSchemaOptions()
    {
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
            var name = underlying.IsGenericType ? underlying.ToTypeString() : underlying.Name;
            throw new ArgumentException($"MapType does not accept nullable value types. Use MapType<{name}>(createSchema).");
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

        return null;
    }

    private static OpenApiSchema Validate(OpenApiSchema schema, Type mapped)
    {
        return schema is { Type: not null }
            ? schema
            : throw new InvalidOperationException($"The schema mapped for '{mapped}' has no type.");
    }
}
