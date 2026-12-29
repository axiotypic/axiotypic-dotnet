// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Notifications;

/// <summary>
/// An immutable notification carrying a <see cref="DiagnosticCode"/>, a
/// <see cref="NotificationLevel"/> and a human-readable message.
/// </summary>
/// <remarks>
/// A notification requires a code, a defined level and a non-empty message. Invalid values cause a
/// <see cref="JsonException"/> in the JSON constructor and an <see cref="ArgumentException"/> or a derived
/// exception in the other constructors and in <c>with</c> expressions.
/// </remarks>
public sealed record Notification : INotification
{
    /// <summary>
    /// Initializes a new <see cref="Notification"/>. The <paramref name="code"/> string is
    /// parsed as a <see cref="DiagnosticCode"/>.
    /// </summary>
    /// <param name="code">The diagnostic code as a string.</param>
    /// <param name="level">The severity of the notification.</param>
    /// <param name="message">A non-empty human-readable message.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a defined
    /// <see cref="NotificationLevel"/>, or <paramref name="code"/> is not a valid <see cref="DiagnosticCode"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="message"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="message"/>
    /// is <see langword="null"/>.</exception>
    public Notification(string code, NotificationLevel level, string message)
        : this(new DiagnosticCode(code), level, message)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Notification"/>.
    /// </summary>
    /// <param name="code">The <see cref="DiagnosticCode"/> identifying the notification.</param>
    /// <param name="level">The severity of the notification.</param>
    /// <param name="message">A non-empty human-readable message.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a defined
    /// <see cref="NotificationLevel"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> or <paramref name="message"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public Notification(DiagnosticCode code, NotificationLevel level, string message)
    {
        Code = CheckCode(code, nameof(code));
        Level = CheckLevel(level, nameof(level));
        Message = CheckMessage(message, nameof(message));
    }

    /// <summary>
    /// Initializes a <see cref="Notification"/> read from JSON. Use the other constructors in code.
    /// </summary>
    /// <param name="level">The severity of the notification.</param>
    /// <param name="message">The message.</param>
    /// <param name="code">The diagnostic code.</param>
    /// <exception cref="JsonException">A value is missing or invalid.</exception>
    /// <remarks>
    /// Source-generated JSON metadata in another assembly needs a public constructor. Checking here keeps the
    /// message type in generated JSON schemas.
    /// </remarks>
    [JsonConstructor]
    [EditorBrowsable(EditorBrowsableState.Never)]
    // Named arguments also match the code-first constructor. Prefer its argument errors.
    [OverloadResolutionPriority(-1)]
    public Notification(NotificationLevel level, string message, DiagnosticCode code)
    {
        if (code == DiagnosticCode.Empty || !Enum.IsDefined(level) || string.IsNullOrEmpty(message))
        {
            throw new JsonException("A notification must have a code, a level and a message.");
        }

        Code = code;
        Level = level;
        Message = message;
    }

    /// <inheritdoc />
    [JsonPropertyName("code")]
    [JsonRequired]
    public DiagnosticCode Code
    {
        get;
        init => field = CheckCode(value, nameof(value));
    }

    /// <inheritdoc />
    [JsonPropertyName("level")]
    [JsonRequired]
    // Reading requires the level, so write Trace even when the options ignore default values.
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public NotificationLevel Level
    {
        get;
        init => field = CheckLevel(value, nameof(value));
    }

    /// <inheritdoc />
    [JsonPropertyName("message")]
    [JsonRequired]
    public string Message
    {
        get;
        init => field = CheckMessage(value, nameof(value));
    }

    /// <summary>Gets the input field that this notification is about, or <see langword="null"/>.</summary>
    [JsonPropertyName("field")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Field { get; init; }

    /// <summary>
    /// Returns a string of the form <c>"{Level} ({Code}): {Message}"</c>, without the <see cref="Field"/>. The message
    /// is not escaped.
    /// </summary>
    public override string ToString()
    {
        return $"{Level} ({Code}): {Message}";
    }

    /// <summary>Creates a <see cref="NotificationLevel.Trace"/> notification.</summary>
    public static Notification Trace(DiagnosticCode code, string message)
    {
        return new(code, NotificationLevel.Trace, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Trace"/> notification.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="code"/> is not a valid
    /// <see cref="DiagnosticCode"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="message"/> is empty.</exception>
    public static Notification Trace(string code, string message)
    {
        return new(code, NotificationLevel.Trace, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Debug"/> notification.</summary>
    public static Notification Debug(DiagnosticCode code, string message)
    {
        return new(code, NotificationLevel.Debug, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Debug"/> notification.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="code"/> is not a valid
    /// <see cref="DiagnosticCode"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="message"/> is empty.</exception>
    public static Notification Debug(string code, string message)
    {
        return new(code, NotificationLevel.Debug, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Information"/> notification.</summary>
    public static Notification Information(DiagnosticCode code, string message)
    {
        return new(code, NotificationLevel.Information, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Information"/> notification.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="code"/> is not a valid
    /// <see cref="DiagnosticCode"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="message"/> is empty.</exception>
    public static Notification Information(string code, string message)
    {
        return new(code, NotificationLevel.Information, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Error"/> notification.</summary>
    public static Notification Error(DiagnosticCode code, string message)
    {
        return new(code, NotificationLevel.Error, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Error"/> notification.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="code"/> is not a valid
    /// <see cref="DiagnosticCode"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="message"/> is empty.</exception>
    public static Notification Error(string code, string message)
    {
        return new(code, NotificationLevel.Error, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Critical"/> notification.</summary>
    public static Notification Critical(DiagnosticCode code, string message)
    {
        return new(code, NotificationLevel.Critical, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Critical"/> notification.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="code"/> is not a valid
    /// <see cref="DiagnosticCode"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="message"/> is empty.</exception>
    public static Notification Critical(string code, string message)
    {
        return new(code, NotificationLevel.Critical, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Warning"/> notification.</summary>
    public static Notification Warning(DiagnosticCode code, string message)
    {
        return new(code, NotificationLevel.Warning, message);
    }

    /// <summary>Creates a <see cref="NotificationLevel.Warning"/> notification.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> or <paramref name="message"/> is
    /// <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="code"/> is not a valid
    /// <see cref="DiagnosticCode"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="message"/> is empty.</exception>
    public static Notification Warning(string code, string message)
    {
        return new(code, NotificationLevel.Warning, message);
    }

    private static DiagnosticCode CheckCode(DiagnosticCode code, string parameter)
    {
        return code != DiagnosticCode.Empty
            ? code
            : throw new ArgumentException("A notification must have a code.", parameter);
    }

    private static NotificationLevel CheckLevel(NotificationLevel level, string parameter)
    {
        return Enum.IsDefined(level)
            ? level
            : throw new ArgumentOutOfRangeException(parameter, level, "Invalid notification level.");
    }

    private static string CheckMessage(string message, string parameter)
    {
        ArgumentException.ThrowIfNullOrEmpty(message, parameter);
        return message;
    }
}
