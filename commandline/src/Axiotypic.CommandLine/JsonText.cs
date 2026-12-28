// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Axiotypic.Content;

namespace Axiotypic.CommandLine;

/// <summary>Escapes non-ASCII characters in JSON for writers that use a legacy encoding.</summary>
internal static class JsonText
{
    public static string Make<T>(T result, JsonTypeInfo<T> typeInfo, TextWriter output)
    {
        var json = JsonSerializer.Serialize(result, typeInfo);
        return (DisplayText.HasEveryCharacter(output.Encoding) ? json : Escape(json)) + output.NewLine;
    }

    /// <summary>
    /// Writes each character that is not ASCII as <c>\u</c> and its number, which means the same in JSON. The console of
    /// Windows often has a code page that encodes other characters in its own way, and lacks many.
    /// </summary>
    private static string Escape(string json)
    {
        if (Ascii.IsValid(json))
        {
            return json;
        }

        var escaped = new StringBuilder(json.Length);
        foreach (var character in json)
        {
            _ = char.IsAscii(character) ? escaped.Append(character) : escaped.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
        }

        return escaped.ToString();
    }
}
