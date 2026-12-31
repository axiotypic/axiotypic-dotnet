// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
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
    // How a rule names a glyph. Any other number is the offset of a class definition, and the rule names a class.
    private const int ByGlyph = -1;
    internal const int ByCoverage = -2;

    // ---- Context (GSUB 5 / GPOS 7) ----------------------------------------------------

    public static bool ApplyContext(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, LookupStack stack)
        => ReadU16(subtable, 0) switch
        {
            1 => ContextFormat1(runner, lookup, subtable, buffer, ref i, stack),
            2 => ContextFormat2(runner, lookup, subtable, buffer, ref i, stack),
            3 => ContextFormat3(runner, lookup, subtable, buffer, ref i, stack),
            var format => throw LayoutException.UnsupportedFormat(format),
        };

    private static bool ContextFormat1(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, LookupStack stack)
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
            buffer, ref i, stack, inputClassOffset: ByGlyph);
    }

    private static bool ContextFormat2(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, LookupStack stack)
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
            buffer, ref i, stack, inputClassOffset: classDefOffset);
    }

    private static bool ContextFormat3(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, LookupStack stack)
    {
        var glyphCount = ReadU16(subtable, 2);
        var recordCount = ReadU16(subtable, 4);
        if (glyphCount == 0)
        {
            throw LayoutException.EmptySequence();
        }

        var covArrayPos = 6;
        var recordsPos = covArrayPos + glyphCount * 2;
        Span<int> inputPos = stack.Current.Positions;
        if (!MatchCoverageInput(runner, lookup, subtable, covArrayPos, glyphCount, buffer, i, inputPos, out _))
        {
            return false;
        }

        i = ApplyLookupRecords(runner, BigEndianReader.From(subtable, recordsPos), recordCount, glyphCount, buffer, stack);
        return true;
    }

    // ---- Chained context (GSUB 6 / GPOS 8) --------------------------------------------

    public static bool ApplyChainedContext(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, LookupStack stack)
        => ReadU16(subtable, 0) switch
        {
            1 => ChainedFormat1(runner, lookup, subtable, buffer, ref i, stack),
            2 => ChainedFormat2(runner, lookup, subtable, buffer, ref i, stack),
            3 => ChainedFormat3(runner, lookup, subtable, buffer, ref i, stack),
            var format => throw LayoutException.UnsupportedFormat(format),
        };

    private static bool ChainedFormat1(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, LookupStack stack)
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
            buffer, ref i, stack, ByGlyph, ByGlyph, ByGlyph);
    }

    private static bool ChainedFormat2(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, LookupStack stack)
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
            buffer, ref i, stack, backtrackClassOffset, inputClassOffset, lookaheadClassOffset);
    }

    private static bool ChainedFormat3(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ShapeBuffer buffer, ref int i, LookupStack stack)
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
        Span<int> inputPos = stack.Current.Positions;
        if (!MatchCoverageInput(runner, lookup, subtable, inputCovPos, inputCount, buffer, i, inputPos, out var last))
        {
            return false;
        }

        if (!MatchBackward(font, lookup, buffer, i, subtable, ByCoverage, subtable, backtrackCovPos, backtrackCount)
            || !MatchForward(font, lookup, buffer, last, subtable, ByCoverage, subtable, lookaheadCovPos, lookaheadCount, []))
        {
            return false;
        }

        i = ApplyLookupRecords(runner, BigEndianReader.From(subtable, recordsPos), recordCount, inputCount, buffer, stack);
        return true;
    }

    // ---- rule-set iteration (formats 1/2) ---------------------------------------------

    private static bool TryRuleSet(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        int ruleSetOffset, ShapeBuffer buffer, ref int i, LookupStack stack, int inputClassOffset)
    {
        if (ruleSetOffset == 0)
        {
            return false;
        }

        var ruleSet = BigEndianReader.From(subtable, ruleSetOffset);
        var ruleCount = ReadU16(ruleSet, 0);
        for (var r = 0; r < ruleCount; r++)
        {
            buffer.Spend(1);
            var ruleOffset = ReadU16(ruleSet, 2 + r * 2);
            if (ruleOffset == 0)
            {
                continue;
            }

            if (TryContextRule(runner, lookup, subtable, BigEndianReader.From(ruleSet, ruleOffset), buffer, ref i, stack, inputClassOffset))
            {
                return true;
            }
        }
        return false;
    }

    // SequenceRule / ClassSequenceRule: glyphCount(2), seqLookupCount(2),
    // inputSequence[glyphCount-1] (2 each), seqLookupRecords[seqLookupCount] (4 each).
    private static bool TryContextRule(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        ReadOnlySpan<byte> rule, ShapeBuffer buffer, ref int i, LookupStack stack, int inputClassOffset)
    {
        var glyphCount = ReadU16(rule, 0);
        var recordCount = ReadU16(rule, 2);
        if (glyphCount == 0)
        {
            throw LayoutException.EmptySequence();
        }

        var inputValsPos = 4;
        var recordsPos = inputValsPos + (glyphCount - 1) * 2;
        Span<int> inputPos = stack.Current.Positions;
        inputPos[0] = i;
        if (!MatchForward(runner.Font, lookup, buffer, i, subtable, inputClassOffset, rule, inputValsPos, glyphCount - 1, inputPos[1..]))
        {
            return false;
        }

        i = ApplyLookupRecords(runner, BigEndianReader.From(rule, recordsPos), recordCount, glyphCount, buffer, stack);
        return true;
    }

    private static bool TryChainedRuleSet(LookupRunner runner, Lookup lookup, ReadOnlySpan<byte> subtable,
        int ruleSetOffset, ShapeBuffer buffer, ref int i, LookupStack stack,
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
            buffer.Spend(1);
            var ruleOffset = ReadU16(ruleSet, 2 + r * 2);
            if (ruleOffset == 0)
            {
                continue;
            }

            if (TryChainedRule(runner, lookup, subtable, BigEndianReader.From(ruleSet, ruleOffset),
                    buffer, ref i, stack, backtrackClassOffset, inputClassOffset, lookaheadClassOffset))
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
        ReadOnlySpan<byte> rule, ShapeBuffer buffer, ref int i, LookupStack stack,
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
        Span<int> inputPos = stack.Current.Positions;
        inputPos[0] = i;
        if (!MatchForward(font, lookup, buffer, i, subtable, inputClassOffset, rule, inputValsPos, inputCount - 1, inputPos[1..], out var last)
            || !MatchBackward(font, lookup, buffer, i, subtable, backtrackClassOffset, rule, backtrackValsPos, backtrackCount)
            || !MatchForward(font, lookup, buffer, last, subtable, lookaheadClassOffset, rule, lookaheadValsPos, lookaheadCount, []))
        {
            return false;
        }

        i = ApplyLookupRecords(runner, BigEndianReader.From(rule, recordsPos), recordCount, inputCount, buffer, stack);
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
            && MatchForward(runner.Font, lookup, buffer, from, subtable, ByCoverage, subtable, covArrayPos + 2, count - 1, inputPos[1..], out last);
    }

    /// <inheritdoc cref="MatchForward(ShapingFont, Lookup, ShapeBuffer, int, ReadOnlySpan{byte}, int, ReadOnlySpan{byte}, int, int, Span{int}, out int)"/>
    internal static bool MatchForward(ShapingFont font, Lookup lookup, ShapeBuffer buffer, int from,
        ReadOnlySpan<byte> subtable, int classOffset, ReadOnlySpan<byte> rule, int valuesPos, int count, Span<int> positions)
        => MatchForward(font, lookup, buffer, from, subtable, classOffset, rule, valuesPos, count, positions, out _);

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
    private static bool MatchForward(ShapingFont font, Lookup lookup, ShapeBuffer buffer, int from,
        ReadOnlySpan<byte> subtable, int classOffset, ReadOnlySpan<byte> rule, int valuesPos, int count, Span<int> positions,
        out int last)
    {
        last = from;
        for (var k = 0; k < count; k++)
        {
            var pos = GlyphIterator.Next(buffer, font.Gdef, lookup.Flags, lookup.MarkFilteringSet, last);
            if (pos < 0 || !MatchValue(subtable, classOffset, buffer.GlyphsMutable[pos], ReadU16(rule, valuesPos + k * 2)))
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
    /// The parameters are those of <c>MatchForward</c>.</summary>
    internal static bool MatchBackward(ShapingFont font, Lookup lookup, ShapeBuffer buffer, int from,
        ReadOnlySpan<byte> subtable, int classOffset, ReadOnlySpan<byte> rule, int valuesPos, int count)
    {
        var pos = from;
        for (var k = 0; k < count; k++)
        {
            pos = GlyphIterator.Prev(buffer, font.Gdef, lookup.Flags, lookup.MarkFilteringSet, pos);
            if (pos < 0 || !MatchValue(subtable, classOffset, buffer.GlyphsMutable[pos], ReadU16(rule, valuesPos + k * 2)))
            {
                return false;
            }
        }
        return true;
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
    /// Apply the actions in order. Each substitution updates the positions of all active matches.
    /// A later action counts inputs in the sequence as the earlier actions left it.
    /// </summary>
    private static int ApplyLookupRecords(LookupRunner runner, ReadOnlySpan<byte> records,
        int recordCount, int matched, ShapeBuffer buffer, LookupStack stack)
    {
        ref var match = ref stack.Current;
        Span<int> positions = match.Positions;
        if (matched > positions.Length)
        {
            throw LayoutException.Unsupported($"depends on a sequence of {matched} glyphs");
        }

        match.Count = matched;
        match.End = positions[matched - 1] + 1;
        for (var r = 0; r < recordCount; r++)
        {
            buffer.Spend(1);
            var seqIndex = ReadU16(records, r * 4);
            var lookupIndex = ReadU16(records, r * 4 + 2);
            if (seqIndex >= Math.Max(matched, match.Count))
            {
                throw LayoutException.Damaged($"changes glyph {seqIndex} of a sequence of {matched}");
            }

            // An earlier record can have removed the glyph.
            if (seqIndex < match.Count)
            {
                runner.ApplyNested(lookupIndex, buffer, positions[seqIndex], stack);
            }
        }

        return match.End;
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

/// <summary>The input positions of the contextual lookups active on one run.</summary>
internal readonly ref struct LookupStack(Span<LookupStack.Match> matches, int depth = 0)
{
    public const int MaxDepth = 6;

    private readonly Span<Match> _matches = matches;

    public ref Match Current => ref _matches[depth];

    public LookupStack Nested()
    {
        if (depth >= MaxDepth)
        {
            throw FontError.TooLarge($"The font nests lookups more than {MaxDepth} deep.");
        }

        return new(_matches, depth + 1);
    }

    // Only the lookups above the substitution have matches. They can have skipped
    // different glyphs, so the same change can affect different inputs in each.
    public void Replace(int position, int outputCount)
    {
        foreach (ref var match in _matches[..depth])
        {
            match.Replace(position, outputCount);
        }
    }

    internal struct Match
    {
        // Only the input needs a slot per glyph. Lookahead and backtrack can be longer.
        [InlineArray(64)]
        internal struct InputPositions
        {
            private int _first;
        }

        public InputPositions Positions;
        public int Count;
        public int End;

        public void Replace(int position, int outputCount)
        {
            if (position >= End)
            {
                return;
            }

            var change = outputCount - 1;
            End += change;
            Span<int> positions = Positions;
            var index = positions[..Count].BinarySearch(position);
            if (index < 0)
            {
                // A skipped glyph moves the later inputs without adding or removing any.
                index = ~index;
            }
            else
            {
                if (Count + change > positions.Length)
                {
                    throw LayoutException.Unsupported($"makes a sequence of {Count + change} glyphs");
                }

                positions[(index + 1)..Count].CopyTo(positions[(index + outputCount)..]);
                Count += change;
                for (var i = 0; i < outputCount; i++)
                {
                    positions[index++] = position + i;
                }
            }

            for (; index < Count; index++)
            {
                positions[index] += change;
            }
        }
    }
}
