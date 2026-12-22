// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Research adapter for one pinned revision and trusted static test faces only.
// The compatibility types are compiled into the experiment, never into the public library.
using System.Buffers.Binary;
using System.Text;
using OpenFontSharp;
using SharpAstro.Fonts.IO;
using SharpAstro.Fonts.Shaping;
using SharpAstro.Fonts.Shaping.Otl;
using SharpAstro.Fonts.Tables.Hmtx;

namespace HybridTrial
{
    public readonly record struct Glyph(uint Id, int Cluster, int Advance, int X, int Y);
    public sealed record Result(string SubstitutionSystem, string PositioningSystem, Glyph[] Glyphs);

    internal readonly record struct Key(Tag Script, ShapeDirection Direction, Tag Language, string Overrides);

    public sealed class Face
    {
        private readonly Typeface _face;
        private readonly Dictionary<Key, ShapingFont> _plans = new();
        private readonly Lock _gate = new();

        internal LayoutTable? Substitutions { get; }
        internal LayoutTable? Positions { get; }
        internal GdefTable Definitions { get; }
        internal HmtxTable Hmtx { get; }
        internal uint GetGlyphId(uint scalar) => _face.GetGlyphIndex(checked((int)scalar));
        internal int CachedPlans { get { lock (_gate) return _plans.Count; } }

        public Face(byte[] input)
        {
            // Own one snapshot. Parsed layout tables can retain slices after this constructor exits.
            byte[] bytes = input.ToArray();
            if (bytes.Length < 12 || BinaryPrimitives.ReadUInt32BigEndian(bytes) != 0x00010000)
                throw new NotSupportedException("Expected a static TrueType sfnt.");
            int count = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(4));
            var tables = new Dictionary<uint, ReadOnlyMemory<byte>>();
            for (int i = 0; i < count; i++)
            {
                var row = bytes.AsSpan(12 + 16 * i, 16);
                int start = BinaryPrimitives.ReadInt32BigEndian(row[8..]);
                int length = BinaryPrimitives.ReadInt32BigEndian(row[12..]);
                tables.Add(BinaryPrimitives.ReadUInt32BigEndian(row), bytes.AsMemory(start, length));
            }
            bool Has(string tag) => tables.ContainsKey(Tag.Parse(tag).Value);
            if (!Has("glyf") || !Has("loca") || Has("fvar") || Has("SVG ") || Has("CBDT") || Has("sbix"))
                throw new NotSupportedException("Expected a static outline face without embedded images.");

            using var stream = new MemoryStream(bytes, writable: false);
            _face = new OpenFontReader().ReadWithOptions(stream, new FontReadOptions
            {
                CharacterMapMode = CharacterMapMode.Unicode,
                AlignCompositePoints = true,
                RetainOriginalFontData = false,
                SkipTableGroups = FontTableGroups.AdvancedLayout
            }) ?? throw new InvalidDataException("Unreadable face.");
            Hmtx = new HmtxTable(_face);

            LayoutTable? ReadLayout(string tag, int extension, int max)
            {
                if (!tables.TryGetValue(Tag.Parse(tag).Value, out var slice)) return null;
                return LayoutTable.Parse(slice, checked((ushort)extension), checked((ushort)max))
                    ?? throw new InvalidDataException(tag);
            }
            Substitutions = ReadLayout("GSUB", 7, 8);
            Positions = ReadLayout("GPOS", 9, 9);
            Definitions = tables.TryGetValue(Tag.Parse("GDEF").Value, out var gdef)
                ? GdefTable.Parse(gdef.Span) : GdefTable.Empty;
        }

        // A small, explicit mapping for the fixtures. A complete BCP 47 resolver is separate work.
        private static Tag Language(string language) => language.ToLowerInvariant() switch
        {
            "und" => default,
            "sr" or "sr-cyrl" => new Tag("SRB "),
            "mk" => new Tag("MKD "),
            "ro" => new Tag("ROM "),
            "ur" => new Tag("URD "),
            "tr" => new Tag("TRK "),
            "es" => new Tag("ESP "),
            _ => throw new NotSupportedException(language)
        };

