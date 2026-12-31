// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.SharpAstro.Otl;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/GsubApplier.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Apply one GSUB subtable at a time. Forward lookups advance past their output.
/// <see cref="LookupRunner"/> walks backward for reverse chaining. After a substitution,
/// update the GDEF class so later lookups use the class of the new glyph.
///
/// <para>A result of false means that the subtable does not match here. A subtable that cannot be
/// read, or that needs an operation we lack, throws a <see cref="LayoutException"/>.</para>
///
/// <para>Spec: https://learn.microsoft.com/typography/opentype/spec/gsub</para>
/// </summary>
internal static class GsubApplier
{
    // Bound the stack buffers for matched component indices and output glyphs and classes.
    private const int MaxComponents = 16;
    private const int MaxSequence = 32;

    public static bool Apply(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, LookupStack stack)
    {
        var font = runner.Font;
        return lookup.Type switch
        {
            1 => ApplySingle(subtable, font, buffer, ref i),
            2 => ApplyMultiple(subtable, font, buffer, ref i, stack),
            3 => ApplyAlternate(subtable, font, buffer, ref i),
            4 => ApplyLigature(lookup, subtable, font, buffer, ref i, stack),
            5 => SequenceContext.ApplyContext(runner, lookup, subtable, buffer, ref i, stack),
            6 => SequenceContext.ApplyChainedContext(runner, lookup, subtable, buffer, ref i, stack),
            // The runner applies 8 (reverse chaining) back-to-front via ApplyReverseChain. It gets here only from
            // inside another lookup, where the format does not allow it.
            _ => throw LayoutException.Unsupported($"has type {lookup.Type} inside another lookup"),
        };
    }

    /// <summary>
    /// Type 8 — Reverse Chaining Contextual Single Substitution, applied at a fixed position
    /// by the runner's back-to-front pass (no <c>ref i</c> — the reverse loop steps the index).
    /// Format 1: the current glyph must be covered and the backtrack/lookahead coverage
    /// sequences must match (skip-aware); on success the glyph is replaced in place
    /// (1→1) by <c>substituteGlyphIDs[coverageIndex]</c>. It has no seqLookupRecords —
    /// unlike the forward context types, it substitutes directly.
    /// </summary>
    public static bool ApplyReverseChain(LookupRunner runner, Lookup lookup,
        ReadOnlySpan<byte> subtable, ShapeBuffer buffer, int i)
    {
        var format = ReadU16(subtable, 0);
        if (format != 1)
        {
            throw LayoutException.UnsupportedFormat(format);
        }

        var font = runner.Font;
        var covIdx = Coverage.IndexOf(subtable, ReadU16(subtable, 2), buffer.GlyphsMutable[i]);
        if (covIdx < 0)
        {
            return false;
        }

        var pos = 4;
        var backtrackCount = ReadU16(subtable, pos);
        pos += 2;
        var backtrackCovPos = pos;
        pos += backtrackCount * 2;
        var lookaheadCount = ReadU16(subtable, pos);
        pos += 2;
        var lookaheadCovPos = pos;
        pos += lookaheadCount * 2;
        var glyphCount = ReadU16(subtable, pos);
        pos += 2;
        var substitutesPos = pos;
        if (covIdx >= glyphCount)
        {
            throw LayoutException.MissingEntry();
        }

        if (!SequenceContext.MatchBackward(font, lookup, buffer, i, subtable, SequenceContext.ByCoverage, subtable, backtrackCovPos, backtrackCount)
            || !SequenceContext.MatchForward(font, lookup, buffer, i, subtable, SequenceContext.ByCoverage, subtable, lookaheadCovPos, lookaheadCount, []))
        {
            return false;
        }

        var newGid = ReadU16(subtable, substitutesPos + covIdx * 2);
        Substitute(font, buffer, i, newGid);
        return true;
    }

    private static bool ApplySingle(ReadOnlySpan<byte> subtable, ShapingFont font, ShapeBuffer buffer, ref int i)
    {
        var r = new BigEndianReader(subtable);
        var format = r.ReadUInt16();
        if (format is not (1 or 2))
        {
            throw LayoutException.UnsupportedFormat(format);
        }

        var coverageOffset = r.ReadUInt16();
        var gid = buffer.GlyphsMutable[i];
        var covIdx = Coverage.IndexOf(subtable, coverageOffset, gid);
        if (covIdx < 0)
        {
            return false;
        }

        if (format == 1)
        {
            var delta = r.ReadInt16();
            var newGid = (uint)((gid + delta) & 0xFFFF);
            Substitute(font, buffer, i, newGid);
            i++;
            return true;
        }

        var glyphCount = r.ReadUInt16();
        if (covIdx >= glyphCount)
        {
            throw LayoutException.MissingEntry();
        }

        // substituteGlyphIDs[] follows glyphCount; each is a uint16.
        r.Skip(covIdx * 2);
        var substitute = r.ReadUInt16();
        Substitute(font, buffer, i, substitute);
        i++;
        return true;
    }

