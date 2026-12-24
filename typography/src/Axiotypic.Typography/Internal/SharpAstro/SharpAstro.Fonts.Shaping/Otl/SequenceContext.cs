// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Typography.Internal.Fonts;
using Axiotypic.Typography.Internal.Shaping;
using Axiotypic.Typography.Internal.SharpAstro.IO;

namespace Axiotypic.Typography.Internal.SharpAstro.Otl;

// Adapted from https://github.com/SharpAstro/Fonts.Lib/blob/65775137a7d716babd806a7e3e2272225644741b/src/SharpAstro.Fonts.Shaping/Otl/SequenceContext.cs
// Copyright (c) 2026 Sebastian Godelet / SharpAstro contributors. Licensed under the MIT License. See THIRD-PARTY-NOTICES.txt.

/// <summary>
/// Contextual lookups: GSUB 5 / GPOS 7 (context) and GSUB 6 / GPOS 8 (chained context).
/// The subtable layout is identical between GSUB and GPOS — only the lookup list the
/// seqLookupRecords index into differs, and the <see cref="LookupRunner"/> already knows
/// which table it's driving — so both share this matcher. A subtable matches a glyph
/// sequence (optionally with backtrack/lookahead context, all skip-aware) and then invokes
/// nested lookups at chosen positions via <see cref="LookupRunner.ApplyNested"/>.
///
/// <para>Three formats each: 1 = glyph sequences per coverage-indexed rule set, 2 = class
/// sequences per class-indexed rule set, 3 = one inline coverage array. The matchers below
/// compare the next N non-skipped glyphs forward/backward with the rule, one at a time, by
/// glyph id (fmt 1), class (fmt 2), or coverage (fmt 3).</para>
///
/// <para>Spec: OpenType Layout Common Table Formats (Sequence Context / Chained Sequence
/// Context). https://learn.microsoft.com/typography/opentype/spec/chapter2</para>
/// </summary>
internal static class SequenceContext
{
    // Input sequences longer than this are not supported (real contexts are a handful of glyphs); the
    // cap bounds the stack buffer of matched positions. The glyphs around them need no positions.
    private const int MaxSeq = 64;

    // How a rule names a glyph. Any other number is the offset of a class definition, and the rule names a class.
    internal const int ByGlyph = -1;
    internal const int ByCoverage = -2;

    // ---- Context (GSUB 5 / GPOS 7) ----------------------------------------------------

    public static bool ApplyContext(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, int depth)
        => ReadU16(subtable, 0) switch
        {
            1 => ContextFormat1(runner, lookup, subtable, buffer, ref i, depth),
            2 => ContextFormat2(runner, lookup, subtable, buffer, ref i, depth),
            3 => ContextFormat3(runner, lookup, subtable, buffer, ref i, depth),
            var format => throw LayoutException.UnsupportedFormat(format),
        };

    private static bool ContextFormat1(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, int depth)
    {
        var covIdx = Coverage.IndexOf(subtable, ReadU16(subtable, 2), buffer.GlyphsMutable[i]);
        if (covIdx < 0)
        {
            return false;
        }

        var ruleSetCount = ReadU16(subtable, 4);
        if (covIdx >= ruleSetCount)
        {
            throw LayoutException.MissingEntry();
        }

        return TryRuleSet(runner, lookup, subtable, ReadU16(subtable, 6 + covIdx * 2),
            buffer, ref i, depth, inputClassOffset: ByGlyph);
    }

    private static bool ContextFormat2(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, int depth)
    {
        if (!Coverage.Covers(subtable, ReadU16(subtable, 2), buffer.GlyphsMutable[i]))
        {
            return false;
        }
        // Span-direct class lookup — no materialized ClassDef/array per apply (see ClassDef.ClassOf).
        var classDefOffset = ReadU16(subtable, 4);
        var cls = ClassDef.ClassOf(subtable, classDefOffset, buffer.GlyphsMutable[i]);
        var ruleSetCount = ReadU16(subtable, 6);
        if (cls >= ruleSetCount)
        {
            return false;
        }

        return TryRuleSet(runner, lookup, subtable, ReadU16(subtable, 8 + cls * 2),
            buffer, ref i, depth, inputClassOffset: classDefOffset);
    }

    private static bool ContextFormat3(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, int depth)
    {
        var glyphCount = ReadU16(subtable, 2);
        var recordCount = ReadU16(subtable, 4);
        if (glyphCount == 0)
        {
            throw LayoutException.EmptySequence();
        }

        var covArrayPos = 6;
        var recordsPos = covArrayPos + glyphCount * 2;
        Span<int> inputPos = stackalloc int[MaxSeq];
        if (!MatchCoverageInput(runner, lookup, subtable, covArrayPos, glyphCount, buffer, i, inputPos, out _))
        {
            return false;
        }

        i = ApplyLookupRecords(runner, BigEndianReader.From(subtable, recordsPos), recordCount, inputPos, glyphCount, buffer, depth);
        return true;
    }

