// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Notifications.Text.Json.Serialization;

/// <summary>
/// Writes a <see cref="NotificationLevel"/> as its snake case name, such as <c>information</c>, and reads a name in any
/// case or the level's number.
/// </summary>
/// <remarks>
/// Public, with a parameterless constructor, so a consumer's source-generated JSON context can create it.
/// </remarks>
public sealed class JsonStringNotificationLevelConverter : JsonStringEnumConverter<NotificationLevel>
{
    /// <summary>
    /// Initializes a new instance using <see cref="JsonNamingPolicy.SnakeCaseLower"/>.
    /// </summary>
    public JsonStringNotificationLevelConverter()
        : base(JsonNamingPolicy.SnakeCaseLower)
    {
    }
}
