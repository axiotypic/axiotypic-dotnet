// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Notifications.Text.Json.Serialization;

internal static class JsonTokenText
{
    // A JSON escape such as \u0041 uses six bytes for one character.
    public const int MaxBytesPerCharacter = 6;

    public static int Copy(ref Utf8JsonReader reader, JsonTokenType expected, scoped Span<char> buffer, string error)
    {
        // The decoded text cannot have more UTF-16 code units than the token has bytes.
        var length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (reader.TokenType != expected || length > buffer.Length)
        {
            throw new JsonException(error);
        }

        try
        {
            return reader.CopyString(buffer);
        }
        catch (InvalidOperationException exception)
        {
            // CopyString reports malformed Unicode as an invalid operation. Direct callers expect a JSON error.
            throw new JsonException(error, exception);
        }
    }
}
