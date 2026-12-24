// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace Axiotypic.Typography.Tests;

/// <summary>Writes a small TrueType font from glyphs that a test describes, so that the test can damage any part of it.</summary>
internal sealed class TrueTypeFile
{
    /// <summary>Makes a font with an em of 1000 units, where every glyph is 500 wide and starts at its own xMin.</summary>
    /// <param name="glyphs">The bytes of each glyph, from <see cref="Simple"/> or <see cref="Composite"/>.</param>
    public TrueTypeFile(params byte[][] glyphs)
    {
        Tables = new(StringComparer.Ordinal)
        {
            // Only the fields that a reader needs are set: a fixed number that HarfBuzz checks, the units per em, and the
            // formats of 'loca' and 'glyf'.
            ["head"] = Words([1, 0, 0, 0, 0, 0, 0x5F0F, 0x3CF5, 0, 1000, .. new int[15], 1, 0]),
            ["maxp"] = Words([1, 0, glyphs.Length, .. new int[13]]),
            ["hhea"] = Words([1, 0, 800, -200, 90, .. new int[12], glyphs.Length]),
            ["hmtx"] = Words([.. glyphs.SelectMany<byte[], int>(glyph => [500, XMin(glyph)])]),
            ["cmap"] = CharacterMap((3, 1, Segments((0x41, 0x41, 1)))),
        };
        SetGlyphs(glyphs);
    }

    public Dictionary<string, byte[]> Tables { get; }

    /// <summary>The first four bytes of the file, which name its format.</summary>
    public uint Version { get; set; } = 0x00010000;

    public void SetGlyphs(params byte[][] glyphs)
    {
        var ends = glyphs.Aggregate(new List<int> { 0 }, (offsets, glyph) => [.. offsets, offsets[^1] + glyph.Length]);
        Tables["loca"] = Words([.. ends.SelectMany<int, int>(end => [end >> 16, end & 0xFFFF])]);
        Tables["glyf"] = [.. glyphs.SelectMany(glyph => glyph)];
    }

    public byte[] ToBytes()
    {
        var directory = new List<byte>(Words((int)(Version >> 16), (int)(Version & 0xFFFF), Tables.Count, 0, 0, 0));
        var data = new List<byte>();
        foreach (var (tag, table) in Tables)
        {
            var start = 12 + (16 * Tables.Count) + data.Count;
            directory.AddRange(Encoding.ASCII.GetBytes(tag));
            directory.AddRange(Words(0, 0, start >> 16, start & 0xFFFF, table.Length >> 16, table.Length & 0xFFFF));
            data.AddRange(table);
        }

        return [.. directory, .. data];
    }

    public FontFace Load()
    {
        using var stream = new MemoryStream(ToBytes());
        return FontFace.Load(stream);
    }

