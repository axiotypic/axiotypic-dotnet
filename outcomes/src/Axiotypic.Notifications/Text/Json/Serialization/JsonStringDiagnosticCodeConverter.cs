// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Notifications.Text.Json.Serialization;

/// <summary>
/// A <see cref="JsonConverter{T}"/> that reads and writes <see cref="DiagnosticCode"/> values as JSON strings.
/// </summary>
public class JsonStringDiagnosticCodeConverter : JsonConverter<DiagnosticCode>
{
    // An escaped JSON string spends at most six bytes (\uXXXX) on each character.
    private const int MaxEscapedLength = DiagnosticCode.MaxLength * 6;

    /// <summary>
    /// The default instance of the converter.
    /// </summary>
    public static readonly JsonStringDiagnosticCodeConverter Default = new();

    /// <inheritdoc/>
    public override DiagnosticCode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            ThrowCannotRead();
        }

        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (length > MaxEscapedLength)
        {
            ThrowCannotRead();
        }

        Span<char> buffer = stackalloc char[MaxEscapedLength];
        var written = reader.CopyString(buffer);
        if (written == 0)
        {
            // The form Write gives an empty code.
            return DiagnosticCode.Empty;
        }

        if (!DiagnosticCode.TryParse(buffer[..written], CultureInfo.InvariantCulture, out var code))
        {
            ThrowCannotRead();
        }

        return code;
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, DiagnosticCode value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.AsSpan());
    }

    // JsonException (not FormatException) because the input is at fault: a web framework can
    // then answer with a client error. The value is left out because it may be personal data.
    [DoesNotReturn]
    private static void ThrowCannotRead()
    {
        throw new JsonException($"Could not convert {nameof(DiagnosticCode)} value.");
    }
}