    // ---- Chained context (GSUB 6 / GPOS 8) --------------------------------------------

    public static bool ApplyChainedContext(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, int depth)
        => ReadU16(subtable, 0) switch
        {
            1 => ChainedFormat1(runner, lookup, subtable, buffer, ref i, depth),
            2 => ChainedFormat2(runner, lookup, subtable, buffer, ref i, depth),
            3 => ChainedFormat3(runner, lookup, subtable, buffer, ref i, depth),
            var format => throw LayoutException.UnsupportedFormat(format),
        };

    private static bool ChainedFormat1(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, int depth)
    {
        var covIdx = Coverage.IndexOf(subtable, ReadU16(subtable, 2), buffer.GlyphsMutable[i]);
        if (covIdx < 0)
        {
            return false;
        }

        var ruleSetCount = ReadU16(subtable, 4);
        if (covIdx >= ruleSetCount)
        {
            throw LayoutException.MissingEntry();
        }

        return TryChainedRuleSet(runner, lookup, subtable, ReadU16(subtable, 6 + covIdx * 2),
            buffer, ref i, depth, ByGlyph, ByGlyph, ByGlyph);
    }

    private static bool ChainedFormat2(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, int depth)
    {
        if (!Coverage.Covers(subtable, ReadU16(subtable, 2), buffer.GlyphsMutable[i]))
        {
            return false;
        }
        // Span-direct class offsets — no materialized ClassDef arrays per apply (see ClassDef.ClassOf).
        var backtrackClassOffset = ReadU16(subtable, 4);
        var inputClassOffset = ReadU16(subtable, 6);
        var lookaheadClassOffset = ReadU16(subtable, 8);
        var cls = ClassDef.ClassOf(subtable, inputClassOffset, buffer.GlyphsMutable[i]);
        var ruleSetCount = ReadU16(subtable, 10);
        if (cls >= ruleSetCount)
        {
            return false;
        }

        return TryChainedRuleSet(runner, lookup, subtable, ReadU16(subtable, 12 + cls * 2),
            buffer, ref i, depth, backtrackClassOffset, inputClassOffset, lookaheadClassOffset);
    }

    private static bool ChainedFormat3(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, int depth)
    {
        var font = runner.Font;
        var pos = 2;
        var backtrackCount = ReadCount(subtable, ref pos);
        var backtrackCovPos = pos;
        pos += backtrackCount * 2;
        var inputCount = ReadCount(subtable, ref pos);
        if (inputCount == 0)
        {
            throw LayoutException.EmptySequence();
        }

        var inputCovPos = pos;
        pos += inputCount * 2;
        var lookaheadCount = ReadCount(subtable, ref pos);
        var lookaheadCovPos = pos;
        pos += lookaheadCount * 2;
        var recordCount = ReadCount(subtable, ref pos);
        var recordsPos = pos;
        Span<int> inputPos = stackalloc int[MaxSeq];
        if (!MatchCoverageInput(runner, lookup, subtable, inputCovPos, inputCount, buffer, i, inputPos, out var last))
        {
            return false;
        }

        if (!MatchBackward(font, lookup, buffer, i, subtable, ByCoverage, subtable, backtrackCovPos, backtrackCount)
            || !MatchForward(font, lookup, buffer, last, subtable, ByCoverage, subtable, lookaheadCovPos, lookaheadCount))
        {
            return false;
        }

        i = ApplyLookupRecords(runner, BigEndianReader.From(subtable, recordsPos), recordCount, inputPos, inputCount, buffer, depth);
        return true;
    }

    // ---- rule-set iteration (formats 1/2) ---------------------------------------------

    private static bool TryRuleSet(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        int ruleSetOffset, ShapeBuffer buffer, ref int i, int depth, int inputClassOffset)
    {
        if (ruleSetOffset == 0)
        {
            return false;
        }

        var ruleSet = BigEndianReader.From(subtable, ruleSetOffset);
        var ruleCount = ReadU16(ruleSet, 0);
        for (var r = 0; r < ruleCount; r++)
        {
            var ruleOffset = ReadU16(ruleSet, 2 + r * 2);
            if (ruleOffset == 0)
            {
                continue;
            }

            if (TryContextRule(runner, lookup, subtable, BigEndianReader.From(ruleSet, ruleOffset), buffer, ref i, depth, inputClassOffset))
            {
                return true;
            }
        }
        return false;
    }