    /// <summary>
    /// Type 2 — one glyph expands to a sequence (e.g. a <c>ccmp</c> decomposition). The
    /// output glyphs share the input's cluster; <c>i</c> advances past them all. A
    /// zero-length sequence deletes the glyph and leaves <c>i</c> in place. OpenType
    /// forbids empty sequences, but some fonts use them and HarfBuzz accepts them.
    /// </summary>
    private static bool ApplyMultiple(ReadOnlySpan<byte> subtable, ShapingFont font, ShapeBuffer buffer, ref int i,
        LookupStack stack)
    {
        var r = new BigEndianReader(subtable);
        var format = r.ReadUInt16();
        if (format != 1)
        {
            throw LayoutException.UnsupportedFormat(format);
        }

        var coverageOffset = r.ReadUInt16();
        var sequenceCount = r.ReadUInt16();

        var covIdx = Coverage.IndexOf(subtable, coverageOffset, buffer.GlyphsMutable[i]);
        if (covIdx < 0)
        {
            return false;
        }

        if (covIdx >= sequenceCount)
        {
            throw LayoutException.MissingEntry();
        }

        var seqOffset = ReadU16(subtable, 6 + covIdx * 2);
        if (seqOffset == 0)
        {
            return false;
        }

        var seq = BigEndianReader.From(subtable, seqOffset);
        var glyphCount = ReadU16(seq, 0);
        if (glyphCount > MaxSequence)
        {
            throw LayoutException.Unsupported($"replaces one glyph with {glyphCount}");
        }

        Span<uint> outGlyphs = stackalloc uint[glyphCount];
        Span<byte> outClasses = stackalloc byte[glyphCount];

        // Without classes in the font, the parts of a mark are marks, and those of a ligature are letters.
        var inherited = (GlyphClass)buffer.ClassesMutable[i];
        if (inherited == GlyphClass.Ligature)
        {
            inherited = GlyphClass.Base;
        }

        for (var g = 0; g < glyphCount; g++)
        {
            var gid = CheckGlyph(font, ReadU16(seq, 2 + g * 2));
            outGlyphs[g] = gid;
            outClasses[g] = (byte)(font.Gdef.FindGlyphClass(gid) ?? inherited);
        }

        buffer.ReplaceWithSequence(i, outGlyphs, outClasses);
        if (glyphCount != 1)
        {
            stack.Replace(i, glyphCount);
        }

        i += glyphCount; // deletion (glyphCount 0) leaves i on the shifted-in glyph
        return true;
    }

    /// <summary>
    /// Type 3 — replace a glyph with one of its alternates. Our feature model is on/off
    /// (no per-feature alternate-selection value — that's <c>aalt</c>/<c>ss01</c>+/<c>cv01</c>+,
    /// features outside the default plan), so we take the first alternate, which is what
    /// HarfBuzz picks for a feature enabled with value 1.
    /// </summary>
    private static bool ApplyAlternate(ReadOnlySpan<byte> subtable, ShapingFont font, ShapeBuffer buffer, ref int i)
    {
        var r = new BigEndianReader(subtable);
        var format = r.ReadUInt16();
        if (format != 1)
        {
            throw LayoutException.UnsupportedFormat(format);
        }

        var coverageOffset = r.ReadUInt16();
        var alternateSetCount = r.ReadUInt16();

        var covIdx = Coverage.IndexOf(subtable, coverageOffset, buffer.GlyphsMutable[i]);
        if (covIdx < 0)
        {
            return false;
        }

        if (covIdx >= alternateSetCount)
        {
            throw LayoutException.MissingEntry();
        }

        var setOffset = ReadU16(subtable, 6 + covIdx * 2);
        if (setOffset == 0)
        {
            return false;
        }

        var set = BigEndianReader.From(subtable, setOffset);
        var glyphCount = ReadU16(set, 0);
        if (glyphCount == 0)
        {
            return false;
        }

        var newGid = ReadU16(set, 2); // alternates[0]
        Substitute(font, buffer, i, newGid);
        i++;
        return true;
    }

