// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro.IO;
using Axiotypic.Typography.Internal.SharpAstro.Otl;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Internal.SharpAstro;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Shapers/ShaperBase.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Base for the per-script shapers. Owns the shared pipeline — bracket mirroring and reversal
/// for RTL, canonical mark reordering, grapheme-cluster merging, cmap mapping, GSUB/GPOS
/// execution per the resolved <see cref="ShapePlan"/>, and the positioning-finish pass.
/// Subclasses contribute the feature set and any per-glyph mask assignment
/// (<see cref="ArabicShaper"/> for cursive joining; <see cref="DefaultShaper"/> adds nothing).
///
/// <para>There is no normalization pass: the engine reorders marks by canonical combining class,
/// but never composes/decomposes. <see cref="MappedRun"/> does that first, for the face, and also
/// decides the clusters. Reordering and merging then change nothing. They remain for text added
/// with <see cref="ShapeBuffer.AddText"/>. Shapers are stateless singletons, safe to share across
/// threads.</para>
/// </summary>
internal abstract class ShaperBase
{
    /// <summary>GSUB features this shaper enables, in mask-bit-allocation order.</summary>
    internal abstract Tag[] GsubFeatures { get; }

    /// <summary>GPOS features this shaper enables.</summary>
    internal abstract Tag[] GposFeatures { get; }

    /// <summary>GSUB features applied per-glyph (a distinct mask bit each) rather than to the
    /// whole run. Empty by default; the Arabic positional forms for <see cref="ArabicShaper"/>.</summary>
    internal virtual Tag[] PerGlyphFeatures => [];

    /// <summary>
    /// Features whose lookups see a zero-width joiner. The others pass over it, so that it lets letters join.
    /// HarfBuzz marks the same features with <c>F_MANUAL_ZWJ</c>.
    /// </summary>
    internal virtual Tag[] JoinerFeatures { get; } = [new("mark"), new("mkmk")];

    /// <summary>Shape one single-script, single-direction run in place (see <see cref="Shaper.Shape"/>).</summary>
    public void Shape(ShapingFont font, ShapePlan plan, ShapeBuffer buffer)
    {
        // Bracket mirroring is a codepoint remap on RTL runs, before cmap (HarfBuzz's mirror pass).
        if (buffer.Direction == ShapeDirection.RightToLeft)
        {
            MirrorCodepoints(buffer);
        }

        // Canonical mark ordering + grapheme-cluster merging run on codepoints, before cmap.
        // Reordering is the only "normalization" the engine does; merging gives each combining
        // mark its base's cluster (HarfBuzz cluster level 0 — the model DIR.Lib's caret assumes).
        // Both are no-ops below U+0300 (no combining marks exist there), so a run that never leaves
        // Basic Latin..Latin Extended-B skips them entirely — the common UI-text case.
        if (buffer.MaxCodepoint >= 0x300)
        {
            CanonicalReorderMarks(buffer);
            MergeGraphemeClusters(buffer);
        }

        // Per-glyph feature masks (Arabic joining) are computed on codepoints, before mapping.
        AssignMasks(font, buffer, plan);

        // The lowest invisible character is the soft hyphen.
        if (buffer.MaxCodepoint >= 0xAD)
        {
            FindInvisible(buffer);
        }

        MapToGlyphs(font, buffer);

        // Lookups run in LOGICAL order (spec); the buffer is reversed to visual order only after
        // positioning, so GSUB matching, GPOS pairs, and mark attachment see reading order.
        font.GsubRunner?.Run(plan.SubstitutionLookups, buffer);
        font.GposRunner?.Run(plan.PositioningLookups, buffer);

        // Turn mark attachments into on-line offsets and zero mark advances (still logical order).
        GposApplier.Finish(font, buffer);
        if (buffer.HasInvisible)
        {
            var blank = font.BlankGlyph;
            buffer.HideInvisible(blank, font.Metrics?.GetAdvanceWidth(blank) ?? 0);
        }

        if (buffer.Direction == ShapeDirection.RightToLeft)
        {
            buffer.Reverse();
        }
    }

    /// <summary>Assign per-glyph feature masks (default: none). Runs on codepoints, before cmap.</summary>
    protected virtual void AssignMasks(ShapingFont font, ShapeBuffer buffer, ShapePlan plan) { }

    /// <summary>Remap each codepoint to its Bidi_Mirroring_Glyph (parentheses, brackets, …) so an
    /// RTL run draws mirrored bracket pairs. A no-op for the vast majority of codepoints.</summary>
    private static void MirrorCodepoints(ShapeBuffer buffer)
    {
        var cps = buffer.GlyphsMutable; // codepoints at this point
        for (var i = 0; i < cps.Length; i++)
        {
            cps[i] = UnicodeLookup.GetMirror(cps[i]);
        }
    }

    /// <summary>
    /// Reorder each maximal run of combining marks (CCC &gt; 0) into ascending
    /// canonical-combining-class order (Unicode's canonical ordering algorithm), so below/above
    /// marks land in the deterministic order GPOS and HarfBuzz expect. A stable
    /// sort preserves the typed order of equal-CCC marks; runs are delimited by starters (CCC 0),
    /// which never move. Operates on the codepoints still in the buffer (before mapping).
    /// </summary>
    private static void CanonicalReorderMarks(ShapeBuffer buffer)
    {
        var cps = buffer.GlyphsMutable; // codepoints at this point
        var n = cps.Length;
        var i = 0;
        while (i < n)
        {
            if (UnicodeLookup.GetCombiningClass(cps[i]) == 0) { i++; continue; }
            var runEnd = i + 1;
            while (runEnd < n && UnicodeLookup.GetCombiningClass(cps[runEnd]) != 0)
            {
                runEnd++;
            }

            if (runEnd - i > 1)
            {
                SortMarks(buffer, i, runEnd - i);
            }

            i = runEnd;
        }
    }

