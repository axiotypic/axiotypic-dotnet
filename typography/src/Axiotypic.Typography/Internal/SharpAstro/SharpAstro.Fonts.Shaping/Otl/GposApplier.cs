// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.SharpAstro.Otl;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/GposApplier.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// GPOS positioning appliers. H1 built type 1 (single) and 2 (pair); H2 added the
/// mark-attachment types — 4 (mark-to-base), 5 (mark-to-ligature), 6 (mark-to-mark) — plus
/// <see cref="Finish"/>, the post-lookup pass that turns anchor-relative offsets into
/// on-line positions. H3 adds 3 (cursive) and 7/8 (context / chained context, via
/// <see cref="SequenceContext"/>).
///
/// <para>Attachment types (mark, cursive) record a raw offset and an attachment link
/// (<see cref="ShapeBuffer.AttachMark"/> / <see cref="ShapeBuffer.AttachCursive"/>);
/// <see cref="Finish"/> then zeroes mark advances and propagates offsets along the chain,
/// mirroring HarfBuzz's order: apply GPOS → zero mark widths → propagate attachment
/// offsets.</para>
///
/// <para>A result of false means that the subtable does not match here. A subtable that cannot be
/// read, or that needs an operation we lack, throws a <see cref="LayoutException"/>.</para>
///
/// <para>Spec: https://learn.microsoft.com/typography/opentype/spec/gpos</para>
/// </summary>
internal static class GposApplier
{
    public static bool Apply(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, int depth)
    {
        var font = runner.Font;
        return lookup.Type switch
        {
            1 => ApplySingle(subtable, buffer, ref i),
            2 => ApplyPair(lookup, subtable, font, buffer, ref i),
            3 => ApplyCursive(lookup, subtable, font, buffer, ref i),
            4 => ApplyMarkToBase(subtable, font, buffer, ref i),
            5 => ApplyMarkToLigature(subtable, font, buffer, ref i),
            6 => ApplyMarkToMark(lookup, subtable, font, buffer, ref i),
            7 => SequenceContext.ApplyContext(runner, lookup, subtable, buffer, ref i, depth),
            8 => SequenceContext.ApplyChainedContext(runner, lookup, subtable, buffer, ref i, depth),
            _ => throw LayoutException.Unsupported($"has type {lookup.Type}"),
        };
    }

    private static bool ApplySingle(ReadOnlySpan<byte> subtable, ShapeBuffer buffer, ref int i)
    {
        var r = new BigEndianReader(subtable);
        var format = r.ReadUInt16();
        if (format is not (1 or 2))
        {
            throw LayoutException.UnsupportedFormat(format);
        }

        var coverageOffset = r.ReadUInt16();
        var valueFormat = r.ReadUInt16();

        var covIdx = Coverage.IndexOf(subtable, coverageOffset, buffer.GlyphsMutable[i]);
        if (covIdx < 0)
        {
            return false;
        }

        ValueRecord value;
        if (format == 1)
        {
            value = ValueRecord.Read(ref r, valueFormat);
        }
        else
        {
            if (covIdx >= r.ReadUInt16())
            {
                throw LayoutException.MissingEntry();
            }

            r.Skip(covIdx * ValueRecord.Size(valueFormat));
            value = ValueRecord.Read(ref r, valueFormat);
        }

        buffer.AddPosition(i, value.XAdvance, value.XPlacement, value.YPlacement);
        i++;
        return true;
    }