        private static string Canonical(string[] requests)
        {
            var options = new SortedDictionary<string, bool>(StringComparer.Ordinal);
            foreach (string request in requests)
            {
                if (request.Length != 6 || request[4] != '=' || request[5] is not ('0' or '1'))
                    throw new ArgumentException(request);
                var tag = request[..4];
                if (tag is not ("kern" or "liga" or "locl" or "clig" or "calt" or "dlig" or "onum"
                    or "lnum" or "pnum" or "tnum" or "zero" or "smcp" or "sups" or "subs"))
                    throw new NotSupportedException(tag);
                bool value = request[5] == '1';
                if (options.TryGetValue(tag, out bool previous) && value != previous)
                    throw new ArgumentException(request);
                options[tag] = value;
            }
            bool Both(string a, string b) => options.GetValueOrDefault(a) && options.GetValueOrDefault(b);
            if (Both("pnum", "tnum") || Both("lnum", "onum") || Both("sups", "subs"))
                throw new ArgumentException("Conflicting features.");
            return string.Join(',', options.Select(p => p.Key + (p.Value ? "=1" : "=0")));
        }

        public Result Shape(string text, string script, string language, bool rtl, params string[] requests)
        {
            if (script is not ("latn" or "grek" or "cyrl" or "arab" or "hebr"))
                throw new NotSupportedException(script);
            if (!System.Text.Unicode.Utf16.IsValid(text)) throw new ArgumentException(nameof(text));
            var direction = rtl ? ShapeDirection.RightToLeft : ShapeDirection.LeftToRight;
            var key = new Key(Tag.Parse(script), direction, Language(language), Canonical(requests));
            ShapingFont run;
            lock (_gate)
            {
                if (!_plans.TryGetValue(key, out run!))
                {
                    run = new ShapingFont(this, key);
                    if (_plans.Count < 64) _plans.Add(key, run);
                }
            }
            var buffer = new ShapeBuffer { Direction = direction };
            buffer.AddText(text);
            Shaper.Shape(run, buffer, key.Script);
            var result = new Glyph[buffer.Length];
            for (int i = 0; i < result.Length; i++)
            {
                uint id = buffer.GlyphIds[i];
                result[i] = new Glyph(id, buffer.Clusters[i], Hmtx.GetAdvanceWidth(id) + buffer.XAdvanceDeltas[i],
                    buffer.XOffsets[i], buffer.YOffsets[i]);
            }
            return new Result(run.Plan.SubstitutionSystem, run.Plan.PositioningSystem, result);
        }
    }
}

namespace SharpAstro.Fonts.Tables.Hmtx
{
    internal sealed class HmtxTable(Typeface face)
    {
        internal int GetAdvanceWidth(uint id) => face.GetAdvanceWidthFromGlyphIndex(checked((ushort)id));
    }
}

namespace SharpAstro.Fonts.Shaping
{
    // Bind one immutable plan to the existing runner contract. Reuse parsed tables on the face.
    public sealed class ShapingFont
    {
        internal HybridTrial.Face Font { get; }
        internal ShapePlan Plan { get; }
        internal GdefTable Gdef => Font.Definitions;
        internal LookupRunner? GsubRunner { get; }
        internal LookupRunner? GposRunner { get; }
        private readonly HybridTrial.Key _key;

        internal ShapingFont(HybridTrial.Face face, HybridTrial.Key key)
        {
            Font = face;
            _key = key;
            Plan = new ShapePlan(face, key);
            if (face.Substitutions is { } sub) GsubRunner = new LookupRunner(this, sub, true);
            if (face.Positions is { } pos) GposRunner = new LookupRunner(this, pos, false);
        }

        internal ShapePlan GetPlan(Tag script, ShapeDirection direction) =>
            script == _key.Script && direction == _key.Direction ? Plan : throw new InvalidOperationException();
    }
}
