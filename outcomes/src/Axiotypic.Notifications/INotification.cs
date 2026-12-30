// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Notifications;

/// <summary>
/// A diagnostic that an operation reports to its caller.
/// </summary>
public interface INotification
{
    /// <summary>Gets the code that identifies the kind of notification.</summary>
    DiagnosticCode Code { get; }

    /// <summary>Gets the severity of the notification.</summary>
    NotificationLevel Level { get; }

    /// <summary>Gets a human-readable description of the event.</summary>
    string Message { get; }
}
