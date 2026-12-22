// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Research client for the two pinned static fonts. See typography-shaping-comparison.md.
// Define OPEN or ASTRO for the two run engines. Neither path is a general shaping implementation.
// Without REPLAY the executable accepts a font path and one or more script|text|options arguments.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
#if REPLAY
using System.Security.Cryptography;
using System.Text.Json;
#endif
using System.Buffers.Binary;
using System.Text;
using Meziantou.Framework;
#if ASTRO
using SharpAstro.Fonts;
using SharpAstro.Fonts.IO;
using SharpAstro.Fonts.Shaping;
#elif OPEN
using OpenFontSharp;
using OpenFontSharp.Tables.AdvancedLayout;
#endif

#if REPLAY
using var vectors = JsonDocument.Parse(File.ReadAllBytes(args[0]));
foreach (var font in vectors.RootElement.GetProperty("fonts").EnumerateArray())
{
    if (!font.TryGetProperty("additionalCases", out var more)) continue;
    string name = font.GetProperty("file").GetString()!;
    var data = File.ReadAllBytes(Path.Combine(args[1], name));
    if (Convert.ToHexString(SHA256.HashData(data)) != font.GetProperty("sha256").GetString())
        throw new InvalidDataException(name);

    var samples = font.GetProperty("cases").EnumerateArray().Concat(more.EnumerateArray()).ToArray();
#if OPEN
    string[] modes = ["", "N", "NM", "controls"];
#else
    string[] modes = ["", "N"];
#endif
    foreach (string mode in modes)
    {
        var inputs = new List<string>();
        var expected = new List<string>();
        foreach (var sample in samples)
        {
            string? feature = sample.TryGetProperty("features", out var features) && features.GetArrayLength() != 0
                ? features[0].GetString() : null;
            if ((mode == "controls") != (feature != null)) continue;
            string options = feature switch
            {
                null => mode,
                "kern=0" => "K",
                "liga=0" => "L",
                _ => throw new NotSupportedException(feature)
            };
            inputs.Add(string.Join("|", sample.GetProperty("script").GetString(), sample.GetProperty("text").GetString(), options));
            expected.Add(string.Join(" ", sample.GetProperty("glyphs").EnumerateArray()
                .Select(row => string.Join(",", row.EnumerateArray().Select(n => n.GetInt32())))));
        }
        var actual = Measure(data, inputs);
        int matches = 0;
        for (int i = 0; i < expected.Count; i++)
            if (actual[i].Glyphs == expected[i]) matches++;
        Console.WriteLine($"{name} {(mode == "" ? "raw" : mode)} {matches}/{expected.Count}");
    }
}
#else
foreach (var result in Measure(File.ReadAllBytes(args[0]), args.Skip(1)))
    Console.WriteLine($"{result.Points} {result.Glyphs}");
#endif

// The source starts reported here assume that each transformed grapheme keeps its original start.
// A real text engine also needs full source ranges, including component boundaries after substitution.
static List<(int Points, string Glyphs)> Measure(byte[] bytes, IEnumerable<string> inputs)
{
    var runs = new List<(int, string)>();
#if ASTRO
    var face = OpenTypeFont.Load(bytes);
    var shaper = ShapingFont.Create(face);
    var buffer = new ShapeBuffer();
#elif OPEN
    var face = new OpenFontReader().ReadWithOptions(new MemoryStream(bytes), new FontReadOptions
    {
        CharacterMapMode = CharacterMapMode.Unicode,
        RetainOriginalFontData = false,
        AlignCompositePoints = true
    })!;
    var buffer = new Run(face);
#endif
    foreach (string arg in inputs)
    {
        var parts = arg.Split('|');
        string script = parts[0], text = parts[1], options = parts[2];
        if (script is not ("latn" or "grek")) throw new NotSupportedException(script);
        var input = new StringBuilder();
        var starts = new List<int>();
        foreach (var range in Unicode.EnumerateGraphemeClusters(text.AsSpan()))
        {
            var slice = text[range];
            if (options.Contains('N')) slice = UnicodeNormalization.Normalize(slice, NormalizationForm.FormC);
            input.Append(slice);
            for (int j = 0; j < slice.Length; j++) starts.Add(range.Start.Value);
        }
        string s = input.ToString();
        var result = new List<string>();
        int points = 0;
#if ASTRO
        if (options.Any(c => c != 'N')) throw new NotSupportedException(options);
        buffer.Clear();
        buffer.Direction = ShapeDirection.LeftToRight;
        buffer.AddText(s);
        Shaper.Shape(shaper, buffer, Tag.Parse(script));
        for (int i = 0; i < buffer.Length; i++)
        {
            var g = buffer.GlyphIds[i];
            int adv = face.Hmtx!.GetAdvanceWidth(g) + buffer.XAdvanceDeltas[i];
            points += face.LoadGlyphOutline(g).PointCount;
            result.Add($"{g},{starts[buffer.Clusters[i]]},{adv},{buffer.XOffsets[i]},{buffer.YOffsets[i]}");
        }
#elif OPEN
        buffer.Shape(s, starts, script, options);
        foreach (var g in buffer.Slots)
        {
            points += face.GetGlyph(g.Id).GlyphPoints?.Length ?? 0;
            result.Add($"{g.Id},{g.Start},{g.Advance},{g.X},{g.Y}");
        }
#else
        points = bytes.Length + starts.Count + s.Length + script.Length;
#endif
        runs.Add((points, string.Join(" ", result)));
    }
    return runs;
}

