// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Typography.Tests;

/// <summary>
/// Writes a font file with layout tables that have scripts, languages and features. The letters from A have the glyphs
/// from 1. A <see cref="MadeUpFont"/> has only lookups.
/// </summary>
internal static class LayoutFont
{
    /// <summary>Makes a font whose glyphs have no outline and the given widths.</summary>
    public static TrueTypeFile Create(params int[] advances)
    {
        var file = new TrueTypeFile([.. advances.Select(_ => Array.Empty<byte>())]);
        file.Tables["hmtx"] = TrueTypeFile.Words([.. advances.SelectMany<int, int>(advance => [advance, 0])]);
        file.Tables["cmap"] = TrueTypeFile.CharacterMap((3, 1, TrueTypeFile.Segments(('A', 'Z', 1))));
        return file;
    }

    /// <summary>Writes a GSUB or GPOS table.</summary>
    public static byte[] TableOf(LanguageSystem[] systems, Feature[] features, params Lookup[] lookups)
    {
        var scriptList = List(systems.GroupBy(system => system.Script).Select(script => (script.Key, ScriptOf([.. script]))));
        var featureList = List(features.Select(feature =>
            (feature.Tag, TrueTypeFile.Words([0, feature.Lookups.Length, .. feature.Lookups]))));
        var lookupList = Offsets(lookups.Select(lookup =>
            lookup.MarkSet is { } set
                ? TrueTypeFile.Words([lookup.Type, 0x10, 1, 10, set, .. lookup.Subtable])
                : TrueTypeFile.Words([lookup.Type, lookup.Flags, 1, 8, .. lookup.Subtable])));
        var scripts = 10;
        var featuresAt = scripts + scriptList.Length;
        return
        [
            .. TrueTypeFile.Words(1, 0, scripts, featuresAt, featuresAt + featureList.Length),
            .. scriptList,
            .. featureList,
            .. lookupList,
        ];
    }

    /// <summary>Substitution type 1, format 2: replaces a glyph.</summary>
    public static Lookup Replace(int glyph, int replacement)
    {
        return new(1, 2, 8, 1, replacement, 1, 1, glyph);
    }

    /// <summary>Substitution type 2: puts another glyph 1 after each glyph 1, so that running it twice gives four.</summary>
    public static Lookup DoubleOne()
    {
        return new(2, 1, 8, 1, 14, 1, 1, 1, 2, 1, 1);
    }

    /// <summary>Substitution type 2: replaces a glyph with a number of copies of it, which can be none.</summary>
    public static Lookup Expand(int glyph, int count)
    {
        return new(2, [1, 8, 1, 14, 1, 1, glyph, count, .. Enumerable.Repeat(glyph, count)]);
    }

    /// <summary>Substitution type 4: joins glyphs into one.</summary>
    public static Lookup Join(int ligature, params int[] glyphs)
    {
        return new(4, [1, 8, 1, 14, 1, 1, glyphs[0], 1, 4, ligature, glyphs.Length, .. glyphs[1..]]);
    }

    /// <summary>Substitution type 5, format 3: runs other lookups at places in a sequence of glyphs.</summary>
    public static Lookup RunAt(int[] glyphs, params (int Place, int Lookup)[] records)
    {
        var coverages = 6 + (2 * glyphs.Length) + (4 * records.Length);
        return new(5, [
            3, glyphs.Length, records.Length, .. glyphs.Select((_, i) => coverages + (6 * i)),
            .. records.SelectMany(record => new[] { record.Place, record.Lookup }),
            .. glyphs.SelectMany(glyph => new[] { 1, 1, glyph })]);
    }

