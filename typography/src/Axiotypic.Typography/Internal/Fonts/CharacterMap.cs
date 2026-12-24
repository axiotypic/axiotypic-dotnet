// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>Finds the glyph for a character, from the best Unicode map in the font's 'cmap' table.</summary>
internal sealed class CharacterMap
{
    private readonly FontTables _tables;
    private readonly int _glyphCount;
    private readonly uint _start;
    private readonly uint _length;
    private readonly bool _isFull;

    // The start of the map for pairs of a character and a variation selector, or zero if the font has none.
    private readonly uint _pairs;

    public CharacterMap(FontTables tables, int glyphCount)
    {
        _tables = tables;
        _glyphCount = glyphCount;

        var table = tables.Read("cmap");
        int count = table.UInt16(2);
        var best = 0;
        for (var i = 0; i < count; i++)
        {
            // Platform 3 is Windows and platform 0 is Unicode, where encoding 5 lists only variants of characters. Skip
            // the other maps unread, so that damage to them does not matter.
            var row = 4 + (8 * i);
            if (table.UInt16(row) == 0 && table.UInt16(row + 2) == 5)
            {
                // A font has one such map. Read no other, because many rows could name one large map to take a lot of time.
                var pairs = table.UInt32(row + 4);
                if (_pairs == 0 && table.From(pairs).UInt16(0) == 14)
                {
                    CheckPairs(table.From(pairs));
                    _pairs = pairs;
                }

                continue;
            }

            var isWindows = table.UInt16(row) == 3 && table.UInt16(row + 2) is 1 or 10;
            if (!isWindows && table.UInt16(row) != 0)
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
                _start = start;
                _isFull = format == 12;
            }
        }

        if (best == 0)
        {
            throw FontError.Unsupported("The font has no Unicode character map in format 4 or 12.");
        }

        // Another map can follow this one, so read no further than the length that the map gives. Check the size here, so
        // that no later lookup can fail.
        var rest = table.From(_start);
        _length = _isFull ? rest.UInt32(4) : rest.UInt16(2);
        var map = rest.Take(_length);
        map.Require(_isFull ? 16 + (12L * map.UInt32(12)) : 16 + (4L * map.UInt16(6)));
    }

    /// <summary>Gets the glyph for a Unicode scalar value, or zero if the font has none.</summary>
    public int GetGlyphId(int scalar)
    {
        var map = _tables.Read("cmap").From(_start).Take(_length);
        var glyph = _isFull ? FindInGroups(map, (uint)scalar) : FindInSegments(map, (uint)scalar);
        return glyph < _glyphCount ? (int)glyph : 0;
    }

    /// <summary>
    /// Gets the glyph for a character with a variation selector, or zero if the font has no entry for the pair. An entry
    /// can say that the ordinary glyph of the character is the right one.
    /// </summary>
    public int GetPairGlyphId(int scalar, int selector)
    {
        if (_pairs == 0)
        {
            return 0;
        }

        // Format 14: rows of 11 bytes in order, each with a selector and the places of two lists.
        var map = _tables.Read("cmap").From(_pairs);
        var row = Find(map, 10, 11, map.UInt32(6), (uint)selector);
        if (row < 0 || UInt24(map, row) != selector)
        {
            return 0;
        }

        // The first list has ranges of 4 bytes that keep their ordinary glyph: a first character and how many follow it.
        var ordinary = map.UInt32(row + 3);
        if (ordinary != 0)
        {
            var list = map.From(ordinary);
            var range = Find(list, 4, 4, list.UInt32(0), (uint)scalar);
            if (range >= 0 && scalar <= UInt24(list, range) + list.Byte(range + 3))
            {
                return GetGlyphId(scalar);
            }
        }

        // The second has a character and its glyph, in 5 bytes.
        var special = map.UInt32(row + 7);
        if (special != 0)
        {
            var list = map.From(special);
            var entry = Find(list, 4, 5, list.UInt32(0), (uint)scalar);
            if (entry >= 0 && UInt24(list, entry) == scalar)
            {
                var glyph = list.UInt16(entry + 3);
                return glyph < _glyphCount ? glyph : 0;
            }
        }

        return 0;
    }

    // Checks the sizes of all lists, so that no later lookup can fail.
    private static void CheckPairs(FontSpan map)
    {
        var count = map.UInt32(6);
        map.Require(10 + (11L * count));
        for (var i = 0; i < count; i++)
        {
            var row = 10 + (11 * i);
            CheckList(map, map.UInt32(row + 3), 4);
            CheckList(map, map.UInt32(row + 7), 5);
        }
    }

    private static void CheckList(FontSpan map, uint start, long size)
    {
        if (start != 0)
        {
            var list = map.From(start);
            list.Require(4 + (size * list.UInt32(0)));
        }
    }

    // Finds the last row whose first three bytes are at most a value, or -1. Checking the sizes made sure that they fit.
    private static int Find(FontSpan rows, int start, int size, uint count, uint value)
    {
        var low = 0;
        var high = (int)count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (UInt24(rows, start + (size * middle)) <= value)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low == 0 ? -1 : start + (size * (low - 1));
    }

    private static int UInt24(FontSpan span, int at)
    {
        return (span.UInt16(at) << 8) | span.Byte(at + 2);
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

        var size = map.UInt16(6) & ~1;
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

        // The distance counts from its own place in the array. The last segment of some fonts, for U+FFFF, has the
        // distance 0xFFFF or another one past the end of the map. Both mean no glyph.
        var glyphAt = distanceAt + distance + (2 * (int)(scalar - first));
        if (glyphAt > map.Length - 2)
        {
            return 0;
        }

        uint glyph = map.UInt16(glyphAt);
        return glyph == 0 ? 0 : (glyph + delta) & 0xFFFF;
    }
}
