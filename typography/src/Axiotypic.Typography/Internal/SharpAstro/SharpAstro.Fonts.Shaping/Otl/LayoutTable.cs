// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.SharpAstro.Otl;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/LayoutTable.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Offsets in a layout table can share or overlap their data. Bound the number of records visited, including
/// repeated visits, because a small file can otherwise take gigabytes to expand. Each table and each visit to
/// its features has its own budget.
/// </summary>
internal sealed class LayoutBudget(string table)
{
    private int _remaining = 1_048_576;

    public void Spend(int count)
    {
        if (count > _remaining)
        {
            throw FontError.TooLarge($"Table '{table}' has too many layout records.");
        }

        _remaining -= count;
    }

    // Check both the bytes and the work before allocating an array or dictionary.
    public int ReadCount(ref BigEndianReader reader, int recordSize)
    {
        var count = reader.ReadUInt16();
        if (count * recordSize > reader.Remaining)
        {
            throw LayoutException.TooShort();
        }

        Spend(count);
        return count;
    }

    public ushort[] ReadIndices(ref BigEndianReader reader)
    {
        var indices = new ushort[ReadCount(ref reader, 2)];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = reader.ReadUInt16();
        }

        return indices;
    }
}

/// <summary>
/// One GSUB or GPOS lookup. Subtable slices extend to the end of the layout table because they can refer
/// to coverage and class data beyond the next subtable.
/// </summary>
internal sealed class Lookup
{
    public required ushort Type { get; init; }
    public required LookupFlags Flags { get; init; }
    /// <summary>GDEF MarkGlyphSets index; only meaningful when <see cref="LookupFlags.UseMarkFilteringSet"/> is set.</summary>
    public required ushort MarkFilteringSet { get; init; }
    public required ReadOnlyMemory<byte>[] Subtables { get; init; }
    /// <summary>The place of the lookup in the LookupList.</summary>
    public required int Index { get; init; }
    /// <summary>Why the lookup cannot run, or null. A font can have such a lookup and still work, if no text needs it.</summary>
    public LayoutException? Problem { get; init; }

    /// <summary>
    /// A digest of the glyphs this lookup can act on at the position where it is invoked — the
    /// union of every subtable's entry coverage (the coverage the applier probes against the
    /// current glyph before doing anything). Built once per font at parse time. The runner uses
    /// it to skip a glyph whose id can't be in any subtable's coverage, avoiding the coverage
    /// binary search and GDEF class lookup for the many non-matching positions. Conservatively
    /// saturated (matches everything) when a subtable's coverage can't be located, so the skip is
    /// always safe. See <see cref="SetDigest"/>.
    /// </summary>
    public required SetDigest Digest { get; init; }
}

/// <summary>
/// The structure GSUB and GPOS share — ScriptList (script → LangSys → feature
/// indices), FeatureList (feature tag → lookup indices), LookupList (typed,
/// flagged subtables) — parsed once per font. GSUB Extension (type 7) and GPOS
/// Extension (type 9) lookups are unwrapped at parse time: the lookup's type
/// becomes the wrapped type and the subtable slices point at the wrapped data,
/// so appliers never see the indirection.
///
/// <para>Spec: https://learn.microsoft.com/typography/opentype/spec/chapter2</para>
/// </summary>
internal sealed class LayoutTable
{
    /// <summary>(scriptTag → (langSysTag → feature index list)); the default LangSys is under <see cref="DefaultLangSysTag"/>.</summary>
    private readonly Dictionary<Tag, Dictionary<Tag, LangSys>> _scripts;
    private readonly (Tag Tag, ushort[] LookupIndices)[] _features;
    public Lookup[] Lookups { get; }

    /// <summary>Synthetic key for a script's default LangSys ('dflt' is not a registered langsys tag).</summary>
    private static readonly Tag DefaultLangSysTag = new("dflt");
    public static readonly Tag DfltScript = new("DFLT");

