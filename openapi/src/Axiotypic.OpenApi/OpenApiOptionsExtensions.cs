// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.AspNetCore.OpenApi;

namespace Axiotypic.OpenApi;

/// <summary>
/// Adds the schemas of Axiotypic value types to an OpenAPI document.
/// </summary>
public static class OpenApiOptionsExtensions
{
    /// <summary>
    /// Publishes each value type as the JSON it is written as, rather than as an object with no known members.
    /// </summary>
    /// <remarks>
    /// Call this once for each document. If you replace <see cref="OpenApiOptions.CreateSchemaReferenceId"/>, do so
    /// first, because this method wraps it.
    /// </remarks>
    /// <param name="options">The options of the document.</param>
    /// <param name="configure">Adds or replaces the schemas of types and converters.</param>
    /// <returns>The same options.</returns>
    public static OpenApiOptions AddValueTypeSchemas(
        this OpenApiOptions options,
        Action<ValueTypeSchemaOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        var schemas = new ValueTypeSchemaOptions();
        configure?.Invoke(schemas);

        var transformer = new ValueTypeSchemaTransformer(schemas);
        _ = options.AddSchemaTransformer(transformer);

        // The framework writes an ordinary array in place, but gives a collection that has its own converter a
        // component. Write that in place too. A null delegate already writes every schema in place.
        if (options.CreateSchemaReferenceId is { } createSchemaReferenceId)
        {
            options.CreateSchemaReferenceId = typeInfo =>
                transformer.IsConvertedCollection(typeInfo) ? null : createSchemaReferenceId(typeInfo);
        }

        return options;
    }
}
