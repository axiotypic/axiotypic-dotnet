// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Notifications.Text.Json.Serialization;

/// <summary>
/// Writes a <see cref="NotificationLevel"/> as its name in lowercase. Reads one level name in any case, or the
/// number of a defined level. A property name must be a level name.
/// </summary>
/// <remarks>
/// <see cref="JsonStringEnumConverter{TEnum}"/> also accepts undefined numbers, and combines comma-separated names
/// into another level.
/// </remarks>
public sealed class JsonStringNotificationLevelConverter : JsonConverter<NotificationLevel>
{
    // Each of the eleven letters in "information" can use a six-byte JSON escape.
    private const int MaxEscapedLength = 6 * 11;
    private const string InvalidLevel = $"Could not convert {nameof(NotificationLevel)} value.";

    private static readonly (NotificationLevel Level, string Name)[] s_names =
    [
        (NotificationLevel.Trace, "trace"),
        (NotificationLevel.Debug, "debug"),
        (NotificationLevel.Information, "information"),
        (NotificationLevel.Warning, "warning"),
        (NotificationLevel.Error, "error"),
        (NotificationLevel.Critical, "critical"),
    ];

    /// <inheritdoc/>
    public override NotificationLevel Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number
            // TryGetInt32 may copy a segmented token. No signed Int32 needs more than eleven bytes.
            && (!reader.HasValueSequence || reader.ValueSequence.Length <= 11)
            && reader.TryGetInt32(out var number)
            && Enum.IsDefined((NotificationLevel)number))
        {
            return (NotificationLevel)number;
        }

        return reader.TokenType == JsonTokenType.String
            ? ReadName(ref reader)
            : throw new JsonException(InvalidLevel);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, NotificationLevel value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(GetName(value));
    }

    /// <inheritdoc/>
    public override NotificationLevel ReadAsPropertyName(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadName(ref reader);
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(
        Utf8JsonWriter writer, NotificationLevel value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WritePropertyName(GetName(value));
    }

    private static NotificationLevel ReadName(ref Utf8JsonReader reader)
    {
        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (length > MaxEscapedLength)
        {
            throw new JsonException(InvalidLevel);
        }

        Span<char> buffer = stackalloc char[MaxEscapedLength];
        ReadOnlySpan<char> text = buffer[..reader.CopyString(buffer)];
        foreach (var (level, name) in s_names)
        {
            if (text.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return level;
            }
        }

        throw new JsonException(InvalidLevel);
    }

    private static string GetName(NotificationLevel value)
    {
        foreach (var (level, name) in s_names)
        {
            if (level == value)
            {
                return name;
            }
        }

        throw new JsonException(InvalidLevel);
    }
}