    private readonly record struct LangSys(ushort RequiredFeatureIndex, ushort[] FeatureIndices)
    {
        public const ushort NoRequiredFeature = 0xFFFF;
    }

    /// <summary>The tag of the table, GSUB or GPOS.</summary>
    public string Name { get; }

    private LayoutTable(string name, Dictionary<Tag, Dictionary<Tag, LangSys>> scripts,
        (Tag, ushort[])[] features, Lookup[] lookups)
    {
        Name = name;
        _scripts = scripts;
        _features = features;
        Lookups = lookups;
    }

    /// <summary>Feature tags present in the FeatureList (diagnostics/tests).</summary>
    public IEnumerable<Tag> FeatureTags => _features.Select(f => f.Tag).Distinct();

    /// <summary>Script tags present in the ScriptList (diagnostics/tests).</summary>
    public IEnumerable<Tag> ScriptTags => _scripts.Keys;

    /// <summary>
    /// Find the language system for a script and a language, and visit its features. A script that is
    /// absent falls back to 'DFLT', 'dflt' or 'latn', and a language that is absent to the script's default LangSys.
    /// The features of only one LangSys apply: a named one repeats those that it shares with the default.
    /// </summary>
    /// <param name="script">The OpenType script tag.</param>
    /// <param name="language">The OpenType language system tag, or null for the default.</param>
    /// <param name="visit">Receives the tag of each feature, its lookups and whether it is the required feature. A lookup can be
    /// absent from the table, which matters only if the feature is on.</param>
    /// <exception cref="TypographyException">The LangSys names a missing feature or references too many lookups.</exception>
    public void VisitFeatures(Tag script, Tag? language, Action<Tag, ushort[], bool> visit)
    {
        // Old fonts have a default script in small letters, or list everything under Latin. HarfBuzz looks there too.
        if (!_scripts.TryGetValue(script, out var langSystems)
            && !_scripts.TryGetValue(DfltScript, out langSystems)
            && !_scripts.TryGetValue(new("dflt"), out langSystems)
            && !_scripts.TryGetValue(new("latn"), out langSystems))
        {
            return;
        }

        if ((language is not { } named || !langSystems.TryGetValue(named, out var langSys))
            && !langSystems.TryGetValue(DefaultLangSysTag, out langSys))
        {
            return;
        }

        var budget = new LayoutBudget(Name);
        if (langSys.RequiredFeatureIndex != LangSys.NoRequiredFeature)
        {
            Visit(langSys.RequiredFeatureIndex, isRequired: true);
        }

        foreach (var index in langSys.FeatureIndices)
        {
            Visit(index, isRequired: false);
        }

        void Visit(ushort index, bool isRequired)
        {
            if (index >= _features.Length)
            {
                throw LayoutException.Damaged($"selects feature {index}, which it does not have").In($"Table '{Name}'");
            }

            var (tag, lookups) = _features[index];
            budget.Spend(lookups.Length);
            visit(tag, lookups, isRequired);
        }
    }

    /// <summary>
    /// Parse a GSUB or GPOS table. <paramref name="extensionLookupType"/> is the
    /// table's Extension lookup type (GSUB: 7, GPOS: 9); <paramref name="maxLookupType"/>
    /// bounds valid types (GSUB: 8, GPOS: 9). A lookup with a problem keeps it in
    /// <see cref="Lookup.Problem"/>, so that text that does not need the lookup still works.
    /// </summary>
    /// <exception cref="TypographyException">The lists are damaged or too large, or the version is unsupported.</exception>
    public static LayoutTable Parse(ReadOnlyMemory<byte> table,
        ushort extensionLookupType, ushort maxLookupType)
    {
        // GSUB's Extension type is 7, GPOS's is 9; that also distinguishes the tables, which the
        // digest builder needs because the context/chained types (5/6 in GSUB, 7/8 in GPOS) locate
        // their entry coverage differently than the offset-2 types they otherwise share.
        var isSubstitution = extensionLookupType == 7;
        var name = isSubstitution ? "GSUB" : "GPOS";
        try
        {
            return ParseLists(table, name, extensionLookupType, maxLookupType, isSubstitution);
        }
        catch (LayoutException problem)
        {
            throw problem.In($"Table '{name}'");
        }
    }

