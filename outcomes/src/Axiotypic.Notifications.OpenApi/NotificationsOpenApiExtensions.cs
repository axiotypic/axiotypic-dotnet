// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Nodes;
using Axiotypic.Notifications.Text.Json.Serialization;
using Axiotypic.OpenApi;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Axiotypic.Notifications.OpenApi;

/// <summary>
/// Adds ASP.NET Core OpenAPI schemas for diagnostic codes and notification levels.
/// </summary>
public static class NotificationsOpenApiExtensions
{
    private static readonly string[] s_notificationLevels = ["trace", "debug", "information", "warning", "error", "critical"];

    /// <summary>
    /// Describes diagnostic codes and the lowercase names of notification levels in JSON.
    /// </summary>
    /// <remarks>
    /// The schema allows an empty string for <see cref="DiagnosticCode.Empty"/> except on <see cref="Notification.Code"/>.
    /// Set <see cref="OpenApiOptions.CreateSchemaReferenceId"/> before registering the first family.
    /// All families in a document share the same mappings.
    /// </remarks>
    /// <param name="options">The options of the document.</param>
    /// <param name="configure">Adds or replaces schemas after the defaults are registered.</param>
    /// <returns>The same document options.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static OpenApiOptions AddNotificationSchemas(
        this OpenApiOptions options,
        Action<ValueTypeSchemaOptions>? configure = null)
    {
        var schemas = ValueTypeSchemaOptions.GetOrCreate(options);
        schemas.AddConverter(typeof(JsonStringDiagnosticCodeConverter), static _ => new()
        {
            Type = JsonSchemaType.String,
            Format = "diagnostic-code",
            Examples = ["ABC123456"],
            Pattern = "^([A-Z]{3,4}[0-9]{6,8})?$",
            MaxLength = DiagnosticCode.MaxLength,
        }, static (property, schema) =>
        {
            // The converter round-trips an empty code, but a notification requires a nonempty one.
            if (property.DeclaringType == typeof(Notification) && property.Name == "code")
            {
                schema.MinLength = Math.Max(schema.MinLength ?? 0, DiagnosticCode.MinLength);
            }
        });

        // The framework lists an enum's values only for its own string converter. A test checks this list.
        schemas.AddConverter(typeof(JsonStringNotificationLevelConverter), static _ => new()
        {
            Type = JsonSchemaType.String,
            Enum = [.. s_notificationLevels.Select(static level => JsonValue.Create(level))],
        });

        configure?.Invoke(schemas);
        return options;
    }
}