    // SequenceRule / ClassSequenceRule: glyphCount(2), seqLookupCount(2),
    // inputSequence[glyphCount-1] (2 each), seqLookupRecords[seqLookupCount] (4 each).
    private static bool TryContextRule(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ReadOnlySpan<byte> rule, ShapeBuffer buffer, ref int i, int depth, int inputClassOffset)
    {
        var glyphCount = ReadU16(rule, 0);
        var recordCount = ReadU16(rule, 2);
        if (glyphCount == 0)
        {
            throw LayoutException.EmptySequence();
        }

        var inputValsPos = 4;
        var recordsPos = inputValsPos + (glyphCount - 1) * 2;
        Span<int> inputPos = stackalloc int[MaxSeq];
        inputPos[0] = i;
        if (!MatchInput(runner.Font, lookup, buffer, i, subtable, inputClassOffset, rule, inputValsPos, glyphCount - 1, inputPos[1..], out _))
        {
            return false;
        }

        i = ApplyLookupRecords(runner, BigEndianReader.From(rule, recordsPos), recordCount, inputPos, glyphCount, buffer, depth);
        return true;
    }

    private static bool TryChainedRuleSet(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        int ruleSetOffset, ShapeBuffer buffer, ref int i, int depth,
        int backtrackClassOffset, int inputClassOffset, int lookaheadClassOffset)
    {
        if (ruleSetOffset == 0)
        {
            return false;
        }

        var ruleSet = BigEndianReader.From(subtable, ruleSetOffset);
        var ruleCount = ReadU16(ruleSet, 0);
        for (var r = 0; r < ruleCount; r++)
        {
            var ruleOffset = ReadU16(ruleSet, 2 + r * 2);
            if (ruleOffset == 0)
            {
                continue;
            }

            if (TryChainedRule(runner, lookup, subtable, BigEndianReader.From(ruleSet, ruleOffset),
                    buffer, ref i, depth, backtrackClassOffset, inputClassOffset, lookaheadClassOffset))
            {
                return true;
            }
        }
        return false;
    }

    // ChainedSequenceRule / ChainedClassSequenceRule: backtrackCount(2), backtrack[] (2 each),
    // inputCount(2), input[inputCount-1] (2 each), lookaheadCount(2), lookahead[] (2 each),
    // seqLookupCount(2), records[] (4 each). Backtrack is stored nearest-first.
    private static bool TryChainedRule(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ReadOnlySpan<byte> rule, ShapeBuffer buffer, ref int i, int depth,
        int backtrackClassOffset, int inputClassOffset, int lookaheadClassOffset)
    {
        var font = runner.Font;
        var pos = 0;
        var backtrackCount = ReadCount(rule, ref pos);
        var backtrackValsPos = pos;
        pos += backtrackCount * 2;
        var inputCount = ReadCount(rule, ref pos);
        if (inputCount == 0)
        {
            throw LayoutException.EmptySequence();
        }

        var inputValsPos = pos;
        pos += (inputCount - 1) * 2;
        var lookaheadCount = ReadCount(rule, ref pos);
        var lookaheadValsPos = pos;
        pos += lookaheadCount * 2;
        var recordCount = ReadCount(rule, ref pos);
        var recordsPos = pos;
        Span<int> inputPos = stackalloc int[MaxSeq];
        inputPos[0] = i;
        if (!MatchInput(font, lookup, buffer, i, subtable, inputClassOffset, rule, inputValsPos, inputCount - 1, inputPos[1..], out var last)
            || !MatchBackward(font, lookup, buffer, i, subtable, backtrackClassOffset, rule, backtrackValsPos, backtrackCount)
            || !MatchForward(font, lookup, buffer, last, subtable, lookaheadClassOffset, rule, lookaheadValsPos, lookaheadCount))
        {
            return false;
        }

        i = ApplyLookupRecords(runner, BigEndianReader.From(rule, recordsPos), recordCount, inputPos, inputCount, buffer, depth);
        return true;
    }

    // ---- shared helpers ---------------------------------------------------------------

    /// <summary>
    /// Match the input coverage array (format 3): input[0] is the current glyph at
    /// <paramref name="from"/>, the rest are matched forward (skip-aware). Fills
    /// <paramref name="inputPos"/> with the matched buffer positions that fit.
    /// </summary>
    private static bool MatchCoverageInput(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        int covArrayPos, int count, ShapeBuffer buffer, int from, Span<int> inputPos, out int last)
    {
        inputPos[0] = last = from;
        return Coverage.Covers(subtable, ReadU16(subtable, covArrayPos), buffer.GlyphsMutable[from])
            && MatchInput(runner.Font, lookup, buffer, from, subtable, ByCoverage, subtable, covArrayPos + 2, count - 1, inputPos[1..], out last);
    }

