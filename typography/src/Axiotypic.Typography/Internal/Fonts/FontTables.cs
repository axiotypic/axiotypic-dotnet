// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>The tables of one font file. It refuses every kind of font that the library does not read.</summary>
internal sealed class FontTables
{
    private readonly byte[] _data;
    private readonly Dictionary<string, Range> _ranges = new(StringComparer.Ordinal);

    public FontTables(byte[] data, FontLimits limits)
    {
        _data = data;
        var file = new FontSpan(data, table: null);
        CheckFormat(data.Length < 4 ? 0 : file.UInt32(0));

        int count = file.UInt16(4);
        if (count > limits.Tables)
        {
            throw FontError.TooLarge($"The font has {count} tables, and the limit is {limits.Tables}.");
        }

        for (var i = 0; i < count; i++)
        {
            // A row is a tag, a checksum, a position and a length, of four bytes each. Many working fonts have a wrong
            // checksum, so it is not a reason to refuse one.
            var row = 12 + (16 * i);
            var id = file.UInt32(row);
            var tag = Tag(id);
            var start = file.UInt32(row + 8);
            var end = (ulong)start + file.UInt32(row + 12);
            if (end > (ulong)data.Length)
            {
                throw FontError.Damaged($"Table {Name()} continues after the end of the file.");
            }

            if (!_ranges.TryAdd(tag, (int)start..(int)end))
            {
                throw FontError.Damaged($"Table {Name()} is listed twice.");
            }

            // Never echo a control character from a damaged tag in a diagnostic.
            string Name() => tag.AsSpan().ContainsAnyExceptInRange(' ', '~') ? $"0x{id:X8}" : $"'{tag}'";
        }

        CheckTables();
    }

    /// <summary>Gets a table that the font needs.</summary>
    public FontSpan Read(string tag)
    {
        return new FontSpan(ReadMemory(tag).Span, tag);
    }

    /// <summary>Gets a required table for a reader that keeps it between calls.</summary>
    public ReadOnlyMemory<byte> ReadMemory(string tag) => Find(tag) ?? throw FontError.Damaged($"Table '{tag}' is missing.");

    /// <summary>Gets the bytes of a table, or no value if the font does not have it.</summary>
    public ReadOnlyMemory<byte>? Find(string tag)
    {
        // Without the cast, null would become an empty table.
        return _ranges.TryGetValue(tag, out var range) ? _data.AsMemory(range) : (ReadOnlyMemory<byte>?)null;
    }

    private static void CheckFormat(uint version)
    {
        var format = Tag(version) switch
        {
            "\0\u0001\0\0" or "true" => null,
            "ttcf" => "a collection of fonts (TTC)",
            "OTTO" => "a font with CFF outlines",
            "wOFF" => "a compressed web font (WOFF)",
            "wOF2" => "a compressed web font (WOFF2)",
            _ => "not a TrueType font",
        };
        if (format is not null)
        {
            throw FontError.Unsupported($"The file is {format}. Supply a static TrueType font.");
        }
    }

    private void CheckTables()
    {
        foreach (var (tag, kind) in ((string, string)[])[
            ("CFF ", "has CFF outlines"),
            ("CFF2", "has CFF outlines"),
            ("fvar", "is variable"),
            ("COLR", "has color glyphs"),
            ("SVG ", "has color glyphs"),
            ("CBDT", "has color glyphs"),
            ("sbix", "has color glyphs")])
        {
            if (_ranges.ContainsKey(tag))
            {
                throw FontError.Unsupported($"The font {kind} (table '{tag}'). Supply a static TrueType font.");
            }
        }
    }

    private static string Tag(uint value)
    {
        return string.Create(4, value, static (characters, tag) =>
        {
            for (var i = 0; i < 4; i++)
            {
                characters[i] = (char)(byte)(tag >> (24 - (8 * i)));
            }
        });
    }
}
