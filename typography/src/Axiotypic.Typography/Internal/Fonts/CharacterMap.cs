// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>Finds the glyph for a character, from the best Unicode map in the font's 'cmap' table.</summary>
internal sealed class CharacterMap
{
    private readonly ReadOnlyMemory<byte> _table;
    private readonly ReadOnlyMemory<byte> _map;
    private readonly int _glyphCount;
    private readonly bool _isFull;
    private readonly uint? _variants;

    public CharacterMap(FontTables tables, int glyphCount)
    {
        _table = tables.ReadMemory("cmap");
        _glyphCount = glyphCount;

        var table = new FontSpan(_table.Span, "cmap");
        int count = table.UInt16(2);
        var best = 0;
        uint selected = 0;
        for (var i = 0; i < count; i++)
        {
            // Platform 3 is Windows and platform 0 is Unicode, where encoding 5 lists only variants of characters. Skip
            // the other maps unread, so that damage to them does not matter.
            var row = 4 + (8 * i);
            var platform = table.UInt16(row);
            var encoding = table.UInt16(row + 2);
            if (platform == 0 && encoding == 5)
            {
                _variants ??= table.UInt32(row + 4);
                continue;
            }

            var isWindows = platform == 3 && encoding is 1 or 10;
            if (!isWindows && platform != 0)
            {
                continue;
            }

            // Format 12 holds every character, and format 4 holds those up to U+FFFF.
            var start = table.UInt32(row + 4);
            var format = table.From(start).UInt16(0);
            var rank = format switch
            {
                12 => isWindows ? 4 : 3,
                4 => isWindows ? 2 : 1,
                _ => 0,
            };
            if (rank > best)
            {
                best = rank;
                selected = start;
                _isFull = format == 12;
            }
        }

        if (best == 0)
        {
            throw FontError.Unsupported("The font has no Unicode character map in format 4 or 12.");
        }

        // Another map can follow this one, so read no further than the length that the map gives. Check the size here, so
        // that no later lookup can fail.
        var rest = table.From(selected);
        var map = rest.Take(_isFull ? rest.UInt32(4) : rest.UInt16(2));
        if (_isFull)
        {
            map.Require(16 + (12L * map.UInt32(12)));
        }
        else
        {
            // Format 4 gives twice the segment count. Even an empty map needs the final segment for U+FFFF.
            var size = map.UInt16(6);
            if (size == 0 || (size & 1) != 0)
            {
                throw map.Damaged("has an invalid segment count");
            }

            map.Require(GlyphListStart(size));
        }

        _map = _table.Slice((int)selected, map.Length);
    }

    /// <summary>Gets the glyph for a Unicode scalar value, or zero if the font has none.</summary>
    public int GetGlyphId(int scalar)
    {
        var map = new FontSpan(_map.Span, "cmap");
        var glyph = _isFull ? FindInGroups(map, (uint)scalar) : FindInSegments(map, (uint)scalar);
        return glyph < _glyphCount ? (int)glyph : 0;
    }

    // Format 14 stores a sorted list of selectors. Each names two optional lists of base characters.
    // Read only a requested selector, with all relative offsets bounded by this subtable.
    public uint Variant(uint scalar, uint selector)
    {
        if (_variants is not { } start)
        {
            return 0;
        }

        var rest = new FontSpan(_table.Span, "cmap").From(start);
        if (rest.UInt16(0) != 14)
        {
            return 0;
        }

        var map = rest.Take(rest.UInt32(2));
        var row = Find(map, 10, 11, selector);
        if (row < 0)
        {
            return 0;
        }

        var other = map.UInt32(row + 7);
        if (other != 0)
        {
            var pairs = map.From(other);
            var index = Find(pairs, 4, 5, scalar);
            if (index >= 0)
            {
                var glyph = pairs.UInt16(index + 3);
                return glyph < _glyphCount ? glyph : 0U;
            }
        }

        var usual = map.UInt32(row + 3);
        return usual != 0 && Find(map.From(usual), 4, 4, scalar) >= 0 ? (uint)GetGlyphId((int)scalar) : 0;

        static int Find(FontSpan records, int first, int stride, uint key)
        {
            var count = records.UInt32(first - 4);
            records.Require(first + ((long)count * stride));
            var low = 0;
            var high = (int)count;
            while (low < high)
            {
                var middle = low + ((high - low) / 2);
                var at = first + (stride * middle);
                var value = records.UInt32(at) >> 8;
                if (key < value)
                {
                    high = middle;
                }
                else if (key - value > (stride == 4 ? records.Byte(at + 3) : 0))
                {
                    low = middle + 1;
                }
                else
                {
                    return at;
                }
            }

            return -1;
        }
    }

    // Format 12: groups of 12 bytes in order, each with a first character, a last character and a first glyph.
    private static uint FindInGroups(FontSpan map, uint scalar)
    {
        var low = 0;
        var high = (int)map.UInt32(12);
        while (low < high)
        {
            var middle = (low + high) / 2;
            var group = 16 + (12 * middle);
            var first = map.UInt32(group);
            if (scalar < first)
            {
                high = middle;
            }
            else if (scalar > map.UInt32(group + 4))
            {
                low = middle + 1;
            }
            else
            {
                var glyph = map.UInt32(group + 8) + (ulong)(scalar - first);
                return (uint)Math.Min(glyph, uint.MaxValue);
            }
        }

        return 0;
    }

    // Format 4: four arrays of 16-bit numbers, with one entry in each for every segment. They hold the last characters,
    // the first characters, a number to add and a distance to a list of glyphs. Two bytes follow the first array.
    private static uint FindInSegments(FontSpan map, uint scalar)
    {
        if (scalar > 0xFFFF)
        {
            return 0;
        }

        var size = map.UInt16(6);
        var low = 0;
        var high = size / 2;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (map.UInt16(14 + (2 * middle)) < scalar)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        if (low == size / 2)
        {
            return 0;
        }

        var entry = 16 + size + (2 * low);
        uint first = map.UInt16(entry);
        if (scalar < first)
        {
            return 0;
        }

        uint delta = map.UInt16(entry + size);
        var distanceAt = entry + (2 * size);
        int distance = map.UInt16(distanceAt);
        if (distance == 0)
        {
            return (scalar + delta) & 0xFFFF;
        }

        // The distance counts from its own word to a word after all four arrays. Treat a bad offset as missing,
        // including the distance 0xFFFF that some fonts use for the final segment.
        var listAt = distanceAt + distance;
        var glyphAt = listAt + (2 * (int)(scalar - first));
        if ((distance & 1) != 0 || listAt < GlyphListStart(size) || glyphAt > map.Length - 2)
        {
            return 0;
        }

        uint glyph = map.UInt16(glyphAt);
        return glyph == 0 ? 0 : (glyph + delta) & 0xFFFF;
    }

    private static int GlyphListStart(int arraySize) => 16 + (4 * arraySize);
}