    private static LayoutTable ParseLists(ReadOnlyMemory<byte> table, string name,
        ushort extensionLookupType, ushort maxLookupType, bool isSubstitution)
    {
        var data = table.Span;
        var r = new BigEndianReader(data);
        var major = r.ReadUInt16();
        var minor = r.ReadUInt16();
        if (major != 1)
        {
            throw LayoutException.Unsupported($"has version {major}");
        }

        var scriptListOffset = r.ReadUInt16();
        var featureListOffset = r.ReadUInt16();
        var lookupListOffset = r.ReadUInt16();
        // Version 1.1 adds featureVariationsOffset (variable-font feature swaps) — not consumed.
        _ = minor;

        var budget = new LayoutBudget(name);
        var scripts = ParseScriptList(data, scriptListOffset, budget);
        var features = ParseFeatureList(data, featureListOffset, budget);
        var lookups = ParseLookupList(table, lookupListOffset, extensionLookupType, maxLookupType, isSubstitution, budget);
        return new LayoutTable(name, scripts, features, lookups);
    }

    private static Dictionary<Tag, Dictionary<Tag, LangSys>> ParseScriptList(
        ReadOnlySpan<byte> data, int scriptListOffset, LayoutBudget budget)
    {
        if (scriptListOffset == 0)
        {
            return [];
        }

        var scriptList = BigEndianReader.From(data, scriptListOffset);
        var r = new BigEndianReader(scriptList);
        var scriptCount = budget.ReadCount(ref r, 6);
        var scripts = new Dictionary<Tag, Dictionary<Tag, LangSys>>(scriptCount);
        for (var i = 0; i < scriptCount; i++)
        {
            var tag = r.ReadTag();
            var scriptOffset = r.ReadUInt16();
            if (scriptOffset == 0)
            {
                continue;
            }

            var script = BigEndianReader.From(scriptList, scriptOffset);
            var sr = new BigEndianReader(script);
            var defaultLangSysOffset = sr.ReadUInt16();
            var langSysCount = budget.ReadCount(ref sr, 6);

            var langSystems = new Dictionary<Tag, LangSys>(langSysCount + 1);
            if (defaultLangSysOffset > 0)
            {
                langSystems[DefaultLangSysTag] = ParseLangSys(script, defaultLangSysOffset, budget);
            }

            for (var l = 0; l < langSysCount; l++)
            {
                var lsTag = sr.ReadTag();
                var lsOffset = sr.ReadUInt16();
                if (lsOffset > 0)
                {
                    langSystems[lsTag] = ParseLangSys(script, lsOffset, budget);
                }
            }

            scripts[tag] = langSystems;
        }
        return scripts;
    }

    private static LangSys ParseLangSys(ReadOnlySpan<byte> script, int offset, LayoutBudget budget)
    {
        var r = new BigEndianReader(BigEndianReader.From(script, offset));
        r.Skip(2); // lookupOrderOffset — reserved, always 0
        var requiredFeatureIndex = r.ReadUInt16();
        return new LangSys(requiredFeatureIndex, budget.ReadIndices(ref r));
    }

    private static (Tag, ushort[])[] ParseFeatureList(ReadOnlySpan<byte> data, int featureListOffset, LayoutBudget budget)
    {
        if (featureListOffset == 0)
        {
            return [];
        }

        var featureList = BigEndianReader.From(data, featureListOffset);
        var r = new BigEndianReader(featureList);
        var featureCount = budget.ReadCount(ref r, 6);
        var features = new (Tag, ushort[])[featureCount];
        for (var i = 0; i < featureCount; i++)
        {
            var tag = r.ReadTag();
            var featureOffset = r.ReadUInt16();
            var lookups = Array.Empty<ushort>();
            if (featureOffset > 0)
            {
                var fr = new BigEndianReader(BigEndianReader.From(featureList, featureOffset));
                fr.Skip(2); // featureParamsOffset — only meaningful for ss01+/cv01+/size
                lookups = budget.ReadIndices(ref fr);
            }
            features[i] = (tag, lookups);
        }
        return features;
    }

