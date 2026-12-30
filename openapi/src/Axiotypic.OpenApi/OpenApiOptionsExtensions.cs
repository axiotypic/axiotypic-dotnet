// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Globalization.OpenApi;
using Axiotypic.Notifications.OpenApi;
using Axiotypic.Values.OpenApi;
using Microsoft.AspNetCore.OpenApi;

// Keep applications compiled against the original package working after the options moved to the shared assembly.
[assembly: TypeForwardedTo(typeof(Axiotypic.OpenApi.ValueTypeSchemaOptions))]

namespace Axiotypic.OpenApi;

/// <summary>
/// Adds the schemas of Axiotypic value types to an OpenAPI document.
/// </summary>
public static class OpenApiOptionsExtensions
{
    /// <summary>
    /// Describes the JSON that the Values, Globalization and Notifications converters write.
    /// </summary>
    /// <remarks>
    /// Call this once for each document. If you replace <see cref="OpenApiOptions.CreateSchemaReferenceId"/>, do so
    /// first, because this method wraps it.
    /// </remarks>
    /// <param name="options">The options of the document.</param>
    /// <param name="configure">Adds or replaces the schemas of types and converters.</param>
    /// <returns>The same options.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static OpenApiOptions AddValueTypeSchemas(
        this OpenApiOptions options,
        Action<ValueTypeSchemaOptions>? configure = null)
    {
        return options.AddValuesSchemas().AddGlobalizationSchemas().AddNotificationSchemas(configure);
    }
}
