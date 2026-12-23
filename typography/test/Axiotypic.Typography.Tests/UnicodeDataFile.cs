// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// Reads the official Unicode test files that are in the UnicodeData folder.
/// </summary>
internal static class UnicodeDataFile
{
    private const int CodePoints = 0x110000;

    public static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, "UnicodeData");

    /// <summary>
    /// Gets every Unicode scalar value: each code point that is not half of a pair in UTF-16.
    /// </summary>
    public static IEnumerable<uint> Scalars { get; } =
        Enumerable.Range(0, 0xD800).Concat(Enumerable.Range(0xE000, CodePoints - 0xE000)).Select(value => (uint)value);

    /// <summary>
    /// Gets the fields of each line, without comments and empty lines.
    /// </summary>
    public static IEnumerable<string[]> ReadLines(string file)
    {
        return File.ReadLines(Path.Combine(Folder, file))
            .Select(line => line.Split('#')[0].Trim())
            .Where(line => line.Length > 0)
            .Select(line => line.Split(';', StringSplitOptions.TrimEntries));
    }

    /// <summary>
    /// Gets the value of a property for each code point. A code point that the file does not list has the given value.
    /// </summary>
    public static string[] ReadProperty(string file, string missing)
    {
        var values = new string[CodePoints];
        values.AsSpan().Fill(missing);
        foreach (var fields in ReadLines(file))
        {
            var ends = fields[0].Split("..");
            var first = ParseHex(ends[0]);
            values.AsSpan(first, ParseHex(ends[^1]) - first + 1).Fill(fields[1]);
        }

        return values;
    }

    /// <summary>
    /// Gets a text from code points in hexadecimal with spaces between them.
    /// </summary>
    public static string ParseText(string codePoints)
    {
        return string.Concat(
            codePoints.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(value => char.ConvertFromUtf32(ParseHex(value))));
    }

    private static int ParseHex(string value)
    {
        return int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }
}
