// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Notifications.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <see cref="DiagnosticCode"/> values as JSON strings. An
/// empty code is an empty string.
/// </summary>
public class JsonStringDiagnosticCodeConverter : JsonConverter<DiagnosticCode>
{
    private const int MaxEscapedLength = DiagnosticCode.MaxLength * JsonTokenText.MaxBytesPerCharacter;
    private const string InvalidCode = $"Could not convert {nameof(DiagnosticCode)} value.";

    /// <summary>
    /// The default instance of the converter.
    /// </summary>
    public static readonly JsonStringDiagnosticCodeConverter Default = new();

    /// <inheritdoc/>
    public override DiagnosticCode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadText(ref reader, JsonTokenType.String);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, DiagnosticCode value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.AsSpan());
    }

    /// <inheritdoc/>
    public override DiagnosticCode ReadAsPropertyName(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ReadText(ref reader, JsonTokenType.PropertyName);
    }

    /// <inheritdoc/>
    public override void WriteAsPropertyName(
        Utf8JsonWriter writer, DiagnosticCode value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WritePropertyName(value.AsSpan());
    }

    private static DiagnosticCode ReadText(ref Utf8JsonReader reader, JsonTokenType expected)
    {
        Span<char> buffer = stackalloc char[MaxEscapedLength];
        var written = JsonTokenText.Copy(ref reader, expected, buffer, InvalidCode);
        if (written == 0)
        {
            return DiagnosticCode.Empty;
        }

        return DiagnosticCode.TryParse(buffer[..written], CultureInfo.InvariantCulture, out var code)
            ? code
            : throw new JsonException(InvalidCode);
    }
}
