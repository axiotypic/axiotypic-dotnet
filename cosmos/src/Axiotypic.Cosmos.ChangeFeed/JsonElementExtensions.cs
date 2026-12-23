// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Axiotypic.Cosmos.ChangeFeed;

internal static class JsonElementExtensions
{
    /// <summary>
    /// Finds the last property of an object with the name <paramref name="propertyName"/>, as
    /// <see cref="JsonElement.TryGetProperty(ReadOnlySpan{char}, out JsonElement)"/> does. That method throws if it
    /// has to decode a name that is not text, because it has half of a surrogate pair. This one passes over the name.
    /// </summary>
    public static bool TryFindProperty(
        this JsonElement element, ReadOnlySpan<char> propertyName, out JsonElement value)
    {
        try
        {
            return element.TryGetProperty(propertyName, out value);
        }
        catch (InvalidOperationException)
        {
            return TryFindPropertyWithTextName(element, propertyName, out value);
        }
    }

    // Checks each name first. Catching an exception for each one instead would make a document with many such names
    // slow to read.
    private static bool TryFindPropertyWithTextName(
        JsonElement element, ReadOnlySpan<char> propertyName, out JsonElement value)
    {
        ReadOnlySpan<byte> utf8Name = Encoding.UTF8.GetBytes(propertyName.ToString());
        var found = false;
        value = default;

        foreach (var property in element.EnumerateObject())
        {
            if (IsText(JsonMarshal.GetRawUtf8PropertyName(property)) && property.NameEquals(utf8Name))
            {
                value = property.Value;
                found = true;
            }
        }

        return found;
    }

    /// <summary>
    /// Gets whether each surrogate that is escaped in <paramref name="json"/>, the inside of a valid JSON string, has
    /// its pair.
    /// </summary>
    private static bool IsText(ReadOnlySpan<byte> json)
    {
        while (json.IndexOf((byte)'\\') is >= 0 and var escape)
        {
            json = json[escape..];

            if (!TryReadEscapedChar(json, out var first))
            {
                // Another escape, such as \n or an escaped backslash.
                json = json[2..];
                continue;
            }

            json = json[6..];

            if (!char.IsSurrogate(first))
            {
                continue;
            }

            if (!TryReadEscapedChar(json, out var second) || !char.IsSurrogatePair(first, second))
            {
                return false;
            }

            json = json[6..];
        }

        return true;
    }

    // Reads an escape such as \u0064 at the start of the text.
    private static bool TryReadEscapedChar(ReadOnlySpan<byte> json, out char value)
    {
        if (!json.StartsWith("\\u"u8))
        {
            value = default;
            return false;
        }

        value = (char)ushort.Parse(json[2..6], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        return true;
    }
}
