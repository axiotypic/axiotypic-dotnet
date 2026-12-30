// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;
using Axiotypic.Notifications.Text.Json.Serialization;

namespace Axiotypic.Notifications;

/// <summary>
/// Indicates the severity of a <see cref="Notification"/>. A more severe level has a higher value, from
/// <see cref="Trace"/> to <see cref="Critical"/>.
/// </summary>
[JsonConverter(typeof(JsonStringNotificationLevelConverter))]
public enum NotificationLevel
{
    /// <summary>Detailed diagnostic messages that may contain sensitive data.</summary>
    Trace = 0,

    /// <summary>Messages for debugging during development.</summary>
    Debug = 1,

    /// <summary>Events in the normal course of an operation.</summary>
    Information = 2,

    /// <summary>An unexpected event that does not stop the operation.</summary>
    Warning = 3,

    /// <summary>A failure that stops the current operation.</summary>
    Error = 4,

    /// <summary>A failure that requires immediate attention, such as an application crash.</summary>
    Critical = 5,
}