    private static Lookup[] ParseLookupList(ReadOnlyMemory<byte> table, int lookupListOffset,
        ushort extensionLookupType, ushort maxLookupType, bool isSubstitution, LayoutBudget budget)
    {
        var data = table.Span;
        if (lookupListOffset == 0)
        {
            return [];
        }

        var r = new BigEndianReader(BigEndianReader.From(data, lookupListOffset));
        var lookupOffsets = budget.ReadIndices(ref r);
        var lookups = new Lookup[lookupOffsets.Length];
        for (var i = 0; i < lookups.Length; i++)
        {
            try
            {
                lookups[i] = ParseLookup(table, lookupListOffset + lookupOffsets[i], i,
                    extensionLookupType, maxLookupType, isSubstitution, budget);
            }
            catch (LayoutException problem)
            {
                lookups[i] = new()
                {
                    Type = 0,
                    Flags = LookupFlags.None,
                    MarkFilteringSet = 0,
                    Subtables = [],
                    Digest = default, // never consulted: the runner throws the problem first
                    Index = i,
                    Problem = problem,
                };
            }
        }
        return lookups;
    }

    private static Lookup ParseLookup(ReadOnlyMemory<byte> table, int lookupBase, int index,
        ushort extensionLookupType, ushort maxLookupType, bool isSubstitution, LayoutBudget budget)
    {
        var data = table.Span;
        var r = new BigEndianReader(BigEndianReader.From(data, lookupBase));
        var type = r.ReadUInt16();
        var flags = (LookupFlags)r.ReadUInt16();
        if (type == 0 || type > maxLookupType)
        {
            throw LayoutException.Unsupported($"has type {type}");
        }

        var subOffsets = budget.ReadIndices(ref r);

        ushort markFilteringSet = 0;
        if ((flags & LookupFlags.UseMarkFilteringSet) != 0)
        {
            markFilteringSet = r.ReadUInt16();
        }

        // Collect subtable slices, unwrapping Extension indirection. Each slice runs to the
        // end of the layout table so forward offsets inside the subtable stay in range.
        var subtables = new List<ReadOnlyMemory<byte>>(subOffsets.Length);
        var resolvedType = type;
        foreach (var subOffset in subOffsets)
        {
            var subStart = lookupBase + subOffset;
            if (subOffset == 0)
            {
                continue;
            }

            if (type == extensionLookupType)
            {
                // ExtensionSubst/ExtensionPos format 1: u16 format, u16 extensionLookupType, u32 extensionOffset
                var er = new BigEndianReader(BigEndianReader.From(data, subStart));
                var extFormat = er.ReadUInt16();
                var wrappedType = er.ReadUInt16();
                var extensionOffset = er.ReadUInt32();
                if (extFormat != 1)
                {
                    throw LayoutException.UnsupportedFormat(extFormat);
                }

                if (wrappedType == 0 || wrappedType == extensionLookupType || wrappedType > maxLookupType)
                {
                    throw LayoutException.Unsupported($"extends type {wrappedType}");
                }

                // Spec: all subtables of one Extension lookup must wrap the same type.
                if (resolvedType != extensionLookupType && wrappedType != resolvedType)
                {
                    throw LayoutException.Damaged("mixes subtables of several types");
                }

                resolvedType = wrappedType;
                if (extensionOffset != 0)
                {
                    subtables.Add(From(subStart + (long)extensionOffset));
                }
            }
            else
            {
                subtables.Add(From(subStart));
            }
        }

        var subtableArr = subtables.ToArray();
        return new Lookup
        {
            Type = resolvedType,
            Flags = flags,
            MarkFilteringSet = markFilteringSet,
            Subtables = subtableArr,
            Digest = BuildDigest(resolvedType, isSubstitution, subtableArr, budget),
            Index = index,
        };

        ReadOnlyMemory<byte> From(long start)
            => start < table.Length ? table[(int)start..] : throw LayoutException.TooShort();
    }