#if OPEN
sealed class Run(Typeface face) : IGlyphIndexList, IGlyphPositions
{
    internal sealed class Slot(ushort id, int start)
    {
        public ushort Id = id;
        public int Start = start;
        public int Advance, X, Y;
    }
    public List<Slot> Slots { get; } = new();
    public int Count => Slots.Count;
    public ushort this[int i] => Slots[i].Id;
    public void Replace(int i, ushort g) => Slots[i].Id = g;
    public void Replace(int i, int n, ushort g)
    {
        Slots[i].Id = g;
        Slots.RemoveRange(i + 1, n - 1);
    }
    public void Replace(int i, ushort[] ids)
    {
        int start = Slots[i].Start;
        Slots.RemoveAt(i);
        foreach (ushort id in ids) Slots.Insert(i++, new Slot(id, start));
    }
    public GlyphClassKind GetGlyphClassKind(int i) => face.GetGlyph(this[i]).GlyphClass;
    public void AppendGlyphOffset(int i, short x, short y)
    {
        Slots[i].X += x;
        Slots[i].Y += y;
    }
    public void AppendGlyphAdvance(int i, short x, short y)
    {
        if (y != 0) throw new NotSupportedException();
        Slots[i].Advance += x;
    }
    public ushort GetGlyph(int i, out short advance)
    {
        advance = checked((short)Slots[i].Advance);
        return this[i];
    }
    public void GetOffset(int i, out short x, out short y)
    {
        x = checked((short)Slots[i].X);
        y = checked((short)Slots[i].Y);
    }
    public ushort GetGlyph(int i, out ushort source, out short x, out short y, out short advance)
    {
        source = checked((ushort)Slots[i].Start);
        GetOffset(i, out x, out y);
        return GetGlyph(i, out advance);
    }
    // One default language system and one stage. Retain required features and deduplicate lookups.
    static int[] Select(GlyphShapingTableEntry table, string script, string options)
    {
        uint tag = BinaryPrimitives.ReadUInt32BigEndian(Encoding.ASCII.GetBytes(script));
        var system = (table.ScriptList[tag] ?? table.ScriptList[0x44464C54])?.defaultLang;
        if (system == null) return [];
        var active = new SortedSet<int>();
        foreach (int i in system.featureIndexList.Append(system.RequiredFeatureIndex))
        {
            if (i == 65535) continue;
            var feature = table.FeatureList!.featureTables[i];
            bool selected = feature.TagName switch
            {
                "ccmp" or "locl" or "rlig" or "mark" or "mkmk" => true,
                "liga" or "clig" => !options.Contains('L'),
                "kern" => !options.Contains('K'),
                _ => false
            };
            if (selected || i == system.RequiredFeatureIndex)
                foreach (int k in feature.LookupListIndices) active.Add(k);
        }
        return active.ToArray();
    }
    // Deliberately limited to the test inputs. No general filtering, extension, context or script policy.
    public void Shape(string s, List<int> starts, string script, string options)
    {
        Slots.Clear();
        int offset = 0;
        foreach (Rune r in s.EnumerateRunes())
        {
            Slots.Add(new Slot(face.GetGlyphIndex(r.Value), starts[offset]));
            offset += r.Utf16SequenceLength;
        }
        if (face.GSUBTable is {} sub)
        foreach (int k in Select(sub, script, options))
        {
            var lookup = sub.LookupList[k];
            for (int i = 0; i < Count; i++)
            {
                int n = Count;
                if (lookup.DoSubstitutionAt(this, i, Count - i)) i += Math.Max(0, Count - n);
            }
        }
        foreach (var g in Slots) g.Advance = face.GetAdvanceWidthFromGlyphIndex(g.Id);
        if (face.GPOSTable is {} pos)
        foreach (int k in Select(pos, script, options))
        {
            var lookup = pos.LookupList[k];
            if (lookup.SubTables.Any(t => t is GPOS.UnImplementedLookupSubTable)) throw new NotSupportedException();
            if (options.Contains('M') && lookup.LookupType == 2 && lookup.lookupFlags == 8)
            {
                // A filtered view for PairPos with only IgnoreMarks set. Slot updates reach the original list.
                var visible = new Run(face);
                for (int i = 0; i < Count; i++)
                    if (GetGlyphClassKind(i) != GlyphClassKind.Mark) visible.Slots.Add(Slots[i]);
                lookup.DoGlyphPosition(visible, 0, visible.Count);
            }
            else lookup.DoGlyphPosition(this, 0, Count);
        }
    }
}
#endif