    /// <summary>Compare the glyphs after the ones that a rule changes. The parameters are those of <c>MatchInput</c>.</summary>
    internal static bool MatchForward(ShapingFont font, Lookup lookup, ShapeBuffer buffer, int from,
        ReadOnlySpan<byte> subtable, int classOffset, ReadOnlySpan<byte> rule, int valuesPos, int count)
        => MatchNext(font, lookup, buffer, from, subtable, classOffset, rule, valuesPos, count, inContext: true, [], out _);

    /// <summary>
    /// Compare the next <paramref name="count"/> non-skipped glyphs strictly after <paramref name="from"/> with the
    /// values of a rule, one at a time. A long rule then stops at the first glyph that differs, however long the text is.
    /// </summary>
    /// <param name="font">The font, for the classes that the lookup skips.</param>
    /// <param name="lookup">The lookup, for its flags.</param>
    /// <param name="buffer">The glyphs.</param>
    /// <param name="from">The position before the first one to compare.</param>
    /// <param name="subtable">The subtable, for the classes and coverages that the values refer to.</param>
    /// <param name="classOffset">How to read a value. See <see cref="MatchValue"/>.</param>
    /// <param name="rule">The data with the values.</param>
    /// <param name="valuesPos">The place of the first value in <paramref name="rule"/>.</param>
    /// <param name="count">The number of values.</param>
    /// <param name="positions">Receives the positions of the first glyphs, as many as fit.</param>
    /// <param name="last">The position of the last glyph, or <paramref name="from"/> if there are none.</param>
    private static bool MatchInput(ShapingFont font, Lookup lookup, ShapeBuffer buffer, int from,
        ReadOnlySpan<byte> subtable, int classOffset, ReadOnlySpan<byte> rule, int valuesPos, int count, Span<int> positions,
        out int last)
        => MatchNext(font, lookup, buffer, from, subtable, classOffset, rule, valuesPos, count, inContext: false, positions, out last);

    private static bool MatchNext(ShapingFont font, Lookup lookup, ShapeBuffer buffer, int from,
        ReadOnlySpan<byte> subtable, int classOffset, ReadOnlySpan<byte> rule, int valuesPos, int count, bool inContext,
        Span<int> positions, out int last)
    {
        last = from;
        for (var k = 0; k < count; k++)
        {
            var value = ReadU16(rule, valuesPos + k * 2);
            var pos = Find(font, lookup, buffer, last, subtable, classOffset, value, inContext, backward: false);
            if (pos < 0)
            {
                return false;
            }

            if (k < positions.Length)
            {
                positions[k] = pos;
            }

            last = pos;
        }
        return true;
    }