    /// <summary>
    /// Build the <see cref="Lookup.Digest"/>: the union of each subtable's entry coverage (the
    /// coverage the applier probes against the current glyph before it does anything). If any
    /// subtable's coverage can't be located or enumerated, the digest is saturated to match every
    /// glyph — the lookup is then never wrongly skipped, it just forgoes the optimization.
    /// </summary>
    private static SetDigest BuildDigest(ushort type, bool isSubstitution, ReadOnlyMemory<byte>[] subtables, LayoutBudget budget)
    {
        var digest = default(SetDigest);
        foreach (var subtable in subtables)
        {
            var span = subtable.Span;
            var coverageOffset = EntryCoverageOffset(type, isSubstitution, span);
            if (coverageOffset < 0 || !Coverage.AddToDigest(span, coverageOffset, ref digest, budget))
            {
                digest.SaturateAll();
                return digest;
            }
        }
        return digest;
    }

    /// <summary>
    /// The offset, within <paramref name="subtable"/>, of the coverage table that gates whether the
    /// applier acts at the current glyph — the "entry" coverage. For every GSUB type (1/2/3/4, and 8
    /// reverse-chaining) and every GPOS type (1/2/3, and the mark types 4/5/6 whose entry is the
    /// <em>mark</em> coverage) that coverage sits at offset 2. Only the contextual types differ:
    /// context (GSUB 5 / GPOS 7) and chained context (GSUB 6 / GPOS 8) formats 1 and 2 also use
    /// offset 2, but format 3 inlines its coverage array — the entry is the first input coverage.
    /// Returns −1 when the subtable is too short to classify, or has an unknown format (caller saturates the digest).
    /// </summary>
    private static int EntryCoverageOffset(ushort type, bool isSubstitution, ReadOnlySpan<byte> subtable)
    {
        if (subtable.Length < 2)
        {
            return -1;
        }

        var format = ReadU16Span(subtable, 0);
        var isContext = isSubstitution ? type == 5 : type == 7;
        var isChained = isSubstitution ? type == 6 : type == 8;
        if (!isContext && !isChained)
        {
            // A format that we do not know can have anything at offset 2. The applier must see it to report it.
            var hasFormat2 = isSubstitution ? type == 1 : type is 1 or 2;
            return (format == 1 || (format == 2 && hasFormat2)) && subtable.Length >= 4 ? ReadU16Span(subtable, 2) : -1;
        }

        if (format is 1 or 2)
        {
            return subtable.Length >= 4 ? ReadU16Span(subtable, 2) : -1;
        }

        if (format != 3)
        {
            return -1;
        }

        // An empty input has no first coverage. Reading the next field as an offset
        // could let the digest skip the rule before the matcher reports the damage.
        if (isContext)
        {
            // SequenceContextFormat3: format(2), glyphCount(2), seqLookupCount(2), coverageOffsets[].
            return subtable.Length >= 8 && ReadU16Span(subtable, 2) != 0 ? ReadU16Span(subtable, 6) : -1;
        }

        // ChainedSequenceContextFormat3: format(2), backtrackGlyphCount(2), backtrackCoverage[],
        // inputGlyphCount(2), inputCoverage[]… — the entry is inputCoverage[0].
        if (subtable.Length < 4)
        {
            return -1;
        }

        var backtrackCount = ReadU16Span(subtable, 2);
        var inputCovPos = 6 + backtrackCount * 2; // skip backtrack coverages + inputGlyphCount
        return inputCovPos + 2 <= subtable.Length && ReadU16Span(subtable, inputCovPos - 2) != 0
            ? ReadU16Span(subtable, inputCovPos) : -1;
    }

    private static ushort ReadU16Span(ReadOnlySpan<byte> b, int offset)
        => (ushort)((b[offset] << 8) | b[offset + 1]);
}