    private static void SortMarks(ShapeBuffer buffer, int start, int count)
    {
        // The position is in the low bits, so equal classes keep their typed order.
        Span<ulong> order = count <= 32 ? stackalloc ulong[count] : new ulong[count];
        var cps = buffer.GlyphsMutable;
        for (var k = 0; k < count; k++)
        {
            order[k] = ((ulong)UnicodeLookup.GetCombiningClass(cps[start + k]) << 32) | (uint)k;
        }

        order.Sort();

        // Move each mark at most once: fill a slot from the slot that holds its mark, then fill that one in turn.
        for (var first = 0; first < count; first++)
        {
            var to = first;
            while ((int)(uint)order[to] is var from && from != first)
            {
                buffer.SwapSlots(start + to, start + from);
                order[to] = (uint)to;
                to = from;
            }

            order[to] = (uint)to;
        }
    }

    /// <summary>
    /// Find the characters that draw nothing. Lookups see them, because a font can have a rule for one, and
    /// <see cref="ShapeBuffer.HideInvisible"/> empties those that are left.
    /// </summary>
    private static void FindInvisible(ShapeBuffer buffer)
    {
        var cps = buffer.GlyphsMutable; // codepoints at this point
        for (var i = 0; i < cps.Length; i++)
        {
            var codepoint = cps[i];
            if (codepoint < 0xAD || !UnicodeLookup.IsDefaultIgnorable(codepoint))
            {
                continue;
            }

            buffer.SetInvisible(i, codepoint switch
            {
                0x200C => InvisibleKind.NonJoiner,
                0x200D => InvisibleKind.Joiner,
                // The Mongolian selectors, and the tags that spell the flag of a region.
                >= 0x180B and <= 0x180D or 0x180F or >= 0xE0020 and <= 0xE007F => InvisibleKind.Seen,
                0x034F when SeparatesMarks(cps, i) => InvisibleKind.Seen,
                _ => InvisibleKind.Ordinary,
            });
        }
    }

    /// <summary>
    /// Whether a grapheme joiner keeps two marks out of their canonical order. If it has no such effect, rules can pass it.
    /// </summary>
    private static bool SeparatesMarks(ShapeBuffer.Slots<uint> cps, int joiner)
    {
        if (joiner == 0 || joiner == cps.Length - 1)
        {
            return true; // HarfBuzz leaves a joiner at the edge of a run as it is.
        }

        // The mark before the joiner can be a part of a composed letter.
        Span<uint> parts = stackalloc uint[UnicodeLookup.MaxParts];
        var last = parts[UnicodeLookup.Decompose(cps[joiner - 1], parts) - 1];
        var next = UnicodeLookup.GetCombiningClass(cps[joiner + 1]);
        return next != 0 && UnicodeLookup.GetCombiningClass(last) > next;
    }

    /// <summary>Codepoints → glyph ids via cmap, and glyph classes for lookupFlag skipping /
    /// mark positioning. When the font has no GDEF glyph classes, the class is synthesized from
    /// the Unicode general category (marks → Mark, everything else → Base). An invisible mark, such as a variation
    /// selector, is not a mark then. A lookup that ignores marks would otherwise never see it.</summary>
    private static void MapToGlyphs(ShapingFont font, ShapeBuffer buffer)
    {
        var glyphs = buffer.GlyphsMutable;
        var classes = buffer.ClassesMutable;
        var synthesize = !font.Gdef.HasGlyphClasses;
        bool[]? paired = null;
        for (var i = 0; i < glyphs.Length; i++)
        {
            var codepoint = glyphs[i];
            var gid = 0u;
            if (buffer.HasInvisible && i + 1 < glyphs.Length && UnicodeLookup.IsVariationSelector(glyphs[i + 1]))
            {
                // One glyph stands for both characters if the font has an entry for them, as in HarfBuzz.
                gid = font.GetPairGlyphId(codepoint, glyphs[i + 1]);
                if (gid != 0)
                {
                    paired ??= new bool[glyphs.Length];
                    paired[i + 1] = true;
                }
            }

            gid = gid != 0 ? gid : font.GetGlyphId(codepoint);
            glyphs[i] = gid;
            var cls = synthesize
                ? (UnicodeLookup.IsMark(codepoint) && !buffer.IsInvisible(i) ? GlyphClass.Mark : GlyphClass.Base)
                : font.Gdef.GetGlyphClass(gid);
            classes[i] = (byte)cls;
        }

        if (paired is not null)
        {
            buffer.RemoveSlots(paired);
        }
    }

    /// <summary>
    /// Merge each combining mark's cluster into the preceding glyph's (HarfBuzz cluster level 0):
    /// a base and the marks that follow it form one grapheme and share the base's cluster, so
    /// caret/hit-testing treats "q + combining acute" as a single editing unit. Consecutive marks
    /// chain the value leftward to the base. Operates on codepoints. Marks at the start of the run have
    /// no base, so they share the earliest of their clusters, wherever sorting put it.
    /// </summary>
    private static void MergeGraphemeClusters(ShapeBuffer buffer)
    {
        var cps = buffer.GlyphsMutable; // codepoints at this point
        var clusters = buffer.ClustersMutable;
        for (var i = 1; i < cps.Length && UnicodeLookup.IsMark(cps[i - 1]); i++)
        {
            if (UnicodeLookup.IsMark(cps[i]))
            {
                clusters[0] = Math.Min(clusters[0], clusters[i]);
            }
        }

        for (var i = 1; i < cps.Length; i++)
        {
            if (UnicodeLookup.IsMark(cps[i]))
            {
                clusters[i] = clusters[i - 1];
            }
        }
    }
}