    private static bool ApplyLigature(Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapingFont font, ShapeBuffer buffer, ref int i, LookupStack stack)
    {
        var r = new BigEndianReader(subtable);
        var format = r.ReadUInt16();
        if (format != 1)
        {
            throw LayoutException.UnsupportedFormat(format);
        }

        var coverageOffset = r.ReadUInt16();
        var ligatureSetCount = r.ReadUInt16();

        var covIdx = Coverage.IndexOf(subtable, coverageOffset, buffer.GlyphsMutable[i]);
        if (covIdx < 0)
        {
            return false;
        }

        if (covIdx >= ligatureSetCount)
        {
            throw LayoutException.MissingEntry();
        }

        // ligatureSetOffsets[covIdx] (relative to subtable start).
        var ligatureSetOffset = ReadU16(subtable, 6 + covIdx * 2);
        if (ligatureSetOffset == 0)
        {
            return false;
        }

        var setBase = BigEndianReader.From(subtable, ligatureSetOffset);
        var sr = new BigEndianReader(setBase);
        var ligatureCount = sr.ReadUInt16();

        Span<int> components = stackalloc int[MaxComponents];

        for (var l = 0; l < ligatureCount; l++)
        {
            buffer.Spend(1);
            var ligatureOffset = ReadU16(setBase, 2 + l * 2);
            if (ligatureOffset == 0)
            {
                continue;
            }

            var lr = new BigEndianReader(BigEndianReader.From(setBase, ligatureOffset));
            var ligatureGlyph = lr.ReadUInt16();
            var componentCount = lr.ReadUInt16();
            if (componentCount == 0)
            {
                throw LayoutException.Damaged("has a ligature of no glyphs");
            }

            if (TryMatchComponents(lookup, font, buffer, i, setBase, ligatureOffset,
                    componentCount, components, out var matchedCount))
            {
                CheckGlyph(font, ligatureGlyph);
                buffer.Ligate(components[..matchedCount], ligatureGlyph, font.Gdef.FindGlyphClass(ligatureGlyph));
                // Work backward so the remaining component positions are still valid.
                for (var c = matchedCount - 1; c > 0; c--)
                {
                    stack.Replace(components[c], 0);
                }

                i++; // one glyph now sits where the first component was
                return true;
            }
        }

        return false;
    }

    private static bool TryMatchComponents(Lookup lookup, ShapingFont font, ShapeBuffer buffer,
        int start, ReadOnlySpan<byte> setBase, int ligatureOffset, int componentCount,
        Span<int> components, out int matchedCount)
    {
        matchedCount = 0;
        components[0] = start; // first component is the coverage (current) glyph

        // componentGlyphIDs lists components 2..N (the first is implied by coverage),
        // starting at ligatureOffset + 4 (after ligatureGlyph + componentCount).
        var pos = start;
        for (var c = 1; c < componentCount; c++)
        {
            var next = GlyphIterator.Next(buffer, font.Gdef, lookup.Flags, lookup.MarkFilteringSet, pos);
            if (next < 0)
            {
                return false;
            }

            var wantPos = ligatureOffset + 4 + (c - 1) * 2;
            var wantGlyph = ReadU16(setBase, wantPos);

            // Match an explicit joiner component first. Otherwise a joiner permits a ligature across it.
            // A non-joiner deliberately blocks that match.
            while (next >= 0 && buffer.GlyphsMutable[next] != wantGlyph && buffer.Inputs[next].Control == 0x200D)
            {
                next = GlyphIterator.Next(buffer, font.Gdef, lookup.Flags, lookup.MarkFilteringSet, next);
            }

            if (next < 0 || buffer.GlyphsMutable[next] != wantGlyph)
            {
                return false;
            }

            // Marks on different letters can become neighbors when those letters join.
            if ((GlyphClass)buffer.ClassesMutable[start] == GlyphClass.Mark
                && (GlyphClass)buffer.ClassesMutable[next] == GlyphClass.Mark
                && !buffer.OnSameComponent(start, next))
            {
                return false;
            }

            // Compare past the limit too, because a ligature that does not match is not a problem.
            if (c < components.Length)
            {
                components[c] = next;
            }

            pos = next;
        }

        if (componentCount > components.Length)
        {
            throw LayoutException.Unsupported($"has a ligature of {componentCount} glyphs");
        }

        matchedCount = componentCount;
        return true;
    }

    private static void Substitute(ShapingFont font, ShapeBuffer buffer, int i, uint glyph)
        => buffer.Substitute(i, CheckGlyph(font, glyph), font.Gdef.FindGlyphClass(glyph));

    // Check each glyph when a lookup makes it. A later lookup could replace it and hide the damage.
    private static uint CheckGlyph(ShapingFont font, uint glyph)
        => glyph < font.GlyphCount ? glyph
            : throw LayoutException.Damaged($"makes glyph {glyph}, and the font has {font.GlyphCount} glyphs");

    private static ushort ReadU16(ReadOnlySpan<byte> data, int offset)
        => BigEndianReader.ReadUInt16At(data, offset);
}