    private static bool ApplyPair(Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapingFont font, ShapeBuffer buffer, ref int i)
    {
        var format = ReadU16(subtable, 0);

        var second = GlyphIterator.NextVisible(buffer, font.Gdef, lookup.Flags, lookup.MarkFilteringSet, i);
        if (second < 0)
        {
            return false;
        }

        var firstGlyph = buffer.GlyphsMutable[i];
        var secondGlyph = buffer.GlyphsMutable[second];

        ValueRecord v1, v2;
        ushort valueFormat2;

        if (format == 1)
        {
            if (!TryPairFormat1(subtable, firstGlyph, secondGlyph, out v1, out v2, out valueFormat2))
            {
                return false;
            }
        }
        else if (format == 2)
        {
            if (!TryPairFormat2(subtable, firstGlyph, secondGlyph, out v1, out v2, out valueFormat2))
            {
                return false;
            }
        }
        else
        {
            throw LayoutException.UnsupportedFormat(format);
        }

        buffer.AddPosition(i, v1.XAdvance, v1.XPlacement, v1.YPlacement);
        if (valueFormat2 != 0)
        {
            buffer.AddPosition(second, v2.XAdvance, v2.XPlacement, v2.YPlacement);
            i = second + 1; // both glyphs adjusted — continue past the pair
        }
        else
        {
            i = second; // second glyph may open the next pair (kerning chains)
        }
        return true;
    }