    /// <summary>Compare the non-skipped glyphs before <paramref name="from"/> with the values of a rule, nearest first.
    /// The parameters are those of <c>MatchInput</c>.</summary>
    internal static bool MatchBackward(ShapingFont font, Lookup lookup, ShapeBuffer buffer, int from,
        ReadOnlySpan<byte> subtable, int classOffset, ReadOnlySpan<byte> rule, int valuesPos, int count)
    {
        var pos = from;
        for (var k = 0; k < count; k++)
        {
            var value = ReadU16(rule, valuesPos + k * 2);
            pos = Find(font, lookup, buffer, pos, subtable, classOffset, value, inContext: true, backward: true);
            if (pos < 0)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Find the glyph that a value of a rule names, past the invisible ones that it does not name. Returns -1 if another
    /// glyph comes first, or none. The other parameters are those of <c>MatchInput</c>.
    /// </summary>
    internal static int Find(ShapingFont font, Lookup lookup, ShapeBuffer buffer, int from,
        ReadOnlySpan<byte> subtable, int classOffset, ushort value, bool inContext, bool backward)
    {
        // A rule can start at each glyph of a long run of invisible ones. Without the results of the searches before it,
        // each would pass over the rest. Normal text never has so many together, and then needs no results.
        const int LongRun = 16;
        var search = default(ShapeBuffer.Search);
        var pos = from;
        for (var passed = 0; ; passed++)
        {
            if (passed == LongRun)
            {
                search = new(lookup, classOffset == ByGlyph ? 0 : IndexOf(lookup, subtable), classOffset, value, inContext, backward);
            }

            if (passed != LongRun || !buffer.TryGetFound(search, pos, out pos))
            {
                pos = backward
                    ? GlyphIterator.Prev(buffer, font.Gdef, lookup.Flags, lookup.MarkFilteringSet, pos)
                    : GlyphIterator.Next(buffer, font.Gdef, lookup.Flags, lookup.MarkFilteringSet, pos);
            }

            var matches = pos >= 0 && MatchValue(subtable, classOffset, buffer.GlyphsMutable[pos], value);
            if (!matches && pos >= 0 && buffer.CanPass(pos, inContext))
            {
                continue;
            }

            if (passed >= LongRun)
            {
                buffer.SetFound(search, from, pos);
            }

            return matches ? pos : -1;
        }
    }

    private static int IndexOf(Lookup lookup, ReadOnlySpan<byte> subtable)
    {
        var index = 0;
        while (index < lookup.Subtables.Length && lookup.Subtables[index].Span != subtable)
        {
            index++;
        }

        return index;
    }

    /// <summary>Compare a buffer glyph with a rule value: by glyph id (<see cref="ByGlyph"/>, fmt 1), by the coverage
    /// at the offset that the value gives (<see cref="ByCoverage"/>, fmt 3), or by class (fmt 2, via the zero-alloc
    /// <see cref="ClassDef.ClassOf"/> at the subtable-relative <paramref name="classOffset"/>).</summary>
    private static bool MatchValue(ReadOnlySpan<byte> subtable, int classOffset, uint glyph, ushort expected)
        => classOffset switch
        {
            ByGlyph => glyph == expected,
            ByCoverage => Coverage.Covers(subtable, expected, glyph),
            _ => ClassDef.ClassOf(subtable, classOffset, glyph) == expected,
        };

    /// <summary>
    /// Apply the subtable's seqLookupRecords: each (sequenceIndex, lookupListIndex) runs the
    /// referenced lookup at the input glyph with that sequence index. The index counts in the sequence
    /// as the records before it left it. The first <paramref name="count"/> positions are those of the matched
    /// glyphs, which must fit, and the rest is room for new ones. Returns the position after the sequence, where matching goes on.
    /// </summary>
    private static int ApplyLookupRecords(LookupRunner runner, ReadOnlySpan<byte> records,
        int recordCount, Span<int> positions, int count, ShapeBuffer buffer, int depth)
    {
        if (count > positions.Length)
        {
            throw LayoutException.Unsupported($"depends on a sequence of {count} glyphs");
        }

        var matched = count;
        var end = positions[count - 1] + 1;
        for (var r = 0; r < recordCount; r++)
        {
            var seqIndex = ReadU16(records, r * 4);
            var lookupIndex = ReadU16(records, r * 4 + 2);
            if (seqIndex >= Math.Max(matched, count))
            {
                throw LayoutException.Damaged($"changes glyph {seqIndex} of a sequence of {matched}");
            }

            // An earlier record can have removed the glyph.
            if (seqIndex >= count || positions[seqIndex] >= buffer.Length)
            {
                continue;
            }

            var position = positions[seqIndex];
            var before = buffer.Length;
            runner.ApplyNested(lookupIndex, buffer, position, depth);
            var change = buffer.Length - before;
            end += change;
            if (end < position)
            {
                // The nested lookup also took glyphs after the sequence. As in HarfBuzz, go on at the glyph that it made.
                change += position - end;
                end = position;
            }

            count = ChangeSequence(positions, count, seqIndex + 1, change);
        }

        return end;
    }

    /// <summary>
    /// Follow a change in the number of glyphs: add places for new glyphs from <paramref name="next"/>, or remove places
    /// there, and move the rest. Returns the new number of places.
    /// </summary>
    private static int ChangeSequence(Span<int> positions, int count, int next, int change)
    {
        // No more places can go than there are.
        change = Math.Max(change, next - count);
        if (count + change > positions.Length)
        {
            throw LayoutException.Unsupported($"makes a sequence of {count + change} glyphs");
        }

        var rest = positions[(next + Math.Max(0, -change))..count];
        rest.CopyTo(positions[(next + Math.Max(0, change))..]);
        for (var k = next; k < next + change; k++)
        {
            positions[k] = positions[k - 1] + 1;
        }

        count += change;
        for (var k = next + Math.Max(0, change); k < count; k++)
        {
            positions[k] += change;
        }

        return count;
    }

    /// <summary>Read a uint16 count at <paramref name="pos"/> and advance past it.</summary>
    private static int ReadCount(ReadOnlySpan<byte> data, ref int pos)
    {
        var count = ReadU16(data, pos);
        pos += 2;
        return count;
    }

    private static ushort ReadU16(ReadOnlySpan<byte> data, int offset)
        => BigEndianReader.ReadUInt16At(data, offset);
}
