// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Text;

namespace Axiotypic.Notifications;

/// <summary>
/// Helpers for adding notifications to a collection and for querying sequences of
/// notifications by severity.
/// </summary>
public static class NotificationCollectionExtensions
{
    /// <summary>
    /// Adds a new <see cref="NotificationLevel.Critical"/> <see cref="Notification"/>
    /// to <paramref name="notifications"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is empty.</exception>
    public static void AddCritical(this ICollection<Notification> notifications, DiagnosticCode code, string message)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        notifications.Add(Notification.CreateCritical(code, message));
    }

    /// <summary>
    /// Adds a new <see cref="NotificationLevel.Debug"/> <see cref="Notification"/>
    /// to <paramref name="notifications"/>.
    /// </summary>
    /// <remarks>
    /// The compiler leaves out the call, and does not evaluate its arguments, unless the calling code defines
    /// <c>DEBUG</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is empty.</exception>
    [Conditional("DEBUG")]
    public static void AddDebug(this ICollection<Notification> notifications, DiagnosticCode code, string message)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        notifications.Add(Notification.CreateDebug(code, message));
    }

    /// <summary>
    /// Adds a new <see cref="NotificationLevel.Error"/> <see cref="Notification"/>
    /// to <paramref name="notifications"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is empty.</exception>
    public static void AddError(this ICollection<Notification> notifications, DiagnosticCode code, string message)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        notifications.Add(Notification.CreateError(code, message));
    }

    /// <summary>
    /// Adds a new <see cref="NotificationLevel.Information"/> <see cref="Notification"/>
    /// to <paramref name="notifications"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is empty.</exception>
    public static void AddInformation(this ICollection<Notification> notifications, DiagnosticCode code, string message)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        notifications.Add(Notification.CreateInformation(code, message));
    }

    /// <summary>
    /// Adds a new <see cref="NotificationLevel.Trace"/> <see cref="Notification"/>
    /// to <paramref name="notifications"/>.
    /// </summary>
    /// <remarks>
    /// The compiler leaves out the call, and does not evaluate its arguments, unless the calling code defines
    /// <c>DEBUG</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is empty.</exception>
    [Conditional("DEBUG")]
    public static void AddTrace(this ICollection<Notification> notifications, DiagnosticCode code, string message)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        notifications.Add(Notification.CreateTrace(code, message));
    }

    /// <summary>
    /// Adds a new <see cref="NotificationLevel.Warning"/> <see cref="Notification"/>
    /// to <paramref name="notifications"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is empty.</exception>
    public static void AddWarning(this ICollection<Notification> notifications, DiagnosticCode code, string message)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        notifications.Add(Notification.CreateWarning(code, message));
    }

    /// <summary>
    /// Indicates if the notifications include a notification with the specified
    /// <see cref="DiagnosticCode"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> is
    /// <see langword="null"/>.</exception>
    public static bool HasNotificationWithCode(this IEnumerable<Notification> notifications, DiagnosticCode code)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        return notifications.Any(n => n.Code == code);
    }

    /// <summary>
    /// Indicates if the notifications include any <see cref="NotificationLevel.Critical"/> level notifications.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> is
    /// <see langword="null"/>.</exception>
    public static bool AnyCritical(this IEnumerable<Notification> notifications)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        return notifications.Any(n => n.IsCritical());
    }

    /// <summary>
    /// Indicates if the notifications include <see cref="NotificationLevel.Error"/> or
    /// <see cref="NotificationLevel.Critical"/> level notifications.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> is
    /// <see langword="null"/>.</exception>
    public static bool AnyErrors(this IEnumerable<Notification> notifications)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        return notifications.Any(n => n.IsErrorOrAbove());
    }

    /// <summary>
    /// Indicates if the notifications include <see cref="NotificationLevel.Warning"/>,
    /// <see cref="NotificationLevel.Error"/> or <see cref="NotificationLevel.Critical"/>
    /// level notifications.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> is
    /// <see langword="null"/>.</exception>
    public static bool AnyWarnings(this IEnumerable<Notification> notifications)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        return notifications.Any(n => n.IsWarningOrAbove());
    }

    /// <summary>
    /// Indicates if the notifications do not include any <see cref="NotificationLevel.Error"/>
    /// or <see cref="NotificationLevel.Critical"/> level notifications.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> is
    /// <see langword="null"/>.</exception>
    public static bool NoErrors(this IEnumerable<Notification> notifications)
    {
        return !notifications.AnyErrors();
    }

    /// <summary>
    /// Indicates if the notifications do not include any <see cref="NotificationLevel.Warning"/>,
    /// <see cref="NotificationLevel.Error"/> or <see cref="NotificationLevel.Critical"/>
    /// level notifications.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> is
    /// <see langword="null"/>.</exception>
    public static bool NoWarnings(this IEnumerable<Notification> notifications)
    {
        return !notifications.AnyWarnings();
    }

    /// <summary>
    /// Lists the notifications for a person to read, as <c>[ { ... }, { ... } ]</c>, or <c>[ ]</c> if there are none.
    /// </summary>
    /// <remarks>
    /// The list leaves out each <see cref="Notification.Field"/>. Messages are not escaped, so one that holds a line
    /// break or a brace can look like more than one notification.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> is
    /// <see langword="null"/>.</exception>
    public static string ToDiagnosticString(this IEnumerable<Notification> notifications)
    {
        ArgumentNullException.ThrowIfNull(notifications);

        StringBuilder? report = null;
        foreach (var notification in notifications)
        {
            if (report is null)
            {
                report = new StringBuilder("[ ", capacity: 128);
            }
            else
            {
                _ = report.Append(", ");
            }

            _ = report.Append("{ ").Append(notification).Append(" }");
        }

        return report?.Append(" ]").ToString() ?? "[ ]";
    }

    /// <summary>
    /// Filters the sequence to include only <see cref="NotificationLevel.Error"/> and
    /// <see cref="NotificationLevel.Critical"/> level notifications.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="notifications"/> is
    /// <see langword="null"/>.</exception>
    public static IEnumerable<Notification> WhereErrorOrAbove(this IEnumerable<Notification> notifications)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        return notifications.Where(n => n.IsErrorOrAbove());
    }
}