    private static bool TryPairFormat1(ReadOnlySpan<byte> subtable, uint firstGlyph, uint secondGlyph,
        out ValueRecord v1, out ValueRecord v2, out ushort valueFormat2)
    {
        v1 = default;
        v2 = default;
        valueFormat2 = 0;

        var r = new BigEndianReader(subtable);
        r.Skip(2); // format
        var coverageOffset = r.ReadUInt16();
        var valueFormat1 = r.ReadUInt16();
        valueFormat2 = r.ReadUInt16();
        var pairSetCount = r.ReadUInt16();

        var covIdx = Coverage.IndexOf(subtable, coverageOffset, firstGlyph);
        if (covIdx < 0)
        {
            return false;
        }

        if (covIdx >= pairSetCount)
        {
            throw LayoutException.MissingEntry();
        }

        var pairSetOffset = ReadU16(subtable, 10 + covIdx * 2);
        if (pairSetOffset == 0)
        {
            return false;
        }

        var setBase = BigEndianReader.From(subtable, pairSetOffset);
        var pairValueCount = ReadU16(setBase, 0);
        var v1Size = ValueRecord.Size(valueFormat1);
        var v2Size = ValueRecord.Size(valueFormat2);
        var recordSize = 2 + v1Size + v2Size;

        // PairValueRecords are sorted by secondGlyph → binary search.
        int lo = 0, hi = pairValueCount - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) >>> 1;
            var recOffset = 2 + mid * recordSize;
            var sg = ReadU16(setBase, recOffset);
            if (secondGlyph < sg)
            {
                hi = mid - 1;
            }
            else if (secondGlyph > sg)
            {
                lo = mid + 1;
            }
            else
            {
                var vr = new BigEndianReader(setBase[(recOffset + 2)..]);
                v1 = ValueRecord.Read(ref vr, valueFormat1);
                v2 = ValueRecord.Read(ref vr, valueFormat2);
                return true;
            }
        }
        return false;
    }

    private static bool TryPairFormat2(ReadOnlySpan<byte> subtable, uint firstGlyph, uint secondGlyph,
        out ValueRecord v1, out ValueRecord v2, out ushort valueFormat2)
    {
        v1 = default;
        v2 = default;
        valueFormat2 = 0;

        var r = new BigEndianReader(subtable);
        r.Skip(2); // format
        var coverageOffset = r.ReadUInt16();
        var valueFormat1 = r.ReadUInt16();
        valueFormat2 = r.ReadUInt16();
        var classDef1Offset = r.ReadUInt16();
        var classDef2Offset = r.ReadUInt16();
        var class1Count = r.ReadUInt16();
        var class2Count = r.ReadUInt16();

        // First glyph must be covered (spec: coverage lists all first glyphs of the subtable).
        if (Coverage.IndexOf(subtable, coverageOffset, firstGlyph) < 0)
        {
            return false;
        }

        var c1 = ClassDef.ClassOf(subtable, classDef1Offset, firstGlyph);
        var c2 = ClassDef.ClassOf(subtable, classDef2Offset, secondGlyph);
        if (c1 >= class1Count || c2 >= class2Count)
        {
            throw LayoutException.MissingEntry();
        }

        var v1Size = ValueRecord.Size(valueFormat1);
        var v2Size = ValueRecord.Size(valueFormat2);
        var cellSize = v1Size + v2Size;
        // Class1Records start at the 16-byte header; cell (c1,c2) is a flat index.
        var cellOffset = 16 + ((long)c1 * class2Count + c2) * cellSize;
        var vr = new BigEndianReader(BigEndianReader.From(subtable, (int)Math.Min(cellOffset, int.MaxValue)));
        v1 = ValueRecord.Read(ref vr, valueFormat1);
        v2 = ValueRecord.Read(ref vr, valueFormat2);
        return true;
    }

    /// <summary>
    /// Type 3 — cursive attachment (CursivePosFormat1). Aligns the current glyph's exit
    /// anchor with the next glyph's entry anchor: the main-stream (advance) adjustment is
    /// applied in place (by buffer direction), and the cross-stream (y) attachment chains
    /// through <see cref="ShapeBuffer.AttachCursive"/> — which glyph moves is set by the
    /// lookup's RIGHT_TO_LEFT flag. Mainly a connecting-script (Arabic) feature; no DejaVu
    /// fixture exercises it, so it's unit-tested here and validated end-to-end at H4.
    /// </summary>
    private static bool ApplyCursive(Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapingFont font, ShapeBuffer buffer, ref int i)
    {
        RequireFormat1(subtable);

        var hmtx = font.Metrics;
        if (hmtx is null)
        {
            return false;
        }

        var entryExitCount = ReadU16(subtable, 4);
        var covOffset = ReadU16(subtable, 2);

        var curIdx = Coverage.IndexOf(subtable, covOffset, buffer.GlyphsMutable[i]);
        if (curIdx < 0)
        {
            return false;
        }

        if (curIdx >= entryExitCount)
        {
            throw LayoutException.MissingEntry();
        }
        // EntryExitRecord = entryAnchorOffset(2), exitAnchorOffset(2); we need cur's exit.
        if (!Anchor.TryGet(subtable, ReadU16(subtable, 6 + curIdx * 4 + 2), out var exitX, out var exitY))
        {
            return false;
        }

        var next = GlyphIterator.NextVisible(buffer, font.Gdef, lookup.Flags, lookup.MarkFilteringSet, i);
        if (next < 0)
        {
            return false;
        }

        var nextIdx = Coverage.IndexOf(subtable, covOffset, buffer.GlyphsMutable[next]);
        if (nextIdx < 0)
        {
            return false;
        }

        if (nextIdx >= entryExitCount)
        {
            throw LayoutException.MissingEntry();
        }

        if (!Anchor.TryGet(subtable, ReadU16(subtable, 6 + nextIdx * 4), out var entryX, out var entryY))
        {
            return false;
        }

        var xo = buffer.XOffsetsMutable;
        var adv = buffer.AdvDeltasMutable;

        // Main-stream (x-advance) adjustment, by buffer direction. Advances are stored as
        // deltas, so setting an absolute advance A means delta = A − hmtx advance.
        if (buffer.Direction == ShapeDirection.LeftToRight)
        {
            adv[i] = exitX + xo[i] - hmtx.GetAdvanceWidth(buffer.GlyphsMutable[i]);
            var d = entryX + xo[next];
            adv[next] -= d;
            xo[next] -= d;
        }
        else
        {
            var d = exitX + xo[i];
            adv[i] -= d;
            xo[i] -= d;
            adv[next] = entryX + xo[next] - hmtx.GetAdvanceWidth(buffer.GlyphsMutable[next]);
        }

        // Cross-stream (y) attachment: the RIGHT_TO_LEFT flag decides which glyph moves
        // (HarfBuzz roots the other and attaches this one to it).
        var yDiff = entryY - exitY;
        if ((lookup.Flags & LookupFlags.RightToLeft) != 0)
        {
            buffer.AttachCursive(i, next, yDiff);      // child = cur, parent = next
        }
        else
        {
            buffer.AttachCursive(next, i, -yDiff);     // child = next, parent = cur
        }

        i++;
        return true;
    }

    // ---- Mark attachment (types 4/5/6) -----------------------------------------------
    // All three share a 12-byte MarkXxxPosFormat1 header:
    //   format(2), markCoverage(2), <base|lig|mark2>Coverage(2),
    //   markClassCount(2), markArray(2), <base|lig|mark2>Array(2).

    /// <summary>Type 4 — attach the current mark to the nearest preceding base glyph.</summary>
    private static bool ApplyMarkToBase(ReadOnlySpan<byte> subtable,
        ShapingFont font, ShapeBuffer buffer, ref int i)
    {
        RequireFormat1(subtable);
        var markCoverageOffset = ReadU16(subtable, 2);
        var baseCoverageOffset = ReadU16(subtable, 4);
        var markClassCount = ReadU16(subtable, 6);
        var markArrayOffset = ReadU16(subtable, 8);
        var baseArrayOffset = ReadU16(subtable, 10);

        var markIdx = Coverage.IndexOf(subtable, markCoverageOffset, buffer.GlyphsMutable[i]);
        if (markIdx < 0)
        {
            return false;
        }

        // HarfBuzz forces IgnoreMarks for the base search regardless of the lookup's flags.
        var basePos = buffer.PreviousUnmarked(i);
        if (basePos < 0)
        {
            return false;
        }

        var baseIdx = Coverage.IndexOf(subtable, baseCoverageOffset, buffer.GlyphsMutable[basePos]);
        if (baseIdx < 0)
        {
            return false;
        }

        if (!TryReadMark(subtable, markArrayOffset, markIdx, markClassCount, out var markClass, out var mx, out var my))
        {
            return false;
        }

        if (!TryReadAnchorMatrix(subtable, baseArrayOffset, baseIdx, markClass, markClassCount, out var bx, out var by))
        {
            return false;
        }

        buffer.AttachMark(i, basePos, bx - mx, by - my);
        i++;
        return true;
    }

    /// <summary>
    /// Type 5 — attach the current mark to a preceding ligature. Which ligature component
    /// the mark belongs to needs per-glyph ligature-component tracking (arrives with the
    /// H4 shapers); until then we attach to the last component, HarfBuzz's fallback when a
    /// mark carries no component index.
    /// </summary>
    private static bool ApplyMarkToLigature(ReadOnlySpan<byte> subtable,
        ShapingFont font, ShapeBuffer buffer, ref int i)
    {
        RequireFormat1(subtable);
        var markCoverageOffset = ReadU16(subtable, 2);
        var ligCoverageOffset = ReadU16(subtable, 4);
        var markClassCount = ReadU16(subtable, 6);
        var markArrayOffset = ReadU16(subtable, 8);
        var ligArrayOffset = ReadU16(subtable, 10);

        var markIdx = Coverage.IndexOf(subtable, markCoverageOffset, buffer.GlyphsMutable[i]);
        if (markIdx < 0)
        {
            return false;
        }

        var ligPos = buffer.PreviousUnmarked(i);
        if (ligPos < 0)
        {
            return false;
        }

        var ligIdx = Coverage.IndexOf(subtable, ligCoverageOffset, buffer.GlyphsMutable[ligPos]);
        if (ligIdx < 0)
        {
            return false;
        }

        if (!TryReadMark(subtable, markArrayOffset, markIdx, markClassCount, out var markClass, out var mx, out var my))
        {
            return false;
        }

        if (!TryReadLigatureAnchor(subtable, ligArrayOffset, ligIdx, markClass, markClassCount, out var bx, out var by))
        {
            return false;
        }

        buffer.AttachMark(i, ligPos, bx - mx, by - my);
        i++;
        return true;
    }

    /// <summary>Type 6 — attach the current mark to the preceding mark (mark stacking).</summary>
    private static bool ApplyMarkToMark(Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapingFont font, ShapeBuffer buffer, ref int i)
    {
        RequireFormat1(subtable);
        var mark1CoverageOffset = ReadU16(subtable, 2);
        var mark2CoverageOffset = ReadU16(subtable, 4);
        var markClassCount = ReadU16(subtable, 6);
        var mark1ArrayOffset = ReadU16(subtable, 8);
        var mark2ArrayOffset = ReadU16(subtable, 10);

        var mark1Idx = Coverage.IndexOf(subtable, mark1CoverageOffset, buffer.GlyphsMutable[i]);
        if (mark1Idx < 0)
        {
            return false;
        }

        // The mark below must be the glyph just before this one, apart from marks that the lookup filters out. HarfBuzz
        // clears all three flags too. Skipping a letter would stack the mark on one that belongs to an earlier letter.
        var prevFlags = lookup.Flags
            & ~(LookupFlags.IgnoreBaseGlyphs | LookupFlags.IgnoreLigatures | LookupFlags.IgnoreMarks);
        var prev = GlyphIterator.PrevVisible(buffer, font.Gdef, prevFlags, lookup.MarkFilteringSet, i);
        if (prev < 0 || (GlyphClass)buffer.ClassesMutable[prev] != GlyphClass.Mark)
        {
            return false;
        }

        var mark2Idx = Coverage.IndexOf(subtable, mark2CoverageOffset, buffer.GlyphsMutable[prev]);
        if (mark2Idx < 0)
        {
            return false;
        }

        if (!TryReadMark(subtable, mark1ArrayOffset, mark1Idx, markClassCount, out var markClass, out var mx, out var my))
        {
            return false;
        }
        // Mark2Array is an anchor matrix [mark2Count][markClassCount], same shape as BaseArray.
        if (!TryReadAnchorMatrix(subtable, mark2ArrayOffset, mark2Idx, markClass, markClassCount, out var bx, out var by))
        {
            return false;
        }

        buffer.AttachMark(i, prev, bx - mx, by - my);
        i++;
        return true;
    }

    /// <summary>Read a MarkArray record: the mark's class and anchor. False if there is no
    /// anchor, which means "no attachment".</summary>
    private static bool TryReadMark(ReadOnlySpan<byte> subtable, int markArrayOffset, int markIndex,
        ushort markClassCount, out int markClass, out short x, out short y)
    {
        markClass = 0;
        x = 0;
        y = 0;
        var markArray = BigEndianReader.From(subtable, markArrayOffset);
        var markCount = ReadU16(markArray, 0);
        if ((uint)markIndex >= markCount)
        {
            throw LayoutException.MissingEntry();
        }

        var recOffset = 2 + markIndex * 4; // MarkRecord = markClass(2) + markAnchorOffset(2)
        markClass = ReadU16(markArray, recOffset);
        if (markClass >= markClassCount)
        {
            throw LayoutException.MissingEntry();
        }

        var anchorOffset = ReadU16(markArray, recOffset + 2);
        return Anchor.TryGet(markArray, anchorOffset, out x, out y);
    }

    /// <summary>
    /// Read an anchor from a BaseArray/Mark2Array — a matrix of <c>[count][markClassCount]</c>
    /// Offset16 anchors — at (<paramref name="rowIndex"/>, <paramref name="markClass"/>).
    /// </summary>
    private static bool TryReadAnchorMatrix(ReadOnlySpan<byte> subtable, int arrayOffset, int rowIndex,
        int markClass, ushort markClassCount, out short x, out short y)
    {
        x = 0;
        y = 0;
        var array = BigEndianReader.From(subtable, arrayOffset);
        var rowCount = ReadU16(array, 0);
        if ((uint)rowIndex >= rowCount)
        {
            throw LayoutException.MissingEntry();
        }

        var anchorOffset = ReadU16(array, AnchorPosition(rowIndex, markClass, markClassCount));
        return Anchor.TryGet(array, anchorOffset, out x, out y);
    }

    /// <summary>Read a ligature anchor (type 5): LigatureArray → LigatureAttach[ligIndex] →
    /// componentRecords[last][markClass]. Uses the last component (see <see cref="ApplyMarkToLigature"/>).</summary>
    private static bool TryReadLigatureAnchor(ReadOnlySpan<byte> subtable, int ligArrayOffset, int ligIndex,
        int markClass, ushort markClassCount, out short x, out short y)
    {
        x = 0;
        y = 0;
        var ligArray = BigEndianReader.From(subtable, ligArrayOffset);
        var ligCount = ReadU16(ligArray, 0);
        if ((uint)ligIndex >= ligCount)
        {
            throw LayoutException.MissingEntry();
        }

        var attachOffset = ReadU16(ligArray, 2 + ligIndex * 2);
        if (attachOffset == 0)
        {
            return false;
        }

        var ligAttach = BigEndianReader.From(ligArray, attachOffset);
        var componentCount = ReadU16(ligAttach, 0);
        if (componentCount == 0)
        {
            return false;
        }

        var comp = componentCount - 1; // last component (no lig-comp tracking until H4)

        var anchorOffset = ReadU16(ligAttach, AnchorPosition(comp, markClass, markClassCount));
        return Anchor.TryGet(ligAttach, anchorOffset, out x, out y);
    }

    // The largest row and class that a font can name do not fit in an int. No table is that long.
    private static int AnchorPosition(int row, int markClass, ushort markClassCount)
        => (int)Math.Min(2 + ((long)row * markClassCount + markClass) * 2, int.MaxValue);

    /// <summary>
    /// Post-lookup positioning pass (HarfBuzz's zero-mark-widths + propagate-attachment-offsets):
    /// zero the advance of every mark (by GDEF class), then resolve each attachment chain so a
    /// mark's stored anchor-relative offset becomes its on-line offset — the parent's resolved
    /// offset plus the advances of the glyphs spanning parent and mark. Runs on the buffer in
    /// logical order, before any RTL reversal.
    ///
    /// <para>The span and its sign depend on direction, exactly as in HarfBuzz: going forward the
    /// mark trails its parent, so the advances of <c>[parent, mark)</c> are subtracted; going
    /// backward the pen has not yet crossed the parent, so the advances of <c>(parent, mark]</c>
    /// are added instead. Applying the forward rule to RTL puts every attached mark out by the
    /// base glyph's full advance — for Arabic that is the dots landing under the wrong letter.</para>
    /// </summary>
    public static void Finish(ShapingFont font, ShapeBuffer buffer)
    {
        var hmtx = font.Metrics;
        var glyphs = buffer.GlyphsMutable;
        var classes = buffer.ClassesMutable;
        var advDeltas = buffer.AdvDeltasMutable;
        var xOffsets = buffer.XOffsetsMutable;
        var yOffsets = buffer.YOffsetsMutable;
        var chains = buffer.AttachChainMutable;
        var attachTypes = buffer.AttachTypeMutable;

        // 1) Zero mark advances first (so the mark propagation below never counts a mark's
        // own advance). Advances are stored as deltas → "zero" means delta = −(hmtx advance).
        if (hmtx is not null)
        {
            for (var k = 0; k < glyphs.Length; k++)
            {
                if ((GlyphClass)classes[k] == GlyphClass.Mark)
                {
                    advDeltas[k] = -hmtx.GetAdvanceWidth(glyphs[k]);
                }
            }
        }

        // An invisible character has no width either. Its kerning, if any, goes with it.
        for (var k = 0; k < glyphs.Length; k++)
        {
            if (buffer.IsInvisible(k))
            {
                advDeltas[k] = hmtx is null ? 0 : -hmtx.GetAdvanceWidth(glyphs[k]);
                xOffsets[k] = 0;
            }
        }

        // 2) Resolve attachment chains (mark and cursive) — skipped entirely when no GPOS
        // attachment was recorded (the common case: no marks/cursive), avoiding the per-glyph walk.
        if (buffer.HasAttachments)
        {
            // pens[k] is the sum of the advances before glyph k, so the advances between two glyphs are one subtraction.
            var pens = new int[glyphs.Length + 1];
            if (hmtx is not null)
            {
                for (var k = 0; k < glyphs.Length; k++)
                {
                    pens[k + 1] = pens[k] + hmtx.GetAdvanceWidth(glyphs[k]) + advDeltas[k];
                }
            }

            var path = new int[glyphs.Length + 1];
            var backward = buffer.Direction == ShapeDirection.RightToLeft;
            for (var k = 0; k < chains.Length; k++)
            {
                ResolveChain(k, pens, path, xOffsets, yOffsets, chains, attachTypes, backward);
            }
        }
    }

    // A loop and not recursion: a chain can be as long as the run, and a stack overflow ends the process.
    private static void ResolveChain(int i, ReadOnlySpan<int> pens, Span<int> path, Span<int> xOffsets, Span<int> yOffsets,
        Span<int> chains, ReadOnlySpan<byte> attachTypes, bool backward)
    {
        // Follow the links from this glyph to its last ancestor. Each glyph in the path is followed by its parent.
        var last = 0;
        path[0] = i;
        while (chains[path[last]] != 0)
        {
            var child = path[last];
            var parent = child + chains[child];
            chains[child] = 0; // each link is followed once — guards against a malformed cycle
            if ((uint)parent >= (uint)chains.Length)
            {
                break;
            }

            path[++last] = parent;
        }

        // Then place each glyph after its parent.
        for (var k = last - 1; k >= 0; k--)
        {
            FollowParent(path[k], path[k + 1], pens, xOffsets, yOffsets, attachTypes, backward);
        }
    }

    private static void FollowParent(int i, int j, ReadOnlySpan<int> pens, Span<int> xOffsets, Span<int> yOffsets,
        ReadOnlySpan<byte> attachTypes, bool backward)
    {
        if ((AttachType)attachTypes[i] == AttachType.Cursive)
        {
            // Cursive: inherit only the parent's cross-stream (y) offset — the main-stream
            // advance was already adjusted in place. The parent may sit either side of the child.
            yOffsets[i] += yOffsets[j];
            return;
        }

        // Mark: fold in the parent's offset, then account for the advances spanning parent and
        // mark. The parent precedes the mark in logical order either way; what changes is which
        // side of the pen the parent sits on (horizontal layout → y-advance 0 throughout).
        // HarfBuzz 15 adds the parent's height earlier, when a lookup attaches the mark. If the font stacks marks before it
        // places the lowest one, HarfBuzz leaves the upper mark too low. Adding it here does not depend on that order.
        xOffsets[i] += xOffsets[j];
        yOffsets[i] += yOffsets[j];
        xOffsets[i] += backward ? pens[i + 1] - pens[j + 1] : pens[j] - pens[i];
    }

    private static void RequireFormat1(ReadOnlySpan<byte> subtable)
    {
        var format = ReadU16(subtable, 0);
        if (format != 1)
        {
            throw LayoutException.UnsupportedFormat(format);
        }
    }

    private static ushort ReadU16(ReadOnlySpan<byte> data, int offset)
        => BigEndianReader.ReadUInt16At(data, offset);
}