    /// <summary>Substitution type 6, format 3: runs a lookup at a glyph that has other glyphs beside it.</summary>
    /// <param name="before">The glyph before it, or null for any.</param>
    /// <param name="glyph">The glyph.</param>
    /// <param name="after">The glyph after it, or null for any.</param>
    /// <param name="lookup">The lookup to run.</param>
    public static Lookup RunBeside(int? before, int glyph, int? after, int lookup)
    {
        int[] glyphs = [.. before is { } first ? [first] : Array.Empty<int>(), glyph, .. after is { } last ? [last] : Array.Empty<int>()];
        var next = 2 * (6 + glyphs.Length + 1); // The first coverage follows the numbers below.
        int[] Side(bool exists) => exists ? [1, (next += 6) - 6] : [0];
        return new(6, [
            3, .. Side(before is not null), .. Side(true), .. Side(after is not null), 1, 0, lookup,
            .. glyphs.SelectMany(covered => new[] { 1, 1, covered })]);
    }

    /// <summary>Position type 2, format 1: changes the advance of the first glyph of a pair.</summary>
    public static Lookup AddToPair(int first, int second, int change)
    {
        return new(2, 1, 12, 4, 0, 1, 18, 1, 1, first, 1, second, change);
    }

    /// <summary>Position type 6, format 1: puts a mark above another copy of it.</summary>
    /// <param name="mark">The glyph of both marks.</param>
    /// <param name="rise">How far the second one goes up.</param>
    public static Lookup StackMark(int mark, int rise)
    {
        // The offsets of the coverages and of the two lists of anchors. One coverage serves both marks.
        return new(6, 1, 12, 12, 1, 18, 30, 1, 1, mark, 1, 0, 6, 1, 0, 0, 1, 4, 1, 0, rise);
    }

    // A script has the offset of its default language system, or zero, and then a row for each named one.
    private static byte[] ScriptOf(LanguageSystem[] systems)
    {
        var named = systems.Where(system => system.Language is not null).ToArray();
        var data = new List<byte>();
        var start = 4 + (6 * named.Length);
        var rows = named.SelectMany(system => (byte[])[.. Encoding.ASCII.GetBytes(system.Language!), .. Add(system)]).ToArray();
        var ordinary = systems.SingleOrDefault(system => system.Language is null) is { } system ? Add(system) : TrueTypeFile.Words(0);
        return [.. ordinary, .. TrueTypeFile.Words(named.Length), .. rows, .. data];

        byte[] Add(LanguageSystem system)
        {
            var offset = start + data.Count;
            data.AddRange(TrueTypeFile.Words([0, system.Required ?? 0xFFFF, system.Features.Length, .. system.Features]));
            return TrueTypeFile.Words(offset);
        }
    }

    // A list of tags, each with the offset of its data.
    private static byte[] List(IEnumerable<(string Tag, byte[] Data)> items)
    {
        var all = items.ToArray();
        var offset = 2 + (6 * all.Length);
        var rows = new List<byte>(TrueTypeFile.Words(all.Length));
        foreach (var (tag, data) in all)
        {
            rows.AddRange(Encoding.ASCII.GetBytes(tag));
            rows.AddRange(TrueTypeFile.Words(offset));
            offset += data.Length;
        }

        return [.. rows, .. all.SelectMany(item => item.Data)];
    }

    private static byte[] Offsets(IEnumerable<byte[]> items)
    {
        var all = items.ToArray();
        var offset = 2 + (2 * all.Length);
        var rows = new List<byte>(TrueTypeFile.Words(all.Length));
        foreach (var data in all)
        {
            rows.AddRange(TrueTypeFile.Words(offset));
            offset += data.Length;
        }

        return [.. rows, .. all.SelectMany(item => item)];
    }

    /// <summary>A language system: its script, its language or null for the default, and places in the list of features.</summary>
    internal sealed record LanguageSystem(string Script, string? Language, int? Required, params int[] Features);

    /// <summary>A feature, and the places of its lookups.</summary>
    internal sealed record Feature(string Tag, params int[] Lookups);

    /// <summary>A lookup with one subtable, as 16-bit numbers.</summary>
    internal sealed record Lookup(int Type, params int[] Subtable)
    {
        /// <summary>The set of marks in GDEF that the lookup sees, or null to see every mark.</summary>
        public int? MarkSet { get; init; }

        /// <summary>The flags in the OpenType format, for a lookup without a set of marks. 2 skips letters.</summary>
        public int Flags { get; init; }
    }
}
