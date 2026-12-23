// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.CommandLine;

/// <summary>Makes a JSON document that is UTF-8 whatever the encoding of the console.</summary>
internal static class JsonText
{
    public static string Make<T>(T result, JsonTypeInfo<T> typeInfo, TextWriter output)
    {
        var json = JsonSerializer.Serialize(result, typeInfo);
        return (HasEveryCharacter(output.Encoding) ? json : Escape(json)) + output.NewLine;
    }

    /// <summary>Whether an encoding is a form of Unicode. UTF-16 is that of a writer in memory.</summary>
    private static bool HasEveryCharacter(Encoding encoding) => encoding.CodePage is 65001 or 1200 or 1201 or 12000 or 12001;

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

        var escaped = new StringBuilder(json.Length * 2);
        foreach (var character in json)
        {
            _ = char.IsAscii(character) ? escaped.Append(character) : escaped.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:X4}");
        }

        return escaped.ToString();
    }
}