    /// <summary>Writes 16-bit numbers.</summary>
    public static byte[] Words(params int[] values)
    {
        var bytes = new byte[2 * values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2 * i), unchecked((ushort)values[i]));
        }

        return bytes;
    }

    /// <summary>Writes a glyph from its contours.</summary>
    public static byte[] Simple(params (int X, int Y, bool IsOnCurve)[][] contours)
    {
        var points = contours.SelectMany(contour => contour).ToArray();
        var ends = contours.Aggregate(new List<int>(), (all, contour) => [.. all, all.LastOrDefault(-1) + contour.Length]);

        // The flags have a byte each, and every distance from one point to the next has two.
        return
        [
            .. Words(contours.Length, points.Min(point => point.X), 0, 0, points.Max(point => point.Y)),
            .. Words([.. ends]),
            .. Words(0),
            .. points.Select(point => point.IsOnCurve ? (byte)1 : (byte)0),
            .. Words([.. points.Select((point, i) => point.X - (i == 0 ? 0 : points[i - 1].X))]),
            .. Words([.. points.Select((point, i) => point.Y - (i == 0 ? 0 : points[i - 1].Y))]),
        ];
    }

    /// <summary>Writes a glyph made from others.</summary>
    /// <param name="xMin">The left edge.</param>
    /// <param name="components">
    /// For each component the flags, the glyph, and then its arguments and scales as 16-bit numbers. All but the last get
    /// the flag that says another one follows.
    /// </param>
    public static byte[] Composite(int xMin, params int[][] components)
    {
        return
        [
            .. Words(-1, xMin, 0, 0, 0),
            .. components.SelectMany((component, i) =>
                Words([component[0] | (i < components.Length - 1 ? 0x20 : 0), .. component[1..]])),
        ];
    }

    /// <summary>Writes a 'cmap' table.</summary>
    public static byte[] CharacterMap(params (int Platform, int Encoding, byte[] Map)[] maps)
    {
        var start = 4 + (8 * maps.Length);
        var rows = new List<byte>(Words(0, maps.Length));
        foreach (var (platform, encoding, map) in maps)
        {
            rows.AddRange(Words(platform, encoding, 0, start));
            start += map.Length;
        }

        return [.. rows, .. maps.SelectMany(map => map.Map)];
    }

    /// <summary>Writes a map in format 4. It adds the last segment that the format asks for.</summary>
    public static byte[] Segments(params (int First, int Last, int Glyph)[] segments)
    {
        (int First, int Last, int Glyph)[] all = [.. segments, (0xFFFF, 0xFFFF, 0)];
        return Words(
        [
            4, 16 + (8 * all.Length), 0, 2 * all.Length, 0, 0, 0,
            .. all.Select(segment => segment.Last),
            0,
            .. all.Select(segment => segment.First),
            .. all.Select(segment => segment.Glyph - segment.First),
            .. all.Select(_ => 0),
        ]);
    }

    /// <summary>Writes a map in format 12.</summary>
    public static byte[] Groups(params (int First, int Last, int Glyph)[] groups)
    {
        return Words(
        [
            12, 0, 0, 16 + (12 * groups.Length), 0, 0, 0, groups.Length,
            .. groups.SelectMany<(int First, int Last, int Glyph), int>(group =>
                [group.First >> 16, group.First, group.Last >> 16, group.Last, group.Glyph >> 16, group.Glyph]),
        ]);
    }

    /// <summary>Writes a map in format 14, for platform 0 and encoding 5.</summary>
    /// <param name="selectors">
    /// Each variation selector, with the ranges of characters that keep their ordinary glyph and the characters that have
    /// another one.
    /// </param>
    public static byte[] Pairs(params (int Selector, (int First, int Last)[] Ordinary, (int Scalar, int Glyph)[] Special)[] selectors)
    {
        var rows = new List<byte>();
        var lists = new List<byte>();
        foreach (var (selector, ordinary, special) in selectors)
        {
            rows.AddRange([(byte)(selector >> 16), .. Words(selector)]);
            rows.AddRange(Place(ordinary.Length > 0));
            lists.AddRange(List(ordinary.Length, ordinary.SelectMany(range =>
                (byte[])[(byte)(range.First >> 16), .. Words(range.First), (byte)(range.Last - range.First)])));
            rows.AddRange(Place(special.Length > 0));
            lists.AddRange(List(special.Length, special.SelectMany(pair =>
                (byte[])[(byte)(pair.Scalar >> 16), .. Words(pair.Scalar), .. Words(pair.Glyph)])));
        }

        return [.. Words(14, 0, 10 + rows.Count + lists.Count, 0, selectors.Length), .. rows, .. lists];

        byte[] Place(bool exists)
        {
            return Words(0, exists ? 10 + (11 * selectors.Length) + lists.Count : 0);
        }

        static byte[] List(int count, IEnumerable<byte> items)
        {
            return count == 0 ? [] : [.. Words(0, count), .. items];
        }
    }

    private static int XMin(byte[] glyph)
    {
        return glyph.Length == 0 ? 0 : BinaryPrimitives.ReadInt16BigEndian(glyph.AsSpan(2));
    }
}
