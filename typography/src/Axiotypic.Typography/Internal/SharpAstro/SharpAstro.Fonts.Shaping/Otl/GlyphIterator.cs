// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.SharpAstro.Otl;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/GlyphIterator.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Skip-aware traversal of a <see cref="ShapeBuffer"/> for lookup application: within
/// a lookup, glyphs its <see cref="LookupFlags"/> ignore (marks, bases, ligatures per
/// the flags + GDEF class) are invisible to sequence matching — a ligature's components
/// or a pair's second glyph are found across them. Mirrors HarfBuzz's
/// <c>hb_ot_apply_context_t::skipping_iterator_t</c>. Only class-based skipping is applied
/// here (not the per-glyph feature mask, which gates whether a lookup starts at a
/// position — HarfBuzz likewise ignores the mask for intermediate matched glyphs).
/// </summary>
internal static class GlyphIterator
{
    /// <summary>First index &gt; <paramref name="from"/> the lookup doesn't skip, or −1 if none.</summary>
    public static int Next(ShapeBuffer buffer, GdefTable gdef, LookupFlags flags, int markFilteringSet, int from)
    {
        var glyphs = buffer.GlyphsMutable;
        var classes = buffer.ClassesMutable;
        for (var k = from + 1; k < glyphs.Length; k++)
        {
            if (!flags.SkipsGlyph(gdef, glyphs[k], (GlyphClass)classes[k], markFilteringSet))
            {
                buffer.CountComparisons(k - from);
                return k;
            }
        }

        buffer.CountComparisons(glyphs.Length - from);
        return -1;
    }

    /// <summary>As <see cref="Next"/>, but also passes over invisible characters. Only for positioning.</summary>
    public static int NextVisible(ShapeBuffer buffer, GdefTable gdef, LookupFlags flags, int markFilteringSet, int from)
        => FindVisible(buffer, gdef, flags, markFilteringSet, from, backward: false);

    /// <summary>As <see cref="Prev"/>, but also passes over invisible characters. Only for positioning.</summary>
    public static int PrevVisible(ShapeBuffer buffer, GdefTable gdef, LookupFlags flags, int markFilteringSet, int from)
        => FindVisible(buffer, gdef, flags, markFilteringSet, from, backward: true);

    private static int FindVisible(
        ShapeBuffer buffer, GdefTable gdef, LookupFlags flags, int markFilteringSet, int from, bool backward)
    {
        // A lookup can start at each glyph of a long run of invisible ones, and each start would pass over the others. So
        // stop as soon as the last search has been here.
        var found = from;
        var isKnown = false;
        do
        {
            isKnown = buffer.HasInvisible && buffer.TryGetVisible(backward, found, flags, markFilteringSet, out found);
            if (!isKnown)
            {
                found = backward
                    ? Prev(buffer, gdef, flags, markFilteringSet, found)
                    : Next(buffer, gdef, flags, markFilteringSet, found);
            }
        }
        while (!isKnown && found >= 0 && buffer.CanPass(found, inContext: false));

        if (buffer.HasInvisible)
        {
            buffer.SetVisible(backward, from, flags, markFilteringSet, found);
        }

        return found;
    }

    /// <summary>Last index &lt; <paramref name="from"/> the lookup doesn't skip, or −1 if none.</summary>
    public static int Prev(ShapeBuffer buffer, GdefTable gdef, LookupFlags flags, int markFilteringSet, int from)
    {
        var glyphs = buffer.GlyphsMutable;
        var classes = buffer.ClassesMutable;
        for (var k = from - 1; k >= 0; k--)
        {
            if (!flags.SkipsGlyph(gdef, glyphs[k], (GlyphClass)classes[k], markFilteringSet))
            {
                buffer.CountComparisons(from - k);
                return k;
            }
        }

        buffer.CountComparisons(from + 1);
        return -1;
    }
}
